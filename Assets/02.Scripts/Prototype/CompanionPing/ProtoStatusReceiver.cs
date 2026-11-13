using System;
using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker.Prototype
{
    /// <summary>
    /// 프로토타입용 최소 상태 이상 구현 (넘어짐·붙잡힘·둔화). 실제 StatusReceiver(JU13-2)가 생기면 교체한다.
    /// </summary>
    [DisallowMultipleComponent]
    public class ProtoStatusReceiver : MonoBehaviour, IStatusReceiver
    {
        private readonly List<(StatusEffect effect, float until)> _effects = new List<(StatusEffect, float)>();

        public event Action<StatusType, bool> StatusChanged;

        public float MoveSpeedMultiplier
        {
            get
            {
                float slowest = 1f;
                foreach ((StatusEffect effect, float until) entry in _effects)
                {
                    if (entry.effect.Type == StatusType.Slow)
                        slowest = Mathf.Min(slowest, entry.effect.Magnitude);
                }

                return slowest;
            }
        }

        private void Update()
        {
            float now = Time.time;
            for (int i = _effects.Count - 1; i >= 0; i--)
            {
                if (_effects[i].until <= now)
                {
                    StatusType type = _effects[i].effect.Type;
                    _effects.RemoveAt(i);
                    if (!Has(type))
                        StatusChanged?.Invoke(type, false);
                }
            }
        }

        public bool Has(StatusType type)
        {
            foreach ((StatusEffect effect, float until) entry in _effects)
            {
                if (entry.effect.Type == type)
                    return true;
            }

            return false;
        }

        public bool TryGet(StatusType type, out StatusEffect effect)
        {
            foreach ((StatusEffect effect, float until) entry in _effects)
            {
                if (entry.effect.Type == type)
                {
                    effect = entry.effect;
                    return true;
                }
            }

            effect = default;
            return false;
        }

        public void Apply(in StatusEffect effect)
        {
            bool had = Has(effect.Type);
            StatusType type = effect.Type;
            _effects.RemoveAll(e => e.effect.Type == type);
            float until = effect.Duration > 0f ? Time.time + effect.Duration : float.PositiveInfinity;
            _effects.Add((effect, until));
            if (!had)
                StatusChanged?.Invoke(effect.Type, true);
        }

        public void Remove(StatusType type, SkillData sourceSkill = null)
        {
            bool removed = _effects.RemoveAll(e => e.effect.Type == type && (sourceSkill == null || e.effect.SourceSkill == sourceSkill)) > 0;
            if (removed && !Has(type))
                StatusChanged?.Invoke(type, false);
        }
    }
}
