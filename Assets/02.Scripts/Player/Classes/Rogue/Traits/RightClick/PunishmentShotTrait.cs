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
            ? new Binding(host.Cooldowns, hatred, _cooldownRate)
            : null;
    }

    private sealed class Binding : IDisposable
    {
        private readonly ISkillCooldowns _cooldowns;
        private readonly RogueHatred _hatred;
        private readonly float _rate;

        public Binding(ISkillCooldowns cooldowns, RogueHatred hatred, float rate)
        {
            _cooldowns = cooldowns;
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
            _cooldowns.SetRateMultiplier(SkillSlot.Heavy, this, _hatred.IsMaxed ? _rate : 1f);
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
