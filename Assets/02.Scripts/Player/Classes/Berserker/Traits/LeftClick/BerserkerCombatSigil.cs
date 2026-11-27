using System;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 광전사 평타 기본 특성 전투 문양: 평타 실제 피해의 일정 비율을 회복한다. 한 번의 베기(CastId)당 최대 체력 비율까지만.
/// 수치는 이 에셋에서 읽는다.
/// </summary>
[CreateAssetMenu(menuName = "BoneBreaker/Trait Behaviour/Berserker Combat Sigil", fileName = "1_CombatSigil_Beh")]
public class BerserkerCombatSigilTrait : TraitBehaviour
{
    [Tooltip("평타 실제 피해(AppliedAmount) 중 회복하는 비율")]
    [SerializeField] private float _healRatio;
    [Tooltip("한 번의 베기에서 회복할 수 있는 합계의 상한 (최대 체력 대비 비율)")]
    [SerializeField] private float _maxHealPerSwingRatio;

    public override IDisposable Bind(TraitHost host)
    {
        if (host.Combat == null || host.Health == null)
        {
            Debug.LogWarning("BerserkerCombatSigilTrait: 전투 이벤트 또는 체력이 없어 전투 문양을 쓰지 않는다.", host.Owner);
            return null;
        }

        var binding = new Binding(host, _healRatio, _maxHealPerSwingRatio);
        host.Combat.HitLanded += binding.OnHitLanded;
        return binding;
    }

    // 베기별 회복 누적은 캐릭터마다 따로여야 하므로 에셋이 아니라 바인딩이 들고 있는다
    private sealed class Binding : IDisposable
    {
        private readonly TraitHost _host;
        private readonly ICombatEvents _combat;
        private readonly IHealth _health;
        private readonly float _healRatio;
        private readonly float _maxHealPerSwingRatio;

        private int _castId = -1;
        private float _castHealed;

        public Binding(TraitHost host, float healRatio, float maxHealPerSwingRatio)
        {
            _host = host;
            _combat = host.Combat;
            _health = host.Health;
            _healRatio = healRatio;
            _maxHealPerSwingRatio = maxHealPerSwingRatio;
        }

        public void Dispose()
        {
            _combat.HitLanded -= OnHitLanded;
        }

        public void OnHitLanded(HitReport report)
        {
            if (report.Info.Slot != SkillSlot.Basic || !report.Result.Accepted)
                return;

            if (report.Info.Amount <= 0f || report.Result.FinalAmount <= 0f || report.Result.AppliedAmount <= 0f)
                return;

            if (!_health.IsAlive)
                return;

            if (report.Info.CastId != _castId)
            {
                _castId = report.Info.CastId;
                _castHealed = 0f;
            }

            float heal = Mathf.Min(report.Result.AppliedAmount * _healRatio,
                                   _health.Max * _maxHealPerSwingRatio - _castHealed);
            if (heal <= 0f)
                return;

            // Heal은 실제 회복량을 돌려준다. 체력이 가득 차 있으면 0이라 상한을 쓰지 않는다
            float healed = _health.Heal(heal);
            _castHealed += healed;
            if (healed > 0f)
            {
                TraitFeedback.Heal(_host, report);
            }
        }
    }
}
