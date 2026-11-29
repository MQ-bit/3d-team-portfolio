using System;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

[RequireComponent(typeof(PlayerLeveling))]
internal sealed class UI_LevelUpReward : MonoBehaviour
{
    internal enum RewardKind
    {
        Stat,
        Trait,
        Skill
    }

    internal readonly struct Option
    {
        public readonly RewardKind Kind;
        public readonly Sprite Icon;
        public readonly string Title;
        public readonly string Change;
        public readonly string Description;
        public readonly Action Apply;
        public readonly string Glyph;      // 아이콘 그림이 없을 때 대신 보이는 한 글자
        public readonly string RankText;   // 카드 위쪽 분류 옆에 붙는 단계 (예: 2/5단계)

        public Option(RewardKind kind, Sprite icon, string title, string change, string description, Action apply,
            string glyph = null, string rankText = null)
        {
            Kind = kind;
            Icon = icon;
            Title = title;
            Change = change;
            Description = description;
            Apply = apply;
            Glyph = glyph;
            RankText = rankText;
        }
    }

    private sealed class UI_Card
    {
        public RectTransform Root;
        public CanvasGroup Group;
        public Image Trim;
        public Text Category;   // 선 위의 색 글자 (호버·선택 때 선과 같이 밝아진다)
        public UI_ClickTarget Click;
        public Vector2 Position;
        public Option Option;
        public float Hover;   // 0~1, 마우스를 올리면 부드럽게 차오른다
    }

    // 연출 파라미터 (게임플레이 수치 아님)
    private const float EnterSeconds = 0.24f;
    private const float StaggerSeconds = 0.045f;
    private const float ExitSeconds = 0.34f;
    private static Sprite _slotBorder;
    private static readonly Color SlotFill = new(0.08f, 0.065f, 0.055f, 1f);
    private static readonly Color SlotBorderColor = new(0.92f, 0.92f, 0.92f);
    private const float StatIconInset = 9f;

    private const float CardGap = 56f;   // 카드 사이 간격
    private const float CardTint = 0.3f;   // 카드 틀에 직업색을 섞는 정도
    private const float EnterStartScale = 0.93f;
    private const float HoverScale = 0.035f;
    private const float HoverSeconds = 0.12f;
    private const float OthersDimAlpha = 0.62f;   // 다른 카드에 마우스를 올렸을 때 나머지 카드의 밝기
    private const float PickPulse = 0.08f;
    private static readonly Color DeltaColor = new(0.62f, 0.90f, 0.46f);   // 어두운 판 위에서 새 값을 강조하는 연두

    /// <summary>레벨업 카드가 떠 있는 동안 true (테스트 씬의 디버그 오버레이를 숨기는 데 쓴다).</summary>
    internal static bool IsVisible { get; private set; }

    private readonly List<UI_Card> _cards = new();
    private Canvas _canvas;
    private CanvasGroup _group;
    private GameObject _panelPrefab;
    private float _openedAt;
    private float _pickedAt;
    private UI_Card _picked;
    private Color _accent;
    private Color _accentBright;
    private PlayerLeveling _leveling;
    private int _observedLevel;
    private int _pendingRewards;
    // 11/28 (송재현): 레벨업 순간 연출(LevelUpBurst)이 터지고 잠깐 느려진 뒤에 카드를 띄운다
    private const float RevealDelay = 0.75f;      // 연출 값: 터진 뒤 카드가 뜨기까지 (실제 시간)
    private const float RevealSlowScale = 0.3f;   // 연출 값: 그동안 게임 속도
    private readonly object _revealSlow = new();
    private float _revealAt = float.NegativeInfinity;

    private bool IsOpen => _canvas != null;

    // 11/29 (송재현): 보물 상자 보상. 레벨과 상관없이 증강 카드를 한 번 더 고른다 (레벨업 보상보다 먼저, 제목만 다르다)
    private const string BonusTitle = "보물 상자";
    private const float BonusRevealDelay = 0.6f;   // 연출 값: 뚜껑이 열리고 카드가 뜨기까지 (실제 시간)
    private int _pendingBonus;

    /// <summary>레벨과 상관없이 증강 카드를 한 번 더 띄운다 (보물 상자). 조종 중인 영웅의 것만 받는다.</summary>
    internal static bool GrantBonus(GameObject hero)
    {
        if (hero == null || !hero.TryGetComponent(out UI_LevelUpReward reward))
        {
            return false;
        }

        reward._pendingBonus++;
        reward._pendingRewards++;
        reward._revealAt = Mathf.Max(reward._revealAt, Time.unscaledTime + BonusRevealDelay);
        return true;
    }

    private void OnEnable()
    {
        _leveling = GetComponent<PlayerLeveling>();
        _observedLevel = _leveling.Level;
        _leveling.Changed += OnLevelingChanged;
    }

    private void OnLevelingChanged()
    {
        int gained = Mathf.Max(0, _leveling.Level - _observedLevel);
        _pendingRewards += gained;
        _observedLevel = _leveling.Level;
        if (gained > 0 && Party.HasPlayer && ReferenceEquals(Party.Player.Leveling, _leveling) && Party.Player.Object != null)
        {
            // 레벨업 순간: 캐릭터 자리에서 연출이 터지고 잠깐 느려진다. 카드는 RevealDelay 뒤에 뜬다
            LevelUpBurst.Play(Party.Player.Object.transform);
            _revealAt = Time.unscaledTime + RevealDelay;
            TimeControl.Set(_revealSlow, RevealSlowScale);
        }
    }

    private void ShowPendingReward()
    {
        if (Time.unscaledTime < _revealAt)
        {
            return;   // 레벨업 연출이 먼저 터진다
        }

        TimeControl.Release(_revealSlow);
        if (_pendingRewards == 0 || TimeControl.IsPaused || Time.timeScale <= 0f || !Party.HasPlayer)
        {
            return;
        }

        PartyMember hero = Party.Player;
        if (!ReferenceEquals(hero.Leveling, _leveling) || hero.Object == null || hero.Health?.IsAlive == false)
        {
            return;
        }

        List<Option> options = BuildOptions(hero);
        string heroName = hero.Class switch
        {
            ClassType.Berserker => "Berserker",
            ClassType.Crossbow => "Ranger",
            _ => "Mage",
        };
        bool bonus = _pendingBonus > 0;
        if (options.Count == 0)
        {
            _pendingRewards = 0;
            _pendingBonus = 0;
        }
        else if (Show(heroName, hero.Class, options, bonus ? BonusTitle : null))
        {
            _pendingRewards--;
            if (bonus)
            {
                _pendingBonus--;
            }

            AutoPickForCompanions();
        }
    }

    // 동료는 카드를 띄우지 않고, 플레이어와 같은 규칙으로 만든 후보 3장 중 하나를 스스로 고른다 (보상 하나당 한 번)
    private static void AutoPickForCompanions()
    {
        foreach (PartyMember member in Party.Members)
        {
            if (member.IsPlayer || member.Object == null || member.Health?.IsAlive == false)
            {
                continue;
            }

            List<Option> options = BuildOptions(member);
            if (options.Count > 0)
            {
                options[UnityEngine.Random.Range(0, options.Count)].Apply();
            }
        }
    }

    // 후보는 지금 얻을 수 있는 것만 모은다: 배울 수 있는 특성(해금된 칸, 아직 안 배운 칸), 해금된 Q·E·R의 다음 랭크, 최대가 아닌 능력치 강화.
    // 어떤 항목이든 이전 단계를 거쳐야만 후보가 되므로 뒷단계가 먼저 뜨지 않는다
    private static List<Option> BuildOptions(PartyMember hero)
    {
        var traits = new List<Option>();
        var pool = new List<Option>();
        if (hero.Object.TryGetComponent(out TraitBook book) && hero.Object.TryGetComponent(out SkillBook skills))
        {
            foreach (TraitData trait in book.Traits)
            {
                if (trait == null || !skills.IsUnlocked(trait.Slot) || !book.CanLearn(trait))
                {
                    continue;
                }

                // 패시브 칸은 ClassStats.GetSkill에 없어서(null) HUD·책과 같은 UI_SkillBar.GetIcon으로 찾는다
                hero.Object.TryGetComponent(out MageOrbMana traitOrbMana);
                Sprite icon = UI_SkillBar.GetIcon(hero.Object.GetComponent<PlayerMovement>()?.ClassStats, trait.Slot, traitOrbMana);
                traits.Add(new Option(RewardKind.Trait, icon, trait.DisplayName,
                    "<size=22>새 특성</size>", UIKit.PlayerText(trait.Description), () => book.TryLearn(trait)));
            }

            foreach (SkillSlot slot in SkillRankSlots)
            {
                AddSkillOption(pool, hero, skills, slot);
            }
        }

        HeroUpgrades upgrades = HeroUpgrades.Current;
        if (upgrades != null && upgrades.Data != null)
        {
            AddStatOption(pool, hero, upgrades, HeroUpgrade.MaxHealth, "최대 체력", "최대 체력이 증가하고 늘어난 만큼 회복한다.", "0.#", "체", hero.Health?.Max ?? 0f);
            AddStatOption(pool, hero, upgrades, HeroUpgrade.BasicDamage, "기본 공격", "좌클릭·우클릭 피해가 증가한다.", PercentFormat, "공");
            if (hero.Class == ClassType.Mage)
            {
                AddStatOption(pool, hero, upgrades, HeroUpgrade.SkillRecovery, "구슬 회복 시간 감소", "마법 구슬이 더 빨리 회복된다.", "0.#%", "속");
            }
            else
            {
                AddStatOption(pool, hero, upgrades, HeroUpgrade.SkillRecovery, "스킬 대기시간 감소", "스킬 대기시간이 줄어든다.", "0.#%", "속");
            }
            // 직업 고유 자원 이름으로 쓴다 (광전사 분노, 쌍석궁 기력, 마법사 마나)
            string resourceName = hero.Object.TryGetComponent(out MageOrbMana _) ? "마나"
                : hero.Object.TryGetComponent(out ClassResource resource) ? resource.DisplayName : "자원";
            AddStatOption(pool, hero, upgrades, HeroUpgrade.ResourceRecovery, $"{resourceName} 회복", $"{resourceName} 회복량이 증가한다.", "+0.##", "회");
            AddStatOption(pool, hero, upgrades, HeroUpgrade.ResourceCapacity, $"최대 {resourceName}", $"{resourceName} 최대치가 증가한다.", "+0", "량");
        }

        // 배울 수 있는 특성이 있으면 한 장은 꼭 넣고(특성 포인트가 쌓이지 않게), 나머지는 강화 후보에서 무작위로 뽑는다
        Shuffle(traits);
        Shuffle(pool);
        var options = new List<Option>(3);
        if (traits.Count > 0)
        {
            options.Add(traits[0]);
            traits.RemoveAt(0);
        }

        for (int i = 0; i < pool.Count && options.Count < 3; i++)
        {
            options.Add(pool[i]);
        }

        // 강화 후보가 모자라면 남은 특성으로 채운다
        for (int i = 0; i < traits.Count && options.Count < 3; i++)
        {
            options.Add(traits[i]);
        }

        Shuffle(options);
        return options;
    }

    private static readonly SkillSlot[] SkillRankSlots = { SkillSlot.Q, SkillSlot.E, SkillSlot.R };

    private static void Shuffle<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    // 해금된 Q·E·R의 다음 랭크 카드: 그 스킬의 피해 배율이 오른다
    private static void AddSkillOption(List<Option> pool, PartyMember hero, SkillBook skills, SkillSlot slot)
    {
        if (!skills.CanRankUp(slot))
        {
            return;
        }

        ClassStatsData stats = hero.Object.GetComponent<PlayerMovement>()?.ClassStats;
        hero.Object.TryGetComponent(out MageOrbMana orbMana);
        string name = UI_SkillBar.GetName(stats, slot, orbMana) ?? slot.ToString();
        int rank = skills.GetRank(slot);
        // 11/28: 배율(×1.10) 대신 늘어난 비율(+10%)로 보여 준다
        float current = skills.GetDamageMultiplier(slot, rank) - 1f;
        float next = skills.GetDamageMultiplier(slot, rank + 1) - 1f;
        string change = $"{current.ToString(PercentFormat)} → <color=#{ColorUtility.ToHtmlStringRGB(DeltaColor)}>{next.ToString(PercentFormat)}</color>\n"
            + $"<size=18>({DeltaText(next - current, PercentFormat)})</size>";
        pool.Add(new Option(RewardKind.Skill, UI_SkillBar.GetIcon(stats, slot, orbMana), name, change,
            $"{name}의 피해가 증가한다.", () => skills.TryRankUp(slot), null, $"Lv.{rank + 1}"));
    }

    // 11/28: 피해 배율은 "×1.04" 대신 늘어난 비율 "+4%"로 통일한다
    private const string PercentFormat = "+0.#%";

    private static void AddStatOption(List<Option> options, PartyMember hero, HeroUpgrades upgrades,
        HeroUpgrade upgrade, string title, string description, string format, string glyph, float baseline = 0f)
    {
        if (!upgrades.CanAdd(hero.Class, upgrade))
        {
            return;
        }

        int rank = upgrades.Rank(hero.Class, upgrade);
        float oldBonus = upgrades.Data.Bonus(upgrade, rank);
        float newBonus = upgrades.Data.Bonus(upgrade, rank + 1);
        float current = upgrade == HeroUpgrade.MaxHealth ? baseline : baseline + oldBonus;
        float next = current + newBonus - oldBonus;
        // 새 값은 강조하고 늘어나는 양을 아래 줄에 따로 보여 준다
        string change = $"{current.ToString(format)} → <color=#{ColorUtility.ToHtmlStringRGB(DeltaColor)}>{next.ToString(format)}</color>\n"
            + $"<size=18>({DeltaText(next - current, format)})</size>";
        // 능력치별 아이콘은 Resources/LevelUpIcons/<강화 이름>.png에 넣으면 쓰이고, 없으면 한 글자를 보여 준다
        Sprite icon = Resources.Load<Sprite>("LevelUpIcons/" + upgrade);
        options.Add(new Option(RewardKind.Stat, icon, title, change, description,
            () => upgrades.TryAddRanks(hero.Object, upgrade), glyph, $"{rank + 1}단계"));
    }

    // 늘어나는 양: 서식의 배율 기호(×)와 앞의 +를 정리해 "+15", "+0.05", "+4%"처럼 만든다
    private static string DeltaText(float delta, string format)
    {
        string text = delta.ToString(format.TrimStart('×'));
        return text.StartsWith("+") ? text : "+" + text;
    }


    private bool Show(string heroName, ClassType heroClass, IReadOnlyList<Option> options, string titleOverride = null)
    {
        if (IsOpen || options.Count == 0 || TimeControl.IsPaused || Time.timeScale <= 0f)
        {
            return false;
        }

        UIKit.EnsureEventSystem();
        _panelPrefab ??= Resources.Load<GameObject>("LevelUpPanel");
        if (_panelPrefab == null)
        {
            Debug.LogError("LevelUpPanel prefab could not be loaded.", this);
            return false;
        }

        // 던전 분위기에 맞게 파스텔이 아닌 채도 있는 어두운 톤 (HUD 자원 구슬의 직업색과 같은 계열)
        _accent = heroClass switch
        {
            ClassType.Berserker => new Color(0.90f, 0.42f, 0.16f),   // 불씨 구리
            ClassType.Crossbow => new Color(0.26f, 0.72f, 0.62f),    // 청록 녹청
            _ => new Color(0.62f, 0.44f, 0.94f),                     // 비전 보라
        };
        // 호버·선택 때 선은 금색 대신 같은 직업색을 밝게 한 색으로 바뀐다
        _accentBright = Color.Lerp(_accent, Color.white, 0.5f);

        _canvas = UIKit.CreateCanvas("LevelUpRewardCanvas", transform, 80, out _group);
        _group.alpha = 0f;
        _group.interactable = false;
        Transform panel = Instantiate(_panelPrefab, _canvas.transform, false).transform;
        if (!string.IsNullOrEmpty(titleOverride) && panel.Find("Title") is Transform titleObject && titleObject.TryGetComponent(out Text titleText))
        {
            titleText.text = titleOverride;
        }

        Text subtitle = panel.Find("Subtitle").GetComponent<Text>();
        subtitle.text = $"{heroName}  ·  {subtitle.text}";
        subtitle.color = _accent;

        var template = (RectTransform)panel.Find("CardTemplate");
        template.gameObject.SetActive(false);
        Vector2 center = template.anchoredPosition;
        float step = template.rect.width + CardGap;
        int cardCount = Mathf.Min(3, options.Count);
        for (int index = 0; index < cardCount; index++)
        {
            float offset = (index - (cardCount - 1) * 0.5f) * step;
            BuildCard(template, options[index], center + Vector2.right * offset);
        }

        // 몸의 입력 컴포넌트는 끄지 않는다: 끄면 PlayerMovement.OnDisable이 공중 도약(광전사 Q)을 끊는다. 멈춘 동안 입력은 PlayerDeviceInput이 비운다
        _openedAt = Time.unscaledTime;
        TimeControl.Set(this, 0f);
        IsVisible = true;
        return true;
    }

    private void BuildCard(RectTransform template, Option option, Vector2 position)
    {
        RectTransform root = Instantiate(template, template.parent, false);
        root.anchoredPosition = position;
        // 카드 틀에도 직업색을 은은하게 입힌다
        root.GetComponent<Image>().color = Color.Lerp(Color.white, _accent, CardTint);
        CanvasGroup group = root.GetComponent<CanvasGroup>();
        group.alpha = 0f;
        UI_ClickTarget click = root.GetComponent<UI_ClickTarget>();
        Image trim = root.Find("AccentLine").GetComponent<Image>();
        trim.color = _accent;

        Text category = root.Find("Category").GetComponent<Text>();
        string categoryName = option.Kind switch
        {
            RewardKind.Stat => "능력치 증가",
            RewardKind.Skill => "스킬 강화",
            _ => "특성 획득",
        };
        category.text = option.RankText != null ? $"{categoryName}  ·  {option.RankText}" : categoryName;
        category.color = _accent;

        Image icon = root.Find("RewardIcon").GetComponent<Image>();
        icon.sprite = option.Icon;
        icon.gameObject.SetActive(option.Icon != null);
        if (option.Icon != null)
        {
            // 스킬 아이콘은 칸을 꽉 채우고, 능력치 아이콘은 칸 안쪽으로 들인다
            PutInSlot(icon, option.Kind == RewardKind.Stat ? StatIconInset : 0f);
        }
        Text fallback = root.Find("FallbackIcon").GetComponent<Text>();
        fallback.color = _accent;
        fallback.text = option.Glyph ?? fallback.text;
        fallback.gameObject.SetActive(option.Icon == null);

        Text title = root.Find("RewardTitle").GetComponent<Text>();
        title.text = option.Title;
        Text change = root.Find("Change").GetComponent<Text>();
        change.text = option.Change;
        Text description = root.Find("Description").GetComponent<Text>();
        // 값 바로 아래에서 시작하게 위쪽 정렬하고, 줄 길이가 고르게 떨어지도록 줄을 나눈다
        description.alignment = TextAnchor.UpperCenter;
        description.lineSpacing = 1.2f;
        description.text = BalanceLines(description, option.Description);
        Engrave(title);
        Engrave(change);
        Engrave(description);
        root.gameObject.SetActive(true);


        var card = new UI_Card { Root = root, Group = group, Click = click, Trim = trim, Category = category, Position = position, Option = option };
        _cards.Add(card);
        click.Clicked += () =>
        {
            if (_picked == null && _group.interactable)
            {
                _picked = card;
                _pickedAt = Time.unscaledTime;
                _group.interactable = false;
            }
        };
    }

    // 한 줄로 쓰면 칸을 넘는 설명을 공백에서 같은 길이로 나눈다 ("…배율이 / 증가한다."처럼 둘째 줄만 짧게 남는 것을 막는다)
    // shortcut: 글자 수로 가운데를 고르므로 영문·숫자가 많은 문장은 완벽히 고르지 않다, 문제되면 글자 폭을 재서 나눈다
    private static string BalanceLines(Text text, string content)
    {
        const int maxLines = 4;
        if (string.IsNullOrEmpty(content) || content.Contains('\n'))
        {
            return content;
        }

        text.text = content;
        float width = text.rectTransform.rect.width;
        int lines = Mathf.Min(maxLines, Mathf.CeilToInt(text.preferredWidth / (width * 0.96f)));
        if (lines <= 1)
        {
            return content;
        }

        char[] chars = content.ToCharArray();
        int last = -1;
        for (int k = 1; k < lines; k++)
        {
            int target = content.Length * k / lines;
            int best = -1;
            for (int i = last + 1; i < chars.Length; i++)
            {
                if (chars[i] == ' ' && (best < 0 || Mathf.Abs(i - target) < Mathf.Abs(best - target)))
                {
                    best = i;
                }
            }

            if (best < 0)
            {
                break;
            }

            chars[best] = '\n';
            last = best;
        }

        return new string(chars);
    }

    // 아이콘을 HUD 스킬 칸과 같은 모양(어두운 바탕 + 청동 9-slice 테두리)의 네모 칸에 넣는다. inset은 그림을 칸 안쪽으로 들이는 정도
    private static void PutInSlot(Image icon, float inset)
    {
        RectTransform iconRect = icon.rectTransform;
        Transform parent = iconRect.parent;
        int index = iconRect.GetSiblingIndex();

        Image slot = UIKit.CreateImage("IconSlot", parent, null, SlotFill);
        slot.raycastTarget = false;
        RectTransform slotRect = slot.rectTransform;
        slotRect.anchorMin = iconRect.anchorMin;
        slotRect.anchorMax = iconRect.anchorMax;
        slotRect.pivot = iconRect.pivot;
        slotRect.anchoredPosition = iconRect.anchoredPosition;
        slotRect.sizeDelta = iconRect.sizeDelta;
        slotRect.SetSiblingIndex(index);

        icon.transform.SetParent(slotRect, false);
        UIKit.Stretch(iconRect);
        iconRect.offsetMin = new Vector2(inset, inset);
        iconRect.offsetMax = new Vector2(-inset, -inset);

        // HUD 스킬 칸(UI_SkillSlot)이 쓰는 것과 같은 테두리 그림과 설정
        _slotBorder ??= Resources.Load<Sprite>("UILevelUpCard");
        if (_slotBorder == null)
        {
            return;
        }

        Image border = UIKit.CreateImage("IconBorder", slotRect, _slotBorder, SlotBorderColor);
        border.raycastTarget = false;
        border.type = Image.Type.Sliced;
        border.fillCenter = false;
        border.pixelsPerUnitMultiplier = 14f;
        UIKit.Stretch(border.rectTransform);
    }

    // 새긴 듯 보이도록 글자 아래에 어두운 그림자를 준다
    private static void Engrave(Text text)
    {
        Shadow shadow = text.gameObject.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.9f);
        shadow.effectDistance = new Vector2(1.5f, -1.5f);
    }

    private void Update()
    {
        if (!IsOpen)
        {
            ShowPendingReward();
            return;
        }

        float now = Time.unscaledTime;
        if (_picked != null)
        {
            float exit = Mathf.Clamp01((now - _pickedAt) / ExitSeconds);
            foreach (UI_Card card in _cards)
            {
                bool selected = card == _picked;
                card.Group.alpha = selected ? 1f : (1f - exit) * OthersDimAlpha;
                // 고른 카드는 살짝 커졌다 돌아오고, 나머지는 작아지며 사라진다
                float pulse = 1f + HoverScale + Mathf.Sin(exit * Mathf.PI) * PickPulse;
                card.Root.localScale = Vector3.one * (selected ? pulse : 1f - exit * 0.04f);
                card.Trim.color = selected ? _accentBright : _accent;
                card.Category.color = card.Trim.color;
            }

            if (exit >= 1f)
            {
                Option option = _picked.Option;
                Close();
                option.Apply();
            }

            return;
        }

        float age = now - _openedAt;
        _group.alpha = Mathf.Clamp01(age / EnterSeconds);
        // 공격하며 좌클릭을 누르던 중에 카드가 떠도 확인 없이 골라지지 않게: 잠깐 기다린 뒤, 좌클릭이 떼어져 있을 때만 받기 시작한다
        // (켜지는 순간 버튼이 떼어져 있으므로 이후의 클릭은 카드를 보고 새로 누른 것이다)
        if (!_group.interactable && age >= EnterSeconds + (_cards.Count - 1) * StaggerSeconds && age >= UIKit.Theme.LevelUpPickLockSeconds
            && (Mouse.current == null || !Mouse.current.leftButton.isPressed))
        {
            _group.interactable = true;
        }
        bool anyHovered = false;
        foreach (UI_Card card in _cards)
        {
            anyHovered |= _group.interactable && card.Click.IsHovered;
        }

        for (int i = 0; i < _cards.Count; i++)
        {
            UI_Card card = _cards[i];
            float t = Mathf.Clamp01((age - i * StaggerSeconds) / EnterSeconds);
            float eased = Mathf.SmoothStep(0f, 1f, t);
            bool hovered = _group.interactable && card.Click.IsHovered;
            card.Hover = Mathf.MoveTowards(card.Hover, hovered ? 1f : 0f, Time.unscaledDeltaTime / HoverSeconds);
            // 등장: 아래에서 올라오며 조금 커지고, 위쪽 선이 가운데에서 양옆으로 펼쳐진다
            card.Group.alpha = eased * (anyHovered && !hovered ? OthersDimAlpha : 1f);
            card.Root.anchoredPosition = card.Position + Vector2.down * (28f * (1f - eased));
            card.Root.localScale = Vector3.one * (Mathf.Lerp(EnterStartScale, 1f, eased) + HoverScale * card.Hover);
            card.Trim.rectTransform.localScale = new Vector3(eased, 1f, 1f);
            card.Trim.color = Color.Lerp(_accent, _accentBright, card.Hover);
            card.Category.color = card.Trim.color;
        }
    }

    private void OnDisable()
    {
        _leveling.Changed -= OnLevelingChanged;
        TimeControl.Release(_revealSlow);
        Close();
    }

    private void Close()
    {
        if (IsOpen)
        {
            _canvas.gameObject.SetActive(false);
            Destroy(_canvas.gameObject);
            _canvas = null;
        }

        TimeControl.Release(this);
        IsVisible = false;
        _picked = null;
        _cards.Clear();
    }
}
