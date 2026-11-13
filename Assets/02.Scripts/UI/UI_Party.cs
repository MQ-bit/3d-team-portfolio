using System;
using BoneBreaker;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// HUD 파티 표시: 조작 중인 캐릭터를 뺀 나머지 직업의 초상화와 이름을 파티 칸에 차례로 넣는다.
/// Tab으로 조작 캐릭터가 바뀌면 다시 채운다. 남는 칸은 숨긴다.
/// 칸마다 원형 체력 링(UI_HealthGauge)을 그 직업의 동료(Party에 등록된 캐릭터) 체력에 연결한다.
/// 동료는 나중에 합류하거나(구출) 빠질 수 있으므로 연결은 주기적으로 다시 확인한다.
/// </summary>
public class UI_Party : MonoBehaviour
{
    private const float SearchInterval = 0.25f;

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

    private ClassType[] _slotClasses = Array.Empty<ClassType>();
    private int _usedSlots;
    private PlayerSkill _current;
    private float _nextSearchTime;

    private void Update()
    {
        if (Time.unscaledTime < _nextSearchTime)
        {
            return;
        }

        _nextSearchTime = Time.unscaledTime + SearchInterval;
        if (_current == null || !_current.IsControlled)
        {
            var controlled = PlayerSkill.FindControlled();
            if (controlled != null)
            {
                _current = controlled;
                Fill(controlled.ClassType);
            }
        }

        BindHealth();
    }

    private void Fill(ClassType controlled)
    {
        if (_slotClasses.Length != _slots.Length)
        {
            _slotClasses = new ClassType[_slots.Length];
        }

        int slotIndex = 0;
        foreach (Member member in _members)
        {
            if (member.ClassType == controlled || slotIndex >= _slots.Length)
            {
                continue;
            }

            _slotClasses[slotIndex] = member.ClassType;
            Slot slot = _slots[slotIndex++];
            if (slot.Portrait != null)
            {
                slot.Portrait.sprite = member.Portrait;
            }

            if (slot.Name != null)
            {
                slot.Name.text = member.Name;
            }

            if (slot.Root != null)
            {
                slot.Root.SetActive(true);
            }
        }

        _usedSlots = slotIndex;
        for (; slotIndex < _slots.Length; slotIndex++)
        {
            if (_slots[slotIndex].Root != null)
            {
                _slots[slotIndex].Root.SetActive(false);
            }

            if (_slots[slotIndex].Health != null)
            {
                _slots[slotIndex].Health.Bind(null);
            }
        }
    }

    // 칸의 직업과 같은 동료를 Party에서 찾아 링에 연결한다 (없으면 빈 링)
    private void BindHealth()
    {
        for (int i = 0; i < _usedSlots; i++)
        {
            if (_slots[i].Health != null)
            {
                _slots[i].Health.Bind(FindCompanionHealth(_slotClasses[i]));
            }
        }
    }

    private IHealth FindCompanionHealth(ClassType classType)
    {
        GameObject controlled = _current != null ? _current.gameObject : null;
        foreach (PartyMember member in Party.Members)
        {
            if (member.Class == classType && member.Object != null && member.Object != controlled)
            {
                return member.Health;
            }
        }

        return null;
    }
}
