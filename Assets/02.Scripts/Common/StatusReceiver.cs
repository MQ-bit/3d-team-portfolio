using System;
using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 적·플레이어·동료 공용 상태 이상 수신기 (JU12 / JU13-2). 겹침 규칙은 IStatusReceiver 주석을 따른다.
    /// 지속시간·배율은 거는 쪽이 StatusEffect에 담아 오고, 여기서는 겹침·만료·알림만 처리한다.
    /// 같은 GameObject에 IStatusFilter가 있으면 받을지와 지속시간을 먼저 물어본다.
    /// </summary>
    [DisallowMultipleComponent]
    public class StatusReceiver : MonoBehaviour, IStatusReceiver
    {
        private struct Entry
        {
            public StatusEffect Effect;
            /// <summary>Time.time 기준 만료 시각. 무기한이면 PositiveInfinity.</summary>
            public float Until;
            /// <summary>걸 때 Source가 있었는지. 있었던 Source가 사라지면 무기한 효과를 푼다.</summary>
            public bool HadSource;
        }

        private static readonly StatusType[] AllTypes = (StatusType[])Enum.GetValues(typeof(StatusType));

        private readonly List<Entry> _entries = new List<Entry>();
        private IStatusFilter _filter;
        private IHealth _health;
        private float _moveSpeedMultiplier = 1f;

        public event Action<StatusType, bool> StatusChanged;

        public float MoveSpeedMultiplier => _moveSpeedMultiplier;

        private void Awake()
        {
            _filter = GetComponent<IStatusFilter>();
            _health = GetComponent<IHealth>();
        }

        private void OnEnable()
        {
            if (_health != null)
                _health.Died += ClearAll;
        }

        private void OnDisable()
        {
            if (_health != null)
                _health.Died -= ClearAll;

            // 풀 재사용 때 이전 상태가 남지 않게 한다
            ClearAll();
        }

        private void Update()
        {
            if (_entries.Count == 0)
                return;

            float now = Time.time;
            int removedMask = 0;
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                Entry entry = _entries[i];
                bool isExpired = entry.Until <= now;
                // 무기한 효과(붙잡힘 등)는 건 쪽이 죽거나 풀로 돌아가면 풀어 준다
                bool isSourceGone = float.IsPositiveInfinity(entry.Until) && entry.HadSource
                                    && (entry.Effect.Source == null || !entry.Effect.Source.activeInHierarchy);
                if (!isExpired && !isSourceGone)
                    continue;

                removedMask |= 1 << (int)entry.Effect.Type;
                _entries.RemoveAt(i);
            }

            if (removedMask != 0)
                NotifyRemoved(removedMask);
        }

        public bool Has(StatusType type)
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].Effect.Type == type)
                    return true;
            }

            return false;
        }

        public bool TryGet(StatusType type, out StatusEffect effect)
        {
            int best = -1;
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].Effect.Type != type)
                    continue;
                if (best < 0 || _entries[i].Until > _entries[best].Until)
                    best = i;
            }

            effect = best >= 0 ? _entries[best].Effect : default;
            return best >= 0;
        }

        public void Apply(in StatusEffect effect)
        {
            if (_health != null && !_health.IsAlive)
                return;

            bool isIndefinite = effect.Duration <= 0f;
            float duration = effect.Duration;
            if (_filter != null && !_filter.Filter(effect, ref duration))
                return;
            // 내성으로 시간이 0이 되면 걸리지 않은 것으로 본다 (TryGet도 false)
            if (!isIndefinite && duration <= 0f)
                return;

            Entry entry = new Entry
            {
                Effect = isIndefinite
                    ? effect
                    : new StatusEffect(effect.Type, duration, effect.Magnitude, effect.Source, effect.SourceSkill, effect.SourceKind),
                Until = isIndefinite ? float.PositiveInfinity : Time.time + duration,
                HadSource = effect.Source != null
            };

            bool had = Has(effect.Type);
            int index = FindSameSource(effect);
            if (index < 0)
                _entries.Add(entry);
            else if (entry.Until >= _entries[index].Until)
                _entries[index] = entry;

            RefreshMoveSpeedMultiplier();
            // 목록 수정을 끝낸 뒤에 알린다. 구독자가 콜백 안에서 Apply·Remove를 불러도 된다
            if (!had)
                StatusChanged?.Invoke(effect.Type, true);
        }

        public void Remove(StatusType type, SkillData sourceSkill = null)
        {
            bool isRemoved = false;
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                StatusEffect effect = _entries[i].Effect;
                if (effect.Type != type || (sourceSkill != null && effect.SourceSkill != sourceSkill))
                    continue;

                _entries.RemoveAt(i);
                isRemoved = true;
            }

            if (isRemoved)
                NotifyRemoved(1 << (int)type);
        }

        /// <summary>모든 상태를 풀고 걸려 있던 종류마다 StatusChanged(type, false)를 알린다. 사망·비활성화 때 자동으로 불린다.</summary>
        public void ClearAll()
        {
            if (_entries.Count == 0)
                return;

            int removedMask = 0;
            for (int i = 0; i < _entries.Count; i++)
            {
                removedMask |= 1 << (int)_entries[i].Effect.Type;
            }

            _entries.Clear();
            NotifyRemoved(removedMask);
        }

        // 같은 종류·같은 출처(Source, SourceSkill)의 항목. Slow와 Marked도 이 키로 출처별 공존이 된다
        private int FindSameSource(in StatusEffect effect)
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                StatusEffect other = _entries[i].Effect;
                if (other.Type == effect.Type && other.Source == effect.Source && other.SourceSkill == effect.SourceSkill)
                    return i;
            }

            return -1;
        }

        // removedMask의 종류 중 남은 항목이 없는 것만 풀렸다고 알린다
        private void NotifyRemoved(int removedMask)
        {
            RefreshMoveSpeedMultiplier();
            foreach (StatusType type in AllTypes)
            {
                if ((removedMask & (1 << (int)type)) != 0 && !Has(type))
                    StatusChanged?.Invoke(type, false);
            }
        }

        private void RefreshMoveSpeedMultiplier()
        {
            float slowest = 1f;
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].Effect.Type == StatusType.Slow)
                    slowest = Mathf.Min(slowest, _entries[i].Effect.Magnitude);
            }

            _moveSpeedMultiplier = slowest;
        }
    }
}
