using System;
using BoneBreaker;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// HUD 파티 표시: 조작 중인 캐릭터를 뺀 나머지 직업의 초상화와 이름을 파티 칸에 차례로 넣는다.
/// Tab으로 조작 캐릭터가 바뀌면 다시 채운다. 남는 칸은 숨긴다.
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
    }

    [Tooltip("직업별 초상화와 이름. 이 순서대로 파티 칸을 채운다.")]
    [SerializeField] private Member[] _members;
    [SerializeField] private Slot[] _slots;

    private PlayerSkill _current;
    private float _nextSearchTime;

    private void Update()
    {
        if ((_current != null && _current.IsControlled) || Time.unscaledTime < _nextSearchTime)
        {
            return;
        }

        var controlled = PlayerSkill.FindControlled();
        if (controlled == null)
        {
            _nextSearchTime = Time.unscaledTime + SearchInterval;
            return;
        }

        _current = controlled;
        Fill(controlled.ClassType);
    }

    private void Fill(ClassType controlled)
    {
        int slotIndex = 0;
        foreach (Member member in _members)
        {
            if (member.ClassType == controlled || slotIndex >= _slots.Length)
            {
                continue;
            }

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

        for (; slotIndex < _slots.Length; slotIndex++)
        {
            if (_slots[slotIndex].Root != null)
            {
                _slots[slotIndex].Root.SetActive(false);
            }
        }
    }
}
