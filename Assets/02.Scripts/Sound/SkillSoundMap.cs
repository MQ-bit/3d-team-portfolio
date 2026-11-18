using System;
using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 직업·스킬 슬롯 → 시전·반복·적중 소리 이름표. 공용 SkillData에 소리 칸을 두지 않으려고 따로 둔다.
    /// 플레이어와 동료가 같은 짝을 쓴다. 스킬 중간 순간(착지·폭발 등)은 스킬 코드가 직접 부른다 (「사운드 연결 위치」 B).
    /// 칸에는 이름표 문자열(예: Skill_Whirlwind_Loop)을 적는다. 비우면 그 소리는 없다.
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Sound/Skill Sound Map", fileName = "SkillSoundMap")]
    public sealed class SkillSoundMap : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            public ClassType Class;
            public SkillSlot Slot;

            [Tooltip("시전 시작 순간 (이름표)")]
            public string Cast;

            [Tooltip("시전 시작부터 끝까지 반복 (이름표)")]
            public string Loop;

            [Tooltip("이 스킬의 적중 (이름표)")]
            public string Hit;
        }

        [SerializeField] private List<Entry> _entries = new List<Entry>();

        public IReadOnlyList<Entry> Entries => _entries;

        public Entry Find(ClassType classType, SkillSlot slot)
        {
            foreach (Entry entry in _entries)
            {
                if (entry.Class == classType && entry.Slot == slot)
                {
                    return entry;
                }
            }

            return null;
        }

#if UNITY_EDITOR
        public void EditorSet(ClassType classType, SkillSlot slot, string cast, string loop, string hit)
        {
            Entry entry = Find(classType, slot);
            if (entry == null)
            {
                entry = new Entry { Class = classType, Slot = slot };
                _entries.Add(entry);
            }

            entry.Cast = cast;
            entry.Loop = loop;
            entry.Hit = hit;
        }
#endif
    }
}
