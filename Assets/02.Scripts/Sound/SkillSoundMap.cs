using System;
using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 직업·스킬 슬롯 → 시전·반복·적중 소리 짝. 공용 SkillData에 소리 칸을 두지 않으려고 따로 둔다.
    /// 플레이어와 동료가 같은 짝을 쓴다. 스킬 중간 순간(착지·폭발 등)은 스킬 코드가 직접 부른다 (「사운드 연결 위치」 B).
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Sound/Skill Sound Map", fileName = "SkillSoundMap")]
    public sealed class SkillSoundMap : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            public ClassType Class;
            public SkillSlot Slot;

            [Tooltip("시전 시작 순간")]
            public SoundId Cast;

            [Tooltip("시전 시작부터 끝까지 반복")]
            public SoundId Loop;

            [Tooltip("이 스킬의 적중")]
            public SoundId Hit;
        }

        [SerializeField] private List<Entry> _entries = new List<Entry>();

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
        public void EditorSet(ClassType classType, SkillSlot slot, SoundId cast, SoundId loop, SoundId hit)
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
