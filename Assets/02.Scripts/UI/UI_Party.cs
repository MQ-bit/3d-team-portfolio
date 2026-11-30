using System;
using BoneBreaker;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// HUD 파티 표시: Party에 등록된 동료(플레이어가 조종하지 않는 파티원)를 직업 순서대로 파티 칸에 넣는다.
/// 칸마다 그 동료 직업의 초상화와 이름을 보여 주고, 원형 체력 링(UI_HealthGauge)을 그 동료의 체력에 연결한다.
/// 동료는 나중에 합류하거나(구출) 빠질 수 있고 조종 캐릭터도 바뀌므로, Party를 주기적으로 다시 읽는다 (Party에는 이벤트가 없다).
/// 합류하지 않은 직업의 칸은 숨긴다.
/// 칸마다 동료 스킬 지시 타이밍 힌트(UI_CommandHint)를 붙여, 지시하기 좋은 때 초상화 둘레가 빛나고 별빛이 반짝이게 한다.
/// </summary>
public class UI_Party : MonoBehaviour
{
    private const float RefreshInterval = 0.25f;

    [Serializable]
    private struct Member
    {
        public ClassType ClassType;
        public string Name;
        public Sprite Portrait;
    }

    [Serializable]
    private struct Slot
    {
        public GameObject Root;
        public Image Portrait;
        public Text Name;
        [Tooltip("원형 체력 링")]
        public UI_HealthGauge Health;
    }

    [Tooltip("동료 스킬 지시 힌트가 직업 스킬과 힌트 기준 적 수(GameFeel)를 읽는다. 비어 있으면 힌트를 띄우지 않는다")]
    [SerializeField] private GameConfig _config;
    [Tooltip("직업별 초상화와 이름. 이 순서대로 파티 칸을 채운다.")]
    [SerializeField] private Member[] _members;
    [SerializeField] private Slot[] _slots;

    [Header("쓰러짐 표시 (JH33, 송재현)")]
    [Tooltip("쓰러진 동료 초상화 위에 덮는 색")]
    [SerializeField] private Color _downedShade = new Color(0f, 0f, 0f, 0.65f);
    [SerializeField] private Color _reviveTextColor = new Color(1f, 0.85f, 0.5f);
    [SerializeField] private int _reviveFontSize = 26;

    [Header("체력 링 색 (상태별)")]
    [Tooltip("이 비율 이상이면 안전 색. 아래로 내려가면 주의 색")]
    [SerializeField, Range(0f, 1f)] private float _cautionRatio = 0.6f;
    [Tooltip("이 비율 미만이면 위험 색 (체력 구슬의 낮은 체력 기준 0.3과 같다)")]
    [SerializeField, Range(0f, 1f)] private float _dangerRatio = 0.3f;
    [Tooltip("안전: 파티 링의 기존 녹색")]
    [SerializeField] private Color _safeColor = new Color(0.30f, 0.64f, 0.36f);
    [Tooltip("주의")]
    [SerializeField] private Color _cautionColor = new Color(0.92f, 0.55f, 0.12f);
    [Tooltip("위험: 체력 링(UI_HealthRing)의 기존 빨강")]
    [SerializeField] private Color _dangerColor = new Color(0.80f, 0.10f, 0.10f);

    // 체력 링 색이 바뀌는 속도 (연출 값). 클수록 빨리 바뀐다
    private const float ColorFollowSpeed = 10f;

    // 칸마다 지금 보여 주는 동료 (없으면 null)
    private GameObject[] _shown = Array.Empty<GameObject>();
    // 칸마다 체력 링 채움 이미지 (상태 색을 칠한다)
    private Image[] _ringFills = Array.Empty<Image>();
    // 칸마다 쓰러짐 덮개와 남은 부활 시간 글자 (처음 쓰러질 때 만든다)
    private Text[] _reviveTexts = Array.Empty<Text>();
    private UI_CommandHint[] _hints = Array.Empty<UI_CommandHint>();
    private float _nextRefreshTime;

    private void Awake()
    {
        _hints = new UI_CommandHint[_slots.Length];
        _ringFills = new Image[_slots.Length];
        for (int i = 0; i < _slots.Length; i++)
        {
            Slot slot = _slots[i];
            if (slot.Root == null)
            {
                continue;
            }

            Transform ringFill = slot.Health != null ? slot.Health.transform.Find("HealthRing_Fill") : null;
            _ringFills[i] = ringFill != null ? ringFill.GetComponent<Image>() : null;
            if (_ringFills[i] != null)
            {
                // 남은 체력은 위 문양 왼쪽에 고정한다. 오른쪽 끝부터 시계 방향으로 줄어든다.
                _ringFills[i].type = Image.Type.Filled;
                _ringFills[i].fillMethod = Image.FillMethod.Radial360;
                _ringFills[i].fillOrigin = (int)Image.Origin360.Top;
                _ringFills[i].fillClockwise = false;
                _ringFills[i].rectTransform.localRotation = Quaternion.Euler(0f, 0f, BoneCounter.RingPlaqueHalfAngle * Mathf.Rad2Deg);
                slot.Health.SetFillSpan(1f - BoneCounter.RingPlaqueHalfAngle / Mathf.PI);
            }

            // 빛과 별은 체력 링 둘레에 두르고, 링이 없으면 초상화 둘레에 두른다
            RectTransform area = slot.Health != null ? (RectTransform)slot.Health.transform
                : slot.Portrait != null ? slot.Portrait.rectTransform
                : null;
            if (slot.Health != null)
            {
                // 위아래 판만 둔다 (작은 링에서는 좌우 문양이 체력 띠를 가리고 복잡해 보인다). 색은 플레이어 구슬 판과 같은 흰색
                Image crest = UIKit.CreateImage("StoneCrest", area, BoneCounter.RingPlaques, Color.white);
                UIKit.Stretch(crest.rectTransform);
            }

            // 11/26 회의: 동료 궁극기 지시를 뺐으므로 지시 타이밍 힌트(UI_CommandHint)는 붙이지 않는다
        }
    }

    private void OnEnable()
    {
        _nextRefreshTime = 0f;
    }

    // 상태 색은 실제 체력을 읽는다. 채움 애니메이션을 기다렸다가 한 번 더 지연시키지 않는다.
    private void LateUpdate()
    {
        for (int i = 0; i < _slots.Length && i < _ringFills.Length; i++)
        {
            Image fill = _ringFills[i];
            if (fill == null || _slots[i].Root == null || !_slots[i].Root.activeSelf)
            {
                continue;
            }

            float ratio = _slots[i].Health.Ratio;
            Color target = RingColor(ratio);
            fill.color = ratio <= 0f || ratio >= 1f
                ? target
                : Color.Lerp(fill.color, target, 1f - Mathf.Exp(-ColorFollowSpeed * Time.unscaledDeltaTime));
        }
    }

    private Color RingColor(float ratio)
    {
        return ratio < _dangerRatio ? _dangerColor : ratio < _cautionRatio ? _cautionColor : _safeColor;
    }

    private void Update()
    {
        if (Time.unscaledTime < _nextRefreshTime)
        {
            return;
        }

        _nextRefreshTime = Time.unscaledTime + RefreshInterval;
        Refresh();
    }

    private void Refresh()
    {
        if (_shown.Length != _slots.Length)
        {
            _shown = new GameObject[_slots.Length];
            _reviveTexts = new Text[_slots.Length];
        }

        int slotIndex = 0;
        foreach (Member member in _members)
        {
            foreach (PartyMember companion in Party.Members)
            {
                if (slotIndex >= _slots.Length)
                {
                    break;
                }

                if (companion.IsPlayer || companion.Object == null || companion.Class != member.ClassType)
                {
                    continue;
                }

                Show(slotIndex++, member, companion);
            }
        }

        for (; slotIndex < _slots.Length; slotIndex++)
        {
            Hide(slotIndex);
        }
    }

    private void Show(int index, Member member, PartyMember companion)
    {
        Slot slot = _slots[index];
        if (_shown[index] != companion.Object)
        {
            _shown[index] = companion.Object;
            if (slot.Portrait != null)
            {
                slot.Portrait.sprite = member.Portrait;
            }

            if (slot.Name != null)
            {
                slot.Name.text = member.Name;
            }
        }

        if (slot.Root != null && !slot.Root.activeSelf)
        {
            slot.Root.SetActive(true);
        }

        if (slot.Health != null)
        {
            bool changedHealth = !ReferenceEquals(slot.Health.Health, companion.Health);
            slot.Health.Bind(companion.Health);
            if (changedHealth && _ringFills[index] != null)
            {
                _ringFills[index].color = RingColor(slot.Health.Ratio);
            }
        }

        if (index < _hints.Length && _hints[index] != null)
        {
            _hints[index].Bind(companion.Object, companion.Class);
        }

        ShowRevive(index, companion.Object.TryGetComponent(out CompanionRevival revival) && revival.IsDowned
            ? Mathf.CeilToInt(revival.RemainingSeconds)
            : -1);
    }

    // 쓰러진 동료: 초상화를 어둡게 덮고 가운데에 남은 부활 시간(초). seconds < 0이면 숨긴다
    private void ShowRevive(int index, int seconds)
    {
        Text text = _reviveTexts[index];
        if (seconds < 0)
        {
            if (text != null && text.transform.parent.gameObject.activeSelf)
            {
                text.transform.parent.gameObject.SetActive(false);
            }

            return;
        }

        if (text == null)
        {
            text = _reviveTexts[index] = CreateReviveOverlay(_slots[index]);
            if (text == null)
            {
                return;
            }
        }

        text.transform.parent.gameObject.SetActive(true);
        text.text = seconds.ToString();
    }

    private Text CreateReviveOverlay(Slot slot)
    {
        Transform portrait = slot.Portrait != null ? slot.Portrait.transform : slot.Root != null ? slot.Root.transform : null;
        if (portrait == null)
        {
            return null;
        }

        var shadeObject = new GameObject("ReviveShade", typeof(RectTransform), typeof(Image));
        shadeObject.transform.SetParent(portrait, false);
        var shadeRect = (RectTransform)shadeObject.transform;
        shadeRect.anchorMin = Vector2.zero;
        shadeRect.anchorMax = Vector2.one;
        shadeRect.offsetMin = shadeRect.offsetMax = Vector2.zero;
        Image shade = shadeObject.GetComponent<Image>();
        shade.color = _downedShade;
        shade.raycastTarget = false;
        // 원형 초상화면 같은 모양으로 덮는다
        if (slot.Portrait != null)
        {
            shade.sprite = slot.Portrait.sprite;
            shade.type = slot.Portrait.type;
        }

        var textObject = new GameObject("ReviveSeconds", typeof(RectTransform), typeof(Text), typeof(Outline));
        textObject.transform.SetParent(shadeRect, false);
        var textRect = (RectTransform)textObject.transform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = textRect.offsetMax = Vector2.zero;
        Text text = textObject.GetComponent<Text>();
        text.font = UIKit.Font;
        text.fontSize = _reviveFontSize;
        text.fontStyle = UIKit.Style(FontStyle.Bold);
        text.alignment = TextAnchor.MiddleCenter;
        text.color = _reviveTextColor;
        text.raycastTarget = false;
        textObject.GetComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
        return text;
    }

    private void Hide(int index)
    {
        Slot slot = _slots[index];
        _shown[index] = null;
        if (slot.Root != null && slot.Root.activeSelf)
        {
            slot.Root.SetActive(false);
        }

        if (slot.Health != null)
        {
            slot.Health.Bind(null);
        }

        ShowRevive(index, -1);
        if (index < _hints.Length && _hints[index] != null)
        {
            _hints[index].Bind(null, default);
        }
    }
}
