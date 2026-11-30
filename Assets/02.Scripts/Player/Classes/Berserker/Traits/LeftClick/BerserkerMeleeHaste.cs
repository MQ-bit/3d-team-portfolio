using System;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 광전사 평타 추가 특성 "난전 가속": 3타가 명중하면 Q 쿨타임을 줄인다. 한 번 베는 동안 몇 명을 맞혀도 한 번만.
/// 수치는 에셋에서 읽는다. 마지막 처리 CastId는 캐릭터마다 따로 가져야 하므로 바인딩 객체가 들고 있다.
/// </summary>
[CreateAssetMenu(menuName = "BoneBreaker/Trait Behaviour/Berserker Melee Haste", fileName = "2_MeleeHaste_Beh")]
public class BerserkerMeleeHasteTrait : TraitBehaviour
{
    private const SkillSlot ReducedSlot = SkillSlot.Q;

    [Tooltip("쿨 감소가 일어나는 평타 타수 (1~3). 3이면 회전 베기.")]
    [SerializeField] private int _requiredSwingRank;
    [Tooltip("명중 한 타당 줄이는 Q 쿨타임(초).")]
    [SerializeField] private float _cooldownReduceSeconds;

    public override IDisposable Bind(TraitHost host)
    {
        if (host.Combat == null || host.Cooldowns == null)
        {
            Debug.LogWarning("BerserkerMeleeHasteTrait: 전투 이벤트 또는 쿨타임 컴포넌트가 없어 특성을 켜지 않는다.", host.Owner);
            return null;
        }

        // shortcut: DamageInfo에 콤보 번호가 없어 광전사 전용 BerserkerAttack.SwingRank를 읽는다(특성이 광전사에 묶인다). 공용 필드가 생기면 그걸로 바꾼다.
        BerserkerAttack attack = host.Owner != null ? host.Owner.GetComponent<BerserkerAttack>() : null;
        if (attack == null)
        {
            Debug.LogWarning("BerserkerMeleeHasteTrait: 소유자에게 BerserkerAttack이 없어 타수를 알 수 없다.", host.Owner);
            return null;
        }

        return new Binding(host, attack, _requiredSwingRank, _cooldownReduceSeconds);
    }

    private sealed class Binding : IDisposable
    {
        private readonly TraitHost _host;
        private readonly BerserkerAttack _attack;
        private readonly int _requiredSwingRank;
        private readonly float _reduceSeconds;
        private int _lastCastId = -1;

        public Binding(TraitHost host, BerserkerAttack attack, int requiredSwingRank, float reduceSeconds)
        {
            _host = host;
            _attack = attack;
            _requiredSwingRank = requiredSwingRank;
            _reduceSeconds = reduceSeconds;
            _host.Combat.HitLanded += OnHitLanded;
        }

        public void Dispose()
        {
            _host.Combat.HitLanded -= OnHitLanded;
        }

        private void OnHitLanded(HitReport report)
        {
            if (report.Info.Slot != SkillSlot.Basic || !report.Result.Accepted || report.Result.FinalAmount <= 0f)
            {
                return;
            }

            if (_host.Health != null && !_host.Health.IsAlive)
            {
                return;
            }

            // HitLanded는 베는 순간 안에서 올라오므로 이때의 SwingRank가 방금 맞힌 타수다
            if (_attack.SwingRank != _requiredSwingRank || report.Info.CastId == _lastCastId)
            {
                return;
            }

            _lastCastId = report.Info.CastId;
            if (_host.Cooldowns.Reduce(ReducedSlot, _reduceSeconds) > 0f)
            {
                TraitFeedback.Boost(_host, ReducedSlot);
            }
        }
    }
}
