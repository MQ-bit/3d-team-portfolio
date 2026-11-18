using System;
using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    internal interface ICounterShotMarks
    {
        int ActiveTargetCount { get; }
    }

    public sealed class CounterShotTrait : TraitBehaviour
    {
        [SerializeField, Min(0f)] private float _markDuration;
        [SerializeField, Min(0f)] private float _cooldownReduction;

        public override IDisposable Bind(TraitHost host)
        {
            return host.Combat != null && host.Cooldowns != null && host.Owner.TryGetComponent(out MageAttack attack)
                ? new Binding(host, attack, this)
                : null;
        }

        private sealed class Binding : IDisposable, ICounterShotMarks
        {
            private sealed class MarkGroup
            {
                public float ExpiresAt;
                public readonly HashSet<IDamageable> Targets = new();
            }

            private readonly TraitHost _host;
            private readonly CounterShotTrait _trait;
            private readonly MageAttack _attack;
            private readonly Dictionary<int, MarkGroup> _marks = new();
            private readonly List<int> _expired = new();

            public int ActiveTargetCount
            {
                get
                {
                    int count = 0;
                    foreach (MarkGroup group in _marks.Values)
                    {
                        if (Time.time < group.ExpiresAt)
                            count += group.Targets.Count;
                    }
                    return count;
                }
            }

            public Binding(TraitHost host, MageAttack attack, CounterShotTrait trait)
            {
                _host = host;
                _trait = trait;
                _attack = attack;
                _attack.CounterShotMarks = this;
                _host.Combat.HitLanded += OnHit;
            }

            private void OnHit(HitReport report)
            {
                if (report.Info.Attacker != _host.Owner || SkillDamage.IsDealingBonus ||
                    (report.Info.Slot != SkillSlot.Heavy && report.Info.Slot != SkillSlot.Basic))
                {
                    return;
                }

                int? consumed = null;
                foreach (KeyValuePair<int, MarkGroup> entry in _marks)
                {
                    if (Time.time >= entry.Value.ExpiresAt)
                        _expired.Add(entry.Key);
                    else if (report.Info.Slot == SkillSlot.Basic && entry.Value.Targets.Contains(report.Target))
                        consumed ??= entry.Key;
                }

                foreach (int castId in _expired)
                    _marks.Remove(castId);
                _expired.Clear();

                if (report.Info.Slot == SkillSlot.Heavy && !report.Result.IsKilled)
                {
                    if (!_marks.TryGetValue(report.Info.CastId, out MarkGroup group))
                    {
                        group = new MarkGroup { ExpiresAt = Time.time + _trait._markDuration };
                        _marks.Add(report.Info.CastId, group);
                    }
                    group.Targets.Add(report.Target);
                }
                else if (consumed.HasValue)
                {
                    _marks.Remove(consumed.Value);
                    if (_host.Cooldowns.Reduce(SkillSlot.Heavy, _trait._cooldownReduction) > 0f)
                        _host.Timers.TryProc(_host.Trait, 0f);
                }
            }

            public void Dispose()
            {
                _host.Combat.HitLanded -= OnHit;
                if (_attack != null && _attack.CounterShotMarks == this)
                    _attack.CounterShotMarks = null;
            }
        }
    }
}
