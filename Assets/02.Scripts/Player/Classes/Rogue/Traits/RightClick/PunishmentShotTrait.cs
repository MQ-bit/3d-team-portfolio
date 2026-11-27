using System;
using BoneBreaker;
using UnityEngine;

public sealed class PunishmentShotTrait : TraitBehaviour
{
    [SerializeField, Min(1f)] private float _cooldownRate;

    public float CooldownRate => _cooldownRate;

    public override IDisposable Bind(TraitHost host)
    {
        return host.Cooldowns != null && host.Owner.TryGetComponent(out RogueHatred hatred)
            ? new Binding(host, hatred, _cooldownRate)
            : null;
    }

    private sealed class Binding : IDisposable
    {
        private readonly TraitHost _host;
        private readonly ISkillCooldowns _cooldowns;
        private readonly RogueHatred _hatred;
        private readonly float _rate;
        private bool _boosted;

        public Binding(TraitHost host, RogueHatred hatred, float rate)
        {
            _host = host;
            _cooldowns = host.Cooldowns;
            _hatred = hatred;
            _rate = rate;
            _hatred.StacksChanged += UpdateRate;
            _cooldowns.CooldownChanged += OnCooldownChanged;
            UpdateRate();
        }

        private void OnCooldownChanged(SkillSlot slot)
        {
            if (slot == SkillSlot.Heavy)
                UpdateRate();
        }

        private void UpdateRate()
        {
            bool boosted = _hatred.IsMaxed;
            _cooldowns.SetRateMultiplier(SkillSlot.Heavy, this, boosted ? _rate : 1f);
            // 증오가 최대가 되어 다발 사격 쿨타임이 빨라지기 시작하는 순간: 발밑 펄스와 우클릭 칸 반짝임
            if (boosted && !_boosted)
                TraitFeedback.Boost(_host, SkillSlot.Heavy);
            _boosted = boosted;
        }

        public void Dispose()
        {
            if (_hatred != null)
                _hatred.StacksChanged -= UpdateRate;
            _cooldowns.CooldownChanged -= OnCooldownChanged;
            _cooldowns.SetRateMultiplier(SkillSlot.Heavy, this, 1f);
        }
    }
}
