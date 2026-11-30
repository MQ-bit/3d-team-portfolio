using System;
using BoneBreaker;
using UnityEngine;

public sealed class FreeShotTrait : TraitBehaviour
{
    [SerializeField, Min(1)] private int _stacksPerTarget;
    [SerializeField, Min(1)] private int _maxStacksPerAttack;

    public int StacksPerTarget => _stacksPerTarget;
    public int MaxStacksPerAttack => _maxStacksPerAttack;

    public override IDisposable Bind(TraitHost host)
    {
        return host.Owner.TryGetComponent(out RogueHatred hatred) ? new Binding(hatred, this, host) : null;
    }

    private sealed class Binding : IDisposable
    {
        private readonly RogueHatred _hatred;
        private readonly FreeShotTrait _trait;
        private readonly TraitHost _host;
        private int _lastCastId = -1;

        public Binding(RogueHatred hatred, FreeShotTrait trait, TraitHost host)
        {
            _hatred = hatred;
            _trait = trait;
            _host = host;
            _hatred.FreeShot = trait;
            if (_host.Combat != null)
                _host.Combat.HitLanded += OnHitLanded;
        }

        // 다발 사격이 적을 맞혀 증오를 얻은 시전마다 한 번: 발밑 펄스 (중첩 획득은 RogueHatred가 따로 센다)
        private void OnHitLanded(HitReport report)
        {
            if (report.Info.Slot != SkillSlot.Heavy || report.Info.Attacker != _host.Owner || !report.Result.Accepted ||
                SkillDamage.IsDealingBonus || report.Info.CastId == _lastCastId)
            {
                return;
            }
            _lastCastId = report.Info.CastId;
            TraitFeedback.Pulse(_host);
        }

        public void Dispose()
        {
            if (_host.Combat != null)
                _host.Combat.HitLanded -= OnHitLanded;
            if (_hatred != null && _hatred.FreeShot == _trait)
                _hatred.FreeShot = null;
        }
    }
}
