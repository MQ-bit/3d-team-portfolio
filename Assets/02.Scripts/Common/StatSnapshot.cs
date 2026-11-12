using System.Collections.Generic;

namespace BoneBreaker
{
    /// <summary>
    /// 적용 중인 특성을 합친 불변 객체. 특성·선택지가 바뀔 때만 새로 만든다 (TraitRunner).
    /// 계산 순서: 기본값 → Add 모두 → Mul 모두 → Override가 있으면 그 값 (Override가 여럿이면 마지막 값).
    /// </summary>
    public sealed class StatSnapshot
    {
        public static readonly StatSnapshot Empty = new StatSnapshot(null);

        private sealed class Entry
        {
            public float Add;
            public float Mul = 1f;
            public bool HasOverride;
            public float OverrideValue;
        }

        private readonly Dictionary<(SkillSlot, string), Entry> _entries = new Dictionary<(SkillSlot, string), Entry>();

        public StatSnapshot(IEnumerable<TraitData> activeTraits)
        {
            if (activeTraits == null)
            {
                return;
            }

            foreach (TraitData trait in activeTraits)
            {
                if (trait == null)
                {
                    continue;
                }

                foreach (StatModifier modifier in trait.Modifiers)
                {
                    (SkillSlot, string) key = (modifier.Slot, modifier.Key);
                    if (!_entries.TryGetValue(key, out Entry entry))
                    {
                        entry = new Entry();
                        _entries.Add(key, entry);
                    }

                    switch (modifier.Op)
                    {
                        case ModOp.Add:
                            entry.Add += modifier.Value;
                            break;
                        case ModOp.Mul:
                            entry.Mul *= modifier.Value;
                            break;
                        case ModOp.Override:
                            entry.HasOverride = true;
                            entry.OverrideValue = modifier.Value;
                            break;
                    }
                }
            }
        }

        /// <summary>
        /// baseValue에 해당 슬롯·이름의 수정을 적용한 값. 수정이 없으면 baseValue 그대로.
        /// Slot이 None인 수정(직업 공통)은 모든 슬롯에 함께 적용한다. Override는 슬롯 수정이 공통 수정보다 우선이다.
        /// </summary>
        public float Resolve(SkillSlot slot, string key, float baseValue)
        {
            if (_entries.Count == 0)
            {
                return baseValue;
            }

            _entries.TryGetValue((slot, key), out Entry own);
            Entry common = null;
            if (slot != SkillSlot.None)
            {
                _entries.TryGetValue((SkillSlot.None, key), out common);
            }

            if (own == null && common == null)
            {
                return baseValue;
            }

            if (own != null && own.HasOverride)
            {
                return own.OverrideValue;
            }

            if (common != null && common.HasOverride)
            {
                return common.OverrideValue;
            }

            float add = (own?.Add ?? 0f) + (common?.Add ?? 0f);
            float mul = (own?.Mul ?? 1f) * (common?.Mul ?? 1f);
            return (baseValue + add) * mul;
        }

        /// <summary>켜고 끄는 값. 0/1 수치로 저장하고 0.5보다 크면 true.</summary>
        public bool Flag(SkillSlot slot, string key, bool baseValue)
        {
            return Resolve(slot, key, baseValue ? 1f : 0f) > 0.5f;
        }
    }
}
