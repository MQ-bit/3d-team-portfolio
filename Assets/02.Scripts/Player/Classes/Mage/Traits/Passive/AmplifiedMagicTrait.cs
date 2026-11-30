using System;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 조건 특성: 정해 둔 슬롯(마법 전부)의 적중마다 피해가 오른다. 둔화·범위·지속 시간은 그대로다.
/// 피해 증가는 추가 타격으로 준다 (스킬 코드를 고치지 않고 얹기 위해서다. 끓어오르는 증오·격발하는 투지와 같은 방식).
/// 위력이 오른 적중에는 작은 불티가 튄다.
/// 예) 메이지 패시브 추가 특성 "증폭된 마법" (좌클릭·우클릭·Q·E·R 피해 +10%, 가안).
/// </summary>
[CreateAssetMenu(menuName = "BoneBreaker/Trait Effects/Amplified Magic", fileName = "TraitFx_")]
public class AmplifiedMagicTrait : TraitBehaviour
{
    [Tooltip("이 슬롯의 적중에만 피해가 오른다")]
    [SerializeField] private SkillSlot[] _slots = Array.Empty<SkillSlot>();
    [Tooltip("피해 증가 비율 (0.1 = +10%). 가안")]
    [SerializeField, Min(0f)] private float _bonusRatio;

    /// <summary>피해 증가 비율. 확인 화면이 기댓값으로 읽는다.</summary>
    public float BonusRatio => _bonusRatio;

    public override IDisposable Bind(TraitHost host)
    {
        return host.Combat != null ? new Binding(this, host) : null;
    }

    private sealed class Binding : IDisposable
    {
        private readonly AmplifiedMagicTrait _trait;
        private readonly TraitHost _host;

        public Binding(AmplifiedMagicTrait trait, TraitHost host)
        {
            _trait = trait;
            _host = host;
            _host.Combat.HitLanded += OnHitLanded;
        }

        public void Dispose()
        {
            _host.Combat.HitLanded -= OnHitLanded;
        }

        private void OnHitLanded(HitReport report)
        {
            // 추가 타격이 다시 추가 타격을 부르지 않게 한다. 처치한 적에게는 얹을 피해가 없다
            if (SkillDamage.IsDealingBonus || report.Result.IsKilled || report.Result.FinalAmount <= 0f
                || Array.IndexOf(_trait._slots, report.Info.Slot) < 0)
            {
                return;
            }

            SkillDamage.DealBonus(_host.Combat, report, _trait._bonusRatio);
            TraitFeedback.Spark(_host, report);
        }
    }
}
