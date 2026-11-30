using System;
using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 적·플레이어·동료 공용 상태 효과 수신기 (JU12 / JU13-2). 버프·디버프·CC를 모두 받는다. 겹침 규칙은 IStatusReceiver 주석을 따른다.
    /// 지속시간·배율은 거는 쪽이 StatusEffect에 담아 오고, 여기서는 겹침·만료·알림만 처리한다.
    /// 같은 GameObject의 IStatusFilter를 모두 물어본다 (하나라도 거부하면 받지 않는다). 버프(StatusCategory.Buff)는 묻지 않는다.
    /// 효과별 연출은 같은 오브젝트의 StatusVfxPresenter가 맡는다. 없으면 Awake에서 붙인다 (프리팹을 고치지 않아도 된다).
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
        private IStatusFilter[] _filters;
        private IHealth _health;
        private float _moveSpeedMultiplier = 1f;

        public event Action<StatusType, bool> StatusChanged;

        /// <summary>효과가 걸리거나 풀리거나 연출 세기가 바뀌었다 (종류 없는 버프 포함). 연출(StatusVfxPresenter)·아이콘이 목록을 다시 읽는다.</summary>
        public event Action EffectsChanged;

        public float MoveSpeedMultiplier => _moveSpeedMultiplier;

        private void Awake()
        {
            _filters = GetComponents<IStatusFilter>();
            _health = GetComponent<IHealth>();
            if (!TryGetComponent(out StatusVfxPresenter _))
                gameObject.AddComponent<StatusVfxPresenter>();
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
            bool isRemoved = false;
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                Entry entry = _entries[i];
                bool isExpired = entry.Until <= now;
                // 무기한 효과(붙잡힘 등)는 건 쪽이 죽거나 풀로 돌아가면 풀어 준다
                bool isSourceGone = float.IsPositiveInfinity(entry.Until) && entry.HadSource
                                    && (entry.Effect.Source == null || !entry.Effect.Source.activeInHierarchy);
                if (!isExpired && !isSourceGone)
                    continue;

                removedMask |= TypeBit(entry.Effect);
                isRemoved = true;
                _entries.RemoveAt(i);
            }

            if (isRemoved)
                NotifyRemoved(removedMask);
        }

        public bool Has(StatusType type)
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                if (IsType(_entries[i].Effect, type))
                    return true;
            }

            return false;
        }

        public bool Has(StatusDef def)
        {
            if (def == null)
                return false;

            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].Effect.Def == def)
                    return true;
            }

            return false;
        }

        public bool TryGet(StatusType type, out StatusEffect effect)
        {
            int best = -1;
            for (int i = 0; i < _entries.Count; i++)
            {
                if (!IsType(_entries[i].Effect, type))
                    continue;
                if (best < 0 || _entries[i].Until > _entries[best].Until)
                    best = i;
            }

            effect = best >= 0 ? _entries[best].Effect : default;
            return best >= 0;
        }

        /// <summary>걸려 있는 효과를 results에 담는다 (results는 먼저 비운다). 연출·아이콘용.</summary>
        public void CopyActive(List<StatusEffect> results)
        {
            results.Clear();
            for (int i = 0; i < _entries.Count; i++)
            {
                results.Add(_entries[i].Effect);
            }
        }

        public void Apply(in StatusEffect effect)
        {
            if (_health != null && !_health.IsAlive)
                return;

            bool isIndefinite = effect.Duration <= 0f;
            float duration = effect.Duration;
            if (!effect.IsBuff && !PassFilters(effect, ref duration))
                return;
            // 내성으로 시간이 0이 되면 걸리지 않은 것으로 본다 (TryGet도 false)
            if (!isIndefinite && duration <= 0f)
                return;

            var entry = new Entry
            {
                Effect = isIndefinite ? effect : effect.WithDuration(duration),
                Until = isIndefinite ? float.PositiveInfinity : Time.time + duration,
                HadSource = effect.Source != null
            };

            bool had = effect.HasType && Has(effect.Type);
            bool isChanged = false;
            int index = FindSameSource(effect);
            if (index < 0)
            {
                _entries.Add(entry);
                isChanged = true;
            }
            else
            {
                Entry old = _entries[index];
                bool isOverwrite = effect.Def != null && effect.Def.Stacking == StatusStacking.Overwrite;
                if (isOverwrite || entry.Until >= old.Until)
                {
                    _entries[index] = entry;
                    // 같은 효과의 시간만 갱신한 것은 연출에 알릴 필요가 없다 (둔화 장판처럼 자주 다시 거는 효과)
                    isChanged = !Mathf.Approximately(old.Effect.Intensity, entry.Effect.Intensity);
                }
            }

            RefreshMoveSpeedMultiplier();
            // 목록 수정을 끝낸 뒤에 알린다. 구독자가 콜백 안에서 Apply·Remove를 불러도 된다
            if (effect.HasType && !had)
                StatusChanged?.Invoke(effect.Type, true);
            if (isChanged)
                EffectsChanged?.Invoke();
        }

        public void Remove(StatusType type, SkillData sourceSkill = null)
        {
            bool isRemoved = false;
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                StatusEffect effect = _entries[i].Effect;
                if (!IsType(effect, type) || (sourceSkill != null && effect.SourceSkill != sourceSkill))
                    continue;

                _entries.RemoveAt(i);
                isRemoved = true;
            }

            if (isRemoved)
                NotifyRemoved(1 << (int)type);
        }

        public void Remove(StatusDef def, GameObject source = null)
        {
            if (def == null)
                return;

            int removedMask = 0;
            bool isRemoved = false;
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                StatusEffect effect = _entries[i].Effect;
                if (effect.Def != def || (source != null && effect.Source != source))
                    continue;

                removedMask |= TypeBit(effect);
                _entries.RemoveAt(i);
                isRemoved = true;
            }

            if (isRemoved)
                NotifyRemoved(removedMask);
        }

        /// <summary>모든 상태를 풀고 걸려 있던 종류마다 StatusChanged(type, false)를 알린다. 사망·비활성화 때 자동으로 불린다.</summary>
        public void ClearAll()
        {
            if (_entries.Count == 0)
                return;

            int removedMask = 0;
            for (int i = 0; i < _entries.Count; i++)
            {
                removedMask |= TypeBit(_entries[i].Effect);
            }

            _entries.Clear();
            NotifyRemoved(removedMask);
        }

        private bool PassFilters(in StatusEffect effect, ref float duration)
        {
            if (_filters == null)
                return true;

            foreach (IStatusFilter filter in _filters)
            {
                if (!filter.Filter(effect, ref duration))
                    return false;
            }

            return true;
        }

        // 같은 효과·같은 출처(Source, SourceSkill)의 항목. Slow와 Marked도 이 키로 출처별 공존이 된다.
        // StatusDef로 건 효과는 StatusDef가 같아야 같은 효과다 (같은 종류라도 연출이 다르면 따로 둔다)
        private int FindSameSource(in StatusEffect effect)
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                StatusEffect other = _entries[i].Effect;
                if (other.Def != effect.Def || (effect.Def == null && other.Type != effect.Type))
                    continue;
                if (other.Source == effect.Source && other.SourceSkill == effect.SourceSkill)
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

            EffectsChanged?.Invoke();
        }

        private void RefreshMoveSpeedMultiplier()
        {
            float slowest = 1f;
            for (int i = 0; i < _entries.Count; i++)
            {
                if (IsType(_entries[i].Effect, StatusType.Slow))
                    slowest = Mathf.Min(slowest, _entries[i].Effect.Magnitude);
            }

            _moveSpeedMultiplier = slowest;
        }

        private static bool IsType(in StatusEffect effect, StatusType type)
        {
            return effect.HasType && effect.Type == type;
        }

        private static int TypeBit(in StatusEffect effect)
        {
            return effect.HasType ? 1 << (int)effect.Type : 0;
        }
    }
}
