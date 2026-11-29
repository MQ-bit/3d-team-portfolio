using BoneBreaker;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// HUD 스킬 바: 조작 중인 캐릭터의 직업 데이터(ClassStatsData)에서 칸마다 아이콘을 넣고, 그 캐릭터의 SkillCooldowns를 각 칸에 연결한다.
/// T로 조작 캐릭터가 바뀌면 아이콘과 쿨타임 출처도 그 캐릭터로 바뀐다.
/// 조작 중인 캐릭터를 못 찾으면 _classStats와 조작 중인 PlayerSkill의 SkillCooldowns를 쓴다 (HUD는 프리팹이라 플레이어를 직접 참조할 수 없음).
/// </summary>
public class UI_SkillBar : MonoBehaviour
{
    // 조작 캐릭터를 다시 확인하는 간격
    private const float SearchInterval = 0.25f;

    [Tooltip("조작 중인 캐릭터를 못 찾을 때 보여 줄 직업")]
    [SerializeField] private ClassStatsData _classStats;
    [Tooltip("직업별 데이터. 조작 중인 캐릭터의 직업과 같은 것으로 아이콘을 바꾼다.")]
    [SerializeField] private ClassStatsData[] _classes;
    [SerializeField] private SkillCooldowns _cooldowns;
    [SerializeField] private UI_SkillSlot[] _slots;

    private GameObject _current;
    private float _nextSearchTime;

    private const float NoticeSeconds = 1.4f;
    private const float NoticeFadeSeconds = 0.25f;
    private static Sprite _noticeStone;
    private static Sprite _noticeShade;
    private CanvasGroup _notice;
    private Image _noticeTrim;
    private Text _noticeText;
    private float _noticeUntil;

    private void OnEnable()
    {
        PlayerSkill.CastUnavailable += ShowCastNotice;
        TraitFeedback.SkillBoosted += OnSkillBoosted;
    }

    private void OnDisable()
    {
        PlayerSkill.CastUnavailable -= ShowCastNotice;
        TraitFeedback.SkillBoosted -= OnSkillBoosted;
        if (_notice != null)
        {
            _notice.gameObject.SetActive(false);
        }
    }

    private void ShowCastNotice(ClassType classType, string message)
    {
        if (_notice == null)
        {
            Canvas canvas = GetComponentInParent<Canvas>();
            if (canvas == null)
            {
                return;
            }

            RectTransform rect = UI_StarShine.CreateRect("CastNotice", canvas.rootCanvas.transform);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.8f);
            rect.sizeDelta = new Vector2(360f, 44f);
            _notice = rect.gameObject.AddComponent<CanvasGroup>();
            _notice.blocksRaycasts = false;
            _notice.interactable = false;

            _noticeShade ??= UI_StarShine.DrawSprite(96, NoticeShadePixel);
            Image shade = UIKit.CreateImage("Shade", rect, _noticeShade, Color.white);
            shade.rectTransform.sizeDelta = new Vector2(340f, 38f);
            shade.rectTransform.anchoredPosition = new Vector2(0f, -7f);

            _noticeStone ??= UI_StarShine.DrawSprite(256, NoticeStonePixel);
            _noticeTrim = UIKit.CreateImage("StoneLintel", rect, _noticeStone, Color.white);
            _noticeTrim.rectTransform.sizeDelta = new Vector2(350f, 9f);
            _noticeTrim.rectTransform.anchoredPosition = new Vector2(0f, 11f);

            _noticeText = UIKit.CreateText("Reason", rect, string.Empty, 18, UIKit.Theme.Text, FontStyle.Bold);
            _noticeText.rectTransform.sizeDelta = new Vector2(360f, 25f);
            _noticeText.rectTransform.anchoredPosition = new Vector2(0f, -6f);
            Shadow shadow = _noticeText.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.9f);
            shadow.effectDistance = new Vector2(0f, -1f);
        }

        Color accent = classType switch
        {
            ClassType.Berserker => new Color(1f, 0.45f, 0.46f),
            ClassType.Crossbow => new Color(0.43f, 0.82f, 0.72f),
            ClassType.Mage => new Color(0.72f, 0.54f, 1f),
            _ => Color.white,
        };
        _noticeTrim.color = accent;
        _noticeText.color = Color.Lerp(UIKit.Theme.Text, accent, 0.42f);
        _noticeText.text = message;
        _noticeUntil = Time.unscaledTime + NoticeSeconds;
        _notice.alpha = 1f;
        _notice.gameObject.SetActive(true);
    }

    private static Color NoticeShadePixel(float x, float y)
    {
        float horizontal = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 1f, Mathf.Abs(x)));
        float vertical = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Abs(y));
        return new Color(0.025f, 0.019f, 0.021f, horizontal * vertical * 0.78f);
    }

    private static Color NoticeStonePixel(float x, float y)
    {
        float taper = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.72f, 1f, Mathf.Abs(x)));
        float grain = Mathf.PerlinNoise(12f + x * 72f, 6f + y * 4f);
        float depth = 0.74f * taper - Mathf.Abs(y + 0.04f) - grain * 0.12f;
        float bevel = Mathf.Clamp01((0.22f - depth) * 5f);
        float light = Mathf.Lerp(0.19f + grain * 0.12f, y > 0f ? 0.47f : 0.09f, bevel);
        float seam = Mathf.Clamp01(1f - Mathf.Abs(y + 0.24f) * 8f) * taper;
        float shade = Mathf.Lerp(light, 0.50f, seam * 0.70f);
        return new Color(shade, shade, shade, Mathf.Clamp01(depth * 10f));
    }

    // 조작 중인 캐릭터의 특성이 대기시간을 줄이거나 초기화하면 그 스킬 칸을 반짝인다
    private void OnSkillBoosted(GameObject owner, SkillSlot slot)
    {
        if (owner == null || owner != _current || _slots == null)
        {
            return;
        }

        foreach (UI_SkillSlot skillSlot in _slots)
        {
            if (skillSlot != null && skillSlot.Slot == slot)
            {
                skillSlot.FlashTraitBoost();
            }
        }
    }

    private void OnDestroy()
    {
        if (_notice != null)
        {
            Destroy(_notice.gameObject);
        }
    }

    private void Start()
    {
        if (_cooldowns == null)
        {
            var controlled = PlayerSkill.FindControlled();
            _cooldowns = controlled != null ? controlled.Cooldowns : null;
        }

        Show(_classStats, _cooldowns);
        FollowControlled();
        BuildDetailHint();
    }

    // 11/29 (송재현): "[Tab] 세부 정보" 안내 (캐릭터 책). 미니맵 아래 "[M] 자세히 보기"와 같은 모양으로,
    // 경험치 바 위 오른쪽 끝에 늘 띄운다. 왼쪽 끝의 레벨 글자(ExpBarOverlay)와 한 줄로 마주 선다 (연출 값).
    // 스킬 바에는 칸을 일렬로 세우는 자동 정렬이 있어서, 정렬에서 빼지 않으면 칸 하나로 끼어 다른 칸을 민다 (LayoutElement.ignoreLayout)
    private const int DetailHintFontSize = 18;
    // 경험치 바 위 오른쪽 끝, 레벨 글자와 좌우로 마주 선다 (스킬 바 아래 가운데 기준. 스킬 바는 화면 아래 10 위).
    // 경험치 바(ExpBarOverlay): 화면 가운데 폭 560 → 오른쪽 끝 x 280, 레벨 글자 가운데 높이 화면 약 158 → 스킬 바 기준 148
    private static readonly Vector2 DetailHintPosition = new(280f, 148f);
    private const string DetailHintKeyColor = "#FFC23D";                    // 튜토리얼 키 강조·미니맵 안내와 같은 호박색

    private void BuildDetailHint()
    {
        Text hint = UIKit.CreateText("DetailHint", transform, $"<color={DetailHintKeyColor}><b>[Tab]</b></color> 세부 정보", DetailHintFontSize, UIKit.Theme.Text);
        hint.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        hint.supportRichText = true;
        hint.raycastTarget = false;
        hint.alignment = TextAnchor.MiddleRight;
        hint.horizontalOverflow = HorizontalWrapMode.Overflow;
        hint.gameObject.AddComponent<Outline>().effectColor = new Color(0.05f, 0.04f, 0.03f, 0.9f);
        RectTransform rect = hint.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
        rect.pivot = new Vector2(1f, 0.5f);
        rect.anchoredPosition = DetailHintPosition;
        rect.sizeDelta = new Vector2(150f, DetailHintFontSize + 8f);
    }

    private void Update()
    {
        FollowControlled();
        if (_notice != null && _notice.gameObject.activeSelf)
        {
            float remaining = _noticeUntil - Time.unscaledTime;
            _notice.alpha = Mathf.Clamp01(remaining / NoticeFadeSeconds);
            _notice.gameObject.SetActive(remaining > 0f);
        }
    }

    // 조작 캐릭터가 바뀌었으면 그 캐릭터의 아이콘과 쿨타임으로 바꾼다.
    // 조작 캐릭터는 Party의 플레이어다 (조종 전환은 PartyControl이 Party의 플레이어 표시를 옮긴다). Party에는 이벤트가 없어서 주기적으로 다시 읽는다.
    private void FollowControlled()
    {
        if (Time.unscaledTime < _nextSearchTime)
        {
            return;
        }

        _nextSearchTime = Time.unscaledTime + SearchInterval;
        if (Party.HasPlayer && Party.Player.Object != null)
        {
            PartyMember player = Party.Player;
            if (player.Object != _current)
            {
                _current = player.Object;
                Show(FindClass(player.Class), player.Object.GetComponent<SkillCooldowns>());
            }

            return;
        }

        // Party에 플레이어가 아직 없으면(등록 전) 키 입력을 읽는 PlayerSkill을 대신 쓴다
        var controlled = PlayerSkill.FindControlled();
        if (controlled != null && controlled.gameObject != _current)
        {
            _current = controlled.gameObject;
            Show(FindClass(controlled.ClassType), controlled.Cooldowns);
        }
    }

    private void Show(ClassStatsData classStats, SkillCooldowns cooldowns)
    {
        MageOrbMana orbMana = cooldowns != null ? cooldowns.GetComponent<MageOrbMana>() : null;
        foreach (UI_SkillSlot slot in _slots)
        {
            slot.SetIcon(GetIcon(classStats, slot.Slot, orbMana));
            slot.SetSkillName(GetName(classStats, slot.Slot, orbMana));
            slot.Bind(cooldowns, classStats?.ClassType);
        }
    }

    private ClassStatsData FindClass(ClassType classType)
    {
        if (_classes != null)
        {
            foreach (ClassStatsData classStats in _classes)
            {
                if (classStats != null && classStats.ClassType == classType)
                {
                    return classStats;
                }
            }
        }

        return _classStats;
    }

    internal static string GetName(ClassStatsData classStats, SkillSlot slot, MageOrbMana orbMana)
    {
        if (slot == SkillSlot.Passive && orbMana != null && orbMana.PassiveDisplay != null)
        {
            return orbMana.PassiveDisplay.DisplayName;
        }

        if (classStats == null)
        {
            return null;
        }

        if (slot == SkillSlot.Passive)
        {
            return classStats.Passive != null ? classStats.Passive.DisplayName : null;
        }

        SkillData skill = classStats.GetSkill(slot);
        return skill != null ? skill.DisplayName : null;
    }

    internal static Sprite GetIcon(ClassStatsData classStats, SkillSlot slot, MageOrbMana orbMana)
    {
        // 메이지 패시브(마법 시스템)는 마법진 고리 위 구슬 3개 아이콘을 쓴다 (UI_SkillSlot.MagicSystemIcon)
        if (slot == SkillSlot.Passive && orbMana != null)
        {
            return UI_SkillSlot.MagicSystemIcon;
        }

        if (classStats == null)
        {
            return null;
        }

        if (slot == SkillSlot.Passive)
        {
            return classStats.Passive != null ? classStats.Passive.Icon : null;
        }

        SkillData skill = classStats.GetSkill(slot);
        return skill != null ? skill.Icon : null;
    }
}
