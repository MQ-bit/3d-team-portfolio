using System;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 우클릭 추가 특성 "과부하": 마력탄이 내 중력장에 감전된(둔화된) 적을 맞힐 때마다 우클릭 쿨타임이 줄어든다. 중력장 하나(시전 한 번)당 줄일 수 있는 양에는 상한이 있다.
    /// 감전 여부는 대상의 둔화 상태가 내 우클릭에서 왔는지로 본다 (중력장이 둔화를 계속 다시 거므로 범위를 나가면 곧 풀린다).
    /// </summary>
    public sealed class CounterShotTrait : TraitBehaviour
    {
        private const string CapKey = "Overload";

        [SerializeField, Min(0f)] private float _reductionPerHit;
        [SerializeField, Min(0f)] private float _maxPerField;

        public override IDisposable Bind(TraitHost host)
        {
            return host.Combat != null && host.Cooldowns != null ? new Binding(host, this) : null;
        }

        private sealed class Binding : IDisposable
        {
            private readonly TraitHost _host;
            private readonly CounterShotTrait _trait;

            public Binding(TraitHost host, CounterShotTrait trait)
            {
                _host = host;
                _trait = trait;
                _host.Combat.HitLanded += OnHit;
            }

            private void OnHit(HitReport report)
            {
                if (report.Info.Attacker != _host.Owner || SkillDamage.IsDealingBonus || report.Info.Slot != SkillSlot.Basic ||
                    report.Target is not Component target || !target.TryGetComponent(out IStatusReceiver receiver) ||
                    !receiver.TryGet(StatusType.Slow, out StatusEffect slow) || slow.Source != _host.Owner ||
                    slow.SourceSkill == null || slow.SourceSkill.Slot != SkillSlot.Heavy)
                {
                    return;
                }

                if (_host.Cooldowns.Reduce(SkillSlot.Heavy, _trait._reductionPerHit, CapKey, _trait._maxPerField) > 0f)
                {
                    _host.Timers.TryProc(_host.Trait, 0f);
                    TraitFeedback.Boost(_host, SkillSlot.Heavy);
                }
            }

            public void Dispose()
            {
                _host.Combat.HitLanded -= OnHit;
            }
        }
    }
}
