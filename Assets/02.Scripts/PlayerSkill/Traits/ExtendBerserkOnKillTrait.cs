using System;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 조건 특성: 광폭화 중에 적을 처치할 때마다 광폭화 유지 시간이 늘어난다. 한 번의 광폭화에서 늘어나는 합에 상한이 있다.
/// 예) 광전사 R "피의 갈증".
/// </summary>
[CreateAssetMenu(menuName = "BoneBreaker/Trait Effects/Extend Berserk On Kill", fileName = "TraitFx_")]
public class ExtendBerserkOnKillTrait : TraitBehaviour
{
    [Tooltip("처치 한 번에 늘어나는 시간(초)")]
    [SerializeField, Min(0f)] private float _secondsPerKill;
    [Tooltip("한 번의 광폭화에서 늘어나는 최대 시간(초)")]
    [SerializeField, Min(0f)] private float _maxTotal;

    public override IDisposable Bind(TraitHost host)
    {
        return host.Combat != null && host.Owner.TryGetComponent(out BerserkSkill berserk) ? new Binding(this, host, berserk) : null;
    }

    private sealed class Binding : IDisposable
    {
        private readonly ExtendBerserkOnKillTrait _trait;
        private readonly TraitHost _host;
        private readonly BerserkSkill _berserk;

        public Binding(ExtendBerserkOnKillTrait trait, TraitHost host, BerserkSkill berserk)
        {
            _trait = trait;
            _host = host;
            _berserk = berserk;
            _host.Combat.HitLanded += OnHitLanded;
        }

        public void Dispose()
        {
            _host.Combat.HitLanded -= OnHitLanded;
        }

        private void OnHitLanded(HitReport report)
        {
            if (report.Result.IsKilled && _berserk.IsBerserk)
            {
                if (_berserk.Extend(_trait._secondsPerKill, _trait._maxTotal) > 0f)
                {
                    TraitFeedback.Pulse(_host);
                }
            }
        }
    }
}
