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
        public bool Sounded;  // 11/30 소리: 떠오르는 소리를 냈는지
        public bool WasHovered;
    }

    // 연출 파라미터 (게임플레이 수치 아님)
    private const float EnterSeconds = 0.24f;
    private const float StaggerSeconds = 0.045f;
    private const float ExitSeconds = 0.34f;
    private const float StatIconInset = 8f;     // 능력치 방패 그림은 여백 없이 꽉 차 있어 조금 들인다
    private const float SkillIconInset = 0f;
    private static readonly Color IconShadeColor = new(0f, 0f, 0f, 0.6f);   // 아이콘 뒤 둥근 그늘 (밝은 빛 위에서도 아이콘이 묻히지 않게)
    private const float IconShadeScale = 1.45f;   // 그늘 크기 (아이콘 칸 대비). 가장자리로 갈수록 투명해져 카드 빛에 녹아든다

    private const float CardGap = 56f;   // 카드 사이 간격
    private const float CardTint = 0.3f;   // 카드 틀에 직업색을 섞는 정도
    private const float LevelUpWordHeight = 190f;  // 제목 뼈 글자 그림 높이 (부제를 뺀 자리까지 크게)
    private const float TitleBoneHeight = 30f;     // 제목 밑 뼈 구분선 굵기
    private const float TitleBoneWidth = 600f;     // 뼈 글자 "LEVEL UP"보다 양쪽으로 조금 나오게 (가운데 대만 늘린다)
    private static readonly Vector2 TitleBonePosition = new Vector2(0f, 234f);   // 판 가운데 기준: 제목 글자 아래 줄(그림 y 383/512 → 약 259)에서 조금 띄워 밑에
    private const int CategoryFontSize = 21;       // 카드 위 분류 글자 (프리팹 19)
    private static readonly Color CategoryColor = new Color(0.86f, 0.79f, 0.66f);   // 밝은 양피지색 (카드 가죽·청동 틀과 같은 톤, 뼈색보다 한 단계 어둡게)
    private const int CardTitleSizeUp = 2;          // 카드 이름 (프리팹 24)
    private const int DescriptionSizeUp = 3;        // 카드 설명 (프리팹 19)
    private const float HeaderShadeAlpha = 0.55f;   // 제목 뒤 그늘 띠
    private static readonly Vector2 HeaderShadePosition = new Vector2(0f, 300f);
    private static readonly Vector2 HeaderShadeSize = new Vector2(820f, 220f);
    private const float BackdropAlpha = 0.88f;      // 뒤 게임 화면 덮개 (프리팹 0.8)
    private const float DescriptionCenterY = -138f;  // 설명 칸 가운데 (카드 360×470: 수치 줄 아래 -79 ~ 아래 테두리 안쪽 -197)
    private const float DescriptionHeight = 118f;

    // 뼈 카드 (04.Art/UI/LevelUp/Resources/LevelUpCardBone). 없으면 예전 카드 틀
    private const string BoneCardSprite = "LevelUpCardBone";
    private Sprite _boneCard;
    private static readonly Vector2 BoneCategoryPosition = new Vector2(0f, 180f);    // 그림 창 위쪽 (창: y +32 ~ +196)
    private static readonly Vector2 BoneIconPosition = new Vector2(0f, 106f);
    private const float BoneIconSize = 110f;
    private static readonly Vector2 BoneIconGlowSize = new Vector2(280f, 170f);
    private const float BoneIconGlowAlpha = 0.6f;
    private static readonly Color BoneStatGemColor = new Color(0.78f, 0.9f, 1f);   // 능력치 보석: 진주색 (어느 직업색과도 겹치지 않게)
    private static readonly Vector2 BoneTitlePosition = new Vector2(0f, 8f);         // 뼈 이름 띠 (y -9 ~ +25)
    private static readonly Color BoneBannerInk = new Color(0.17f, 0.1f, 0.05f);   // 뼈 띠 위 이름: 진한 갈색
    private static readonly Vector2 BoneGemPosition = new Vector2(0f, -26f);         // 보석 자리
    private const float BoneGemSize = 26f;           // 이름 뼈와 아래 판 사이 돌 띠 안에 들어가는 크기 (34는 위아래 테두리를 덮어 아래 수치 줄을 눌렀다)
    private const string BoneBannerMaskName = "LevelUpCardBoneBannerMask";   // 카드 그림 y 395~500 구간의 뼈만 남긴 모양 (720×106)
    private const string BoneStoneMaskName = "LevelUpCardBoneStoneMask";     // 카드 그림의 회색 돌 테두리만 남긴 모양 (720×940)
    private const float BoneTraitStoneTint = 0.5f;    // 특성 카드 돌 테두리에 직업색을 섞는 세기
    private const float BoneSkillStoneTint = 0.28f;   // 스킬 강화 카드 (더 옅게)
    private const float BoneStoneDarken = 0.45f;      // 돌에 얹는 직업색을 어둡게 누르는 정도 (분홍빛 대신 검붉은 그을음)
    private static readonly Vector2 BoneBannerTintSize = new Vector2(360f, 53f);      // 카드 기준 크기 (그림의 절반)
    private static readonly Vector2 BoneBannerMaskPosition = new Vector2(0f, 11.25f);  // 카드 가운데 기준 (그림 y 447.5)
    private static readonly Color BoneTraitBannerColor = new Color(1f, 0.78f, 0.3f);   // 특성 카드 뼈: 은은한 황금빛
    private const float BoneTraitBannerTint = 0.4f;   // 물들이는 세기 (뼈 결이 보이게 은은하게)
    private static readonly Vector2 BoneChangePosition = new Vector2(0f, -58f);      // 효과 판 (y -34 ~ -193) 위쪽
    private static readonly Vector2 BoneDescriptionPosition = new Vector2(0f, -136f); // 효과 판 나머지
    private const float BoneDescriptionHeight = 102f;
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

    internal bool IsOpen => _canvas != null;   // Esc 메뉴(UI_PauseMenu)가 카드가 떠 있으면 열지 않는다

    // 11/29 (송재현): 보물 상자 보상. 레벨과 상관없이 증강 카드를 한 번 더 고른다 (레벨업 보상보다 먼저, 제목만 다르다)
    // 제목은 "Level Up"처럼 영어 뼈 글자 그림(Resources/Word_Treasure)으로 띄우고, 그림이 없으면 이 글자를 쓴다
    private const string BonusTitle = "TREASURE";
    private const string BonusWord = "Treasure";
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
        string change = $"{current.ToString(PercentFormat)} → <color=#{ColorUtility.ToHtmlStringRGB(DeltaColor)}>{next.ToString(PercentFormat)}</color>";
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
        // 새 값만 강조한다 (늘어나는 양은 "이전 → 새 값"으로 이미 보이므로 따로 적지 않는다)
        string change = $"{current.ToString(format)} → <color=#{ColorUtility.ToHtmlStringRGB(DeltaColor)}>{next.ToString(format)}</color>";
        // 능력치별 아이콘은 Resources/LevelUpIcons/<강화 이름>.png에 넣으면 쓰이고, 없으면 한 글자를 보여 준다
        Sprite icon = Resources.Load<Sprite>("LevelUpIcons/" + upgrade);
        options.Add(new Option(RewardKind.Stat, icon, title, change, description,
            () => upgrades.TryAddRanks(hero.Object, upgrade), glyph, $"{rank + 1}단계"));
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
            ClassType.Berserker => new Color(0.86f, 0.18f, 0.14f),   // 핏빛 빨강 (분노·피)
            ClassType.Crossbow => new Color(0.26f, 0.72f, 0.62f),    // 청록 녹청
            _ => new Color(0.62f, 0.44f, 0.94f),                     // 비전 보라
        };
        // 호버·선택 때 선은 금색 대신 같은 직업색을 밝게 한 색으로 바뀐다
        _accentBright = Color.Lerp(_accent, Color.white, 0.5f);

        _canvas = UIKit.CreateCanvas("LevelUpRewardCanvas", transform, 80, out _group);
        _group.alpha = 0f;
        _group.interactable = false;
        Transform panel = Instantiate(_panelPrefab, _canvas.transform, false).transform;
        UIKit.ApplyGameFont(panel);   // 프리팹에 저장된 기본 글꼴을 게임 글꼴로
        // 제목 "Level Up"은 뼈 글자 그림(Resources/Word_LevelUp)이 있으면 그림으로. 보물 상자는 같은 자리에 "TREASURE"(Word_Treasure)
        if (panel.Find("Title") is Transform titleObject && titleObject.TryGetComponent(out Text title))
        {
            bool bonusTitle = !string.IsNullOrEmpty(titleOverride);
            UIKit.SetWord(title, UIKit.CreateWordArt(title, LevelUpWordHeight), bonusTitle ? BonusWord : "LevelUp", bonusTitle ? titleOverride : title.text);
        }

        // 부제("직업 · 보상 하나를 선택하세요")는 쓰지 않는다: 큰 뼈 글자 제목과 카드만으로 충분하다. 제목 뒤에 옅은 그늘 띠
        panel.Find("Subtitle").gameObject.SetActive(false);
        Image headerShade = UIKit.CreateImage("HeaderShade", panel, UIKit.SoftGlow, new Color(0f, 0f, 0f, HeaderShadeAlpha));
        UIKit.Place(headerShade.rectTransform, new Vector2(0.5f, 0.5f), HeaderShadePosition, HeaderShadeSize);
        headerShade.transform.SetSiblingIndex(1);   // 배경(Backdrop) 바로 위, 제목·카드 아래
        // 뼈 글자 제목을 받치는 뼈 구분선 (타이틀 메뉴와 같은 결). 제목 아래 끝과 카드 위 끝 사이
        Image titleBone = UIKit.CreateBoneDivider(panel, TitleBoneHeight, TitleBoneWidth);
        UIKit.Place(titleBone.rectTransform, new Vector2(0.5f, 0.5f), TitleBonePosition, titleBone.rectTransform.sizeDelta);

        // 뒤 게임 화면을 조금 더 눌러 창이 떠 보이게
        if (panel.Find("Backdrop") is Transform backdropObject && backdropObject.TryGetComponent(out Image backdrop))
        {
            backdrop.color = new Color(backdrop.color.r, backdrop.color.g, backdrop.color.b, BackdropAlpha);
        }

        var template = (RectTransform)panel.Find("CardTemplate");
        template.gameObject.SetActive(false);
        _boneCard = Resources.Load<Sprite>(BoneCardSprite);
        if (_boneCard != null)
        {
            ApplyBoneCardLayout(template);
        }
        // 설명 칸을 수치 줄 아래부터 카드 아래 테두리 안쪽까지로 넓히고 세로 가운데에 놓는다:
        // 짧은 설명은 남은 자리 가운데에, 네 줄짜리 설명도 아래 틀에 닿지 않게 (복제 전에 원본에서 한 번)
        else if (template.Find("Description") is RectTransform descriptionRect)
        {
            descriptionRect.anchoredPosition = new Vector2(descriptionRect.anchoredPosition.x, DescriptionCenterY);
            descriptionRect.sizeDelta = new Vector2(descriptionRect.sizeDelta.x, DescriptionHeight);
        }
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

    // 뼈 카드(로우폴리 돌 테두리 + 뼈 장식, 그림 창·뼈 이름 띠·보석 자리·효과 판이 그려진 한 장)에 맞춰 원본 카드의 칸을 옮긴다.
    // 위치는 그림(720×940)에서 잰 영역을 카드 크기(360×470) 기준으로 옮긴 값이다
    private void ApplyBoneCardLayout(RectTransform template)
    {
        Image frame = template.GetComponent<Image>();
        frame.sprite = _boneCard;
        frame.type = Image.Type.Simple;
        Place(template, "Category", BoneCategoryPosition, new Vector2(280f, 26f));
        Place(template, "RewardIcon", BoneIconPosition, Vector2.one * BoneIconSize);
        Place(template, "FallbackIcon", BoneIconPosition, Vector2.one * BoneIconSize);
        Place(template, "RewardTitle", BoneTitlePosition, new Vector2(300f, 34f));
        Place(template, "Change", BoneChangePosition, new Vector2(284f, 40f));
        Place(template, "Description", BoneDescriptionPosition, new Vector2(276f, BoneDescriptionHeight));

        // 그림 창 안 아이콘 뒤 은은한 빛 (색은 카드마다 보상 종류로), 이름 띠 아래 보석 (색은 보상 종류)
        Image glow = UIKit.CreateImage("IconGlow", template, UIKit.SoftGlow, Color.clear);
        UIKit.Place(glow.rectTransform, new Vector2(0.5f, 0.5f), BoneIconPosition, BoneIconGlowSize);
        glow.transform.SetSiblingIndex(template.Find("RewardIcon").GetSiblingIndex());
        Image gemGlow = UIKit.CreateImage("GemGlow", template, UIKit.SoftGlow, Color.clear);
        UIKit.Place(gemGlow.rectTransform, new Vector2(0.5f, 0.5f), BoneGemPosition, Vector2.one * BoneGemSize * 2.2f);
        Image gem = UIKit.CreateImage("Gem", template, GemSprite, Color.white);
        UIKit.Place(gem.rectTransform, new Vector2(0.5f, 0.5f), BoneGemPosition, Vector2.one * BoneGemSize);

        // 특성 카드의 뼈 이름 띠에 직업색을 은은하게 물들이는 막 (뼈 그림의 모양·음영은 그대로 보인다). 이름 글자 아래에 둔다
        // 회색 돌 테두리에 색을 입히는 막: 카드 그림의 돌 부분만 남긴 모양을 카드 전체에 겹친다 (모서리 뼈·가운데 뼈·안쪽 판은 그대로)
        Sprite stoneMask = Resources.Load<Sprite>(BoneStoneMaskName);
        if (stoneMask != null)
        {
            Image stoneTint = UIKit.CreateImage("StoneTint", template, stoneMask, Color.clear);
            UIKit.Stretch(stoneTint.rectTransform);
            stoneTint.transform.SetSiblingIndex(0);
        }

        Sprite bannerMask = Resources.Load<Sprite>(BoneBannerMaskName);   // 카드 그림의 가운데 뼈 모양 그대로 (관절 포함)
        Image bannerTint = UIKit.CreateImage("BannerTint", template, bannerMask != null ? bannerMask : BannerTintSprite, Color.clear);
        UIKit.Place(bannerTint.rectTransform, new Vector2(0.5f, 0.5f), BoneBannerMaskPosition, BoneBannerTintSize);
        bannerTint.transform.SetSiblingIndex(template.Find("RewardTitle").GetSiblingIndex());
    }

    // 이름 띠를 덮는 막: 가운데는 고르고 양 끝(뼈 관절 쪽)은 흐려지는 가로 띠
    private static Sprite _bannerTintSprite;
    private static Sprite BannerTintSprite => _bannerTintSprite ??= UI_StarShine.DrawSprite(64, (x, y) =>
        new Color(1f, 1f, 1f, Mathf.Clamp01((1f - Mathf.Abs(x)) * 5f) * Mathf.Clamp01((1f - Mathf.Abs(y)) * 4f)));

    private static void Place(RectTransform parent, string child, Vector2 position, Vector2 size)
    {
        if (parent.Find(child) is RectTransform rect)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }
    }

    // 보석: 위왼쪽이 밝은 둥근 알 (색은 Image 색으로 입힌다)
    private static Sprite _gemSprite;
    private static Sprite GemSprite => _gemSprite ??= UI_StarShine.DrawSprite(64, (x, y) =>
    {
        float r = Mathf.Sqrt(x * x + y * y);
        float light = Mathf.Clamp01((y - x) * 0.4f + 0.55f) * (1f - r * 0.35f);
        float shade = Mathf.Lerp(0.45f, 1f, light);
        float highlight = Mathf.Clamp01(1f - Vector2.Distance(new Vector2(x, y), new Vector2(-0.35f, 0.4f)) * 3.2f);
        return new Color(shade + highlight, shade + highlight, shade + highlight, Mathf.Clamp01((1f - r) * 16f));
    });

    private void BuildCard(RectTransform template, Option option, Vector2 position)
    {
        RectTransform root = Instantiate(template, template.parent, false);
        root.anchoredPosition = position;
        // 카드 틀에도 직업색을 은은하게 입힌다 (뼈 카드는 돌·뼈 색 그대로)
        root.GetComponent<Image>().color = _boneCard != null ? Color.white : Color.Lerp(Color.white, _accent, CardTint);
        if (_boneCard != null)
        {
            // 보석·아이콘 뒤 빛: 특성은 선명한 직업색, 스킬 강화는 같은 직업색을 깊고 어둡게, 능력치는 진주색
            // 보석·아이콘 뒤 빛: 능력치는 진주색, 스킬·특성은 직업색. 특성 카드는 가운데 뼈 전체를 은은한 황금빛으로 물들여 구분한다
            Color gemColor = option.Kind == RewardKind.Stat ? BoneStatGemColor : _accent;
            root.Find("IconGlow").GetComponent<Image>().color = new Color(gemColor.r, gemColor.g, gemColor.b, BoneIconGlowAlpha);
            root.Find("Gem").GetComponent<Image>().color = gemColor;
            root.Find("GemGlow").GetComponent<Image>().color = new Color(gemColor.r, gemColor.g, gemColor.b, 0.55f);
            bool trait = option.Kind != RewardKind.Stat && option.Kind != RewardKind.Skill;
            root.Find("BannerTint").GetComponent<Image>().color = Color.clear;   // 가운데 뼈는 모든 카드가 같은 상아색
            // 돌 테두리: 특성은 직업색이 은은하게, 스킬 강화는 더 옅게, 능력치는 기본 회색
            float stoneTint = option.Kind == RewardKind.Stat ? 0f : trait ? BoneTraitStoneTint : BoneSkillStoneTint;
            if (root.Find("StoneTint") is Transform stoneTintObject)
            {
                // 직업색을 그대로 얹으면 밝은 회색 돌이 분홍빛이 된다: 어둡게 눌러 얹어 그을린 돌처럼
                var stoneColor = Color.Lerp(_accent, Color.black, BoneStoneDarken);
                stoneTintObject.GetComponent<Image>().color = new Color(stoneColor.r, stoneColor.g, stoneColor.b, stoneTint);
            }
        }
        CanvasGroup group = root.GetComponent<CanvasGroup>();
        group.alpha = 0f;
        UI_ClickTarget click = root.GetComponent<UI_ClickTarget>();
        Image trim = root.Find("AccentLine").GetComponent<Image>();
        trim.color = _accent;
        trim.enabled = false;   // 위쪽 직업색 선은 카드 틀과 따로 놀아 쓰지 않는다 (등장·호버 계산은 그대로 둔다)

        Text category = root.Find("Category").GetComponent<Text>();
        string categoryName = option.Kind switch
        {
            RewardKind.Stat => "능력치 증가",
            RewardKind.Skill => "스킬 강화",
            _ => "특성 획득",
        };
        category.text = option.RankText != null ? $"{categoryName}  ·  {option.RankText}" : categoryName;
        // 분류 글자는 직업색 대신 차분한 양피지색 작은 글자로 카드에 녹인다 (마우스를 올리면 뼈색으로 밝아진다)
        category.color = CategoryColor;
        category.fontSize = CategoryFontSize;
        Engrave(category);

        Image icon = root.Find("RewardIcon").GetComponent<Image>();
        icon.sprite = option.Icon;
        icon.gameObject.SetActive(option.Icon != null);
        if (option.Icon != null)
        {
            // 스킬 아이콘은 칸을 꽉 채우고, 능력치 아이콘은 칸 안쪽으로 들인다
            PutInSlot(icon, option.Kind == RewardKind.Stat ? StatIconInset : SkillIconInset, glowIcon: option.Kind != RewardKind.Stat);
        }
        Text fallback = root.Find("FallbackIcon").GetComponent<Text>();
        fallback.color = _accent;
        fallback.text = option.Glyph ?? fallback.text;
        fallback.gameObject.SetActive(option.Icon == null);

        Text title = root.Find("RewardTitle").GetComponent<Text>();
        title.text = option.Title;
        title.fontSize += CardTitleSizeUp;
        Text change = root.Find("Change").GetComponent<Text>();
        change.text = option.Change;
        Text description = root.Find("Description").GetComponent<Text>();
        // 값 바로 아래에서 시작하게 위쪽 정렬하고, 줄 길이가 고르게 떨어지도록 줄을 나눈다
        description.alignment = TextAnchor.MiddleCenter;
        description.lineSpacing = 1.2f;
        description.fontSize += DescriptionSizeUp;   // 게임 글꼴(주아체)은 같은 크기에서 작고 촘촘해 보여 작은 설명이 뭉친다
        description.text = BalanceLines(description, option.Description);
        if (_boneCard != null)
        {
            // 뼈 이름 띠 위에는 새긴 흰 글자 대신 진한 갈색 글자
            title.color = BoneBannerInk;
            foreach (BaseMeshEffect effect in title.GetComponents<BaseMeshEffect>())
            {
                effect.enabled = false;   // 밝은 뼈 위에서는 검은 외곽선·그림자가 글자를 번지게 한다
            }
        }
        else
        {
            Engrave(title);
        }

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
                SoundManager.Play(SoundId.UI_RewardPick);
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

    // 아이콘을 테두리 없이 카드 빛 속에 띄운다: 뒤에 가장자리가 흐린 둥근 그늘만 깔아 받친다. inset은 그림을 칸 안쪽으로 들이는 정도
    // 스킬·특성 아이콘은 빛나는 선 그림에 어두운 네모 바탕이 구워져 있다: 더하기로 그려 바탕을 없애고 선만 카드 빛 위에 얹는다
    private static Material _iconAdditive;

    private static Material IconAdditive
    {
        get
        {
            if (_iconAdditive == null && Resources.Load<Shader>("UI_IconAdditive") is Shader shader)
            {
                _iconAdditive = new Material(shader) { name = "UI_IconAdditive (instance)", hideFlags = HideFlags.HideAndDontSave };
            }

            return _iconAdditive;
        }
    }

    private static void PutInSlot(Image icon, float inset, bool glowIcon)
    {
        RectTransform iconRect = icon.rectTransform;
        Transform parent = iconRect.parent;
        int index = iconRect.GetSiblingIndex();

        RectTransform slotRect = new GameObject("IconSlot", typeof(RectTransform)).GetComponent<RectTransform>();
        slotRect.SetParent(parent, false);
        slotRect.anchorMin = iconRect.anchorMin;
        slotRect.anchorMax = iconRect.anchorMax;
        slotRect.pivot = iconRect.pivot;
        slotRect.anchoredPosition = iconRect.anchoredPosition;
        slotRect.sizeDelta = iconRect.sizeDelta;
        slotRect.SetSiblingIndex(index);

        // 받침 그늘은 능력치(밝은 방패) 그림에만. 빛나는 스킬 아이콘은 그늘 없이 카드 빛과 바로 이어진다
        Material additive = glowIcon ? IconAdditive : null;
        if (additive != null)
        {
            icon.material = additive;
        }
        else
        {
            Image shade = UIKit.CreateImage("IconShade", slotRect, UIKit.SoftGlow, IconShadeColor);
            shade.raycastTarget = false;
            UIKit.Place(shade.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, slotRect.sizeDelta * IconShadeScale);
        }

        icon.transform.SetParent(slotRect, false);
        UIKit.Stretch(iconRect);
        iconRect.offsetMin = new Vector2(inset, inset);
        iconRect.offsetMax = new Vector2(-inset, -inset);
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
                card.Category.color = selected ? UIKit.Theme.Text : CategoryColor;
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
            // 카드가 한 장씩 떠오를 때, 마우스를 새로 올릴 때 소리 (11/30)
            if (!card.Sounded && age >= i * StaggerSeconds)
            {
                card.Sounded = true;
                SoundManager.Play(SoundId.UI_RewardOpen);
            }

            if (hovered && !card.WasHovered)
            {
                SoundManager.Play(SoundId.UI_RewardHover);
            }

            card.WasHovered = hovered;
            card.Hover = Mathf.MoveTowards(card.Hover, hovered ? 1f : 0f, Time.unscaledDeltaTime / HoverSeconds);
            // 등장: 아래에서 올라오며 조금 커지고, 위쪽 선이 가운데에서 양옆으로 펼쳐진다
            card.Group.alpha = eased * (anyHovered && !hovered ? OthersDimAlpha : 1f);
            card.Root.anchoredPosition = card.Position + Vector2.down * (28f * (1f - eased));
            card.Root.localScale = Vector3.one * (Mathf.Lerp(EnterStartScale, 1f, eased) + HoverScale * card.Hover);
            card.Trim.rectTransform.localScale = new Vector3(eased, 1f, 1f);
            card.Trim.color = Color.Lerp(_accent, _accentBright, card.Hover);
            card.Category.color = Color.Lerp(CategoryColor, UIKit.Theme.Text, card.Hover);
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
