using System;
using BoneBreaker;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// HUD 파티 표시: Party에 등록된 동료(플레이어가 조종하지 않는 파티원)를 직업 순서대로 파티 칸에 넣는다.
/// 칸마다 그 동료 직업의 초상화와 이름을 보여 주고, 원형 체력 링(UI_HealthGauge)을 그 동료의 체력에 연결한다.
/// 동료는 나중에 합류하거나(구출) 빠질 수 있고 조종 캐릭터도 바뀌므로, Party를 주기적으로 다시 읽는다 (Party에는 이벤트가 없다).
/// 합류하지 않은 직업의 칸은 숨긴다.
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

    [Tooltip("직업별 초상화와 이름. 이 순서대로 파티 칸을 채운다.")]
    [SerializeField] private Member[] _members;
    [SerializeField] private Slot[] _slots;

    // 칸마다 지금 보여 주는 동료 (없으면 null)
    private GameObject[] _shown = Array.Empty<GameObject>();
    private float _nextRefreshTime;

    private void OnEnable()
    {
        _nextRefreshTime = 0f;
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
            slot.Health.Bind(companion.Health);
        }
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
    }
}
