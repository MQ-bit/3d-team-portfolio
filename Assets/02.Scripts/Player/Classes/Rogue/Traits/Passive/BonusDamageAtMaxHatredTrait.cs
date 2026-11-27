using System;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 조건 특성: 증오(RogueHatred)가 최대 중첩인 동안, 정해 둔 슬롯(Q·E·R)의 적중마다 피해가 오른다.
/// 피해 증가는 추가 타격으로 준다 (스킬 코드를 고치지 않고 얹기 위해서다. 광폭화·격발하는 투지와 같은 방식).
/// 예) 쌍석궁 패시브 추가 특성 "끓어오르는 증오" (최대 중첩 유지 중 기술 피해 +10%).
/// </summary>
[CreateAssetMenu(menuName = "BoneBreaker/Trait Effects/Bonus Damage At Max Hatred", fileName = "TraitFx_")]
public class BonusDamageAtMaxHatredTrait : TraitBehaviour
{
    [Tooltip("이 슬롯의 적중에만 피해가 오른다")]
    [SerializeField] private SkillSlot[] _slots = Array.Empty<SkillSlot>();
    [Tooltip("피해 증가 비율 (0.1 = +10%)")]
    [SerializeField, Min(0f)] private float _bonusRatio;
    [Tooltip("증오 최대 중첩인 동안 거는 버프 효과 (양손 석궁에 금빛 불꽃). 응징 사격과 같은 에셋을 쓴다. 비우면 표시하지 않는다")]
    [SerializeField] private StatusDef _status;

    /// <summary>피해 증가 비율. 확인 화면이 기댓값으로 읽는다.</summary>
    public float BonusRatio => _bonusRatio;

    public override IDisposable Bind(TraitHost host)
    {
        return host.Combat != null && host.Owner.TryGetComponent(out RogueHatred hatred) ? new Binding(this, host, hatred) : null;
    }

    private sealed class Binding : IDisposable
    {
        private readonly BonusDamageAtMaxHatredTrait _trait;
        private readonly TraitHost _host;
        private readonly RogueHatred _hatred;
        private bool _shown;

        public Binding(BonusDamageAtMaxHatredTrait trait, TraitHost host, RogueHatred hatred)
        {
            _trait = trait;
            _host = host;
            _hatred = hatred;
            _host.Combat.HitLanded += OnHitLanded;
            _hatred.StacksChanged += UpdateBuff;
            UpdateBuff();
        }

        public void Dispose()
        {
            _host.Combat.HitLanded -= OnHitLanded;
            if (_hatred != null)
            {
                _hatred.StacksChanged -= UpdateBuff;
            }

            if (_shown)
            {
                TraitFeedback.Unbuff(_host.Owner, _trait._status);
            }
        }

        // 증오 최대인 동안 버프 표시를 켠다 (피해 증가는 적중 때 따로 확인한다)
        private void UpdateBuff()
        {
            bool maxed = _hatred.IsMaxed;
            if (maxed == _shown)
            {
                return;
            }

            _shown = maxed;
            if (maxed)
            {
                TraitFeedback.Buff(_host.Owner, _trait._status, 0f);
            }
            else
            {
                TraitFeedback.Unbuff(_host.Owner, _trait._status);
            }
        }

        private void OnHitLanded(HitReport report)
        {
            // 추가 타격이 다시 추가 타격을 부르지 않게 한다. 처치한 적에게는 얹을 피해가 없다
            if (SkillDamage.IsDealingBonus || report.Result.IsKilled || !_hatred.IsMaxed || Array.IndexOf(_trait._slots, report.Info.Slot) < 0)
            {
                return;
            }

            SkillDamage.DealBonus(_host.Combat, report, _trait._bonusRatio);
            TraitFeedback.Proc(_host, report);
        }
    }
}
