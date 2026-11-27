using System;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 조건 특성: 마법 구슬이 다시 생기는 시간을 줄인다 (MageOrbMana 회복 시간 배율). 구슬이 하나 차오를 때마다 그 표면에 빛이 비쳐 반들반들 빛난다.
/// 예) 메이지 패시브 기본 특성 "샘솟는 구슬" (구슬 하나 회복 5초 → 4초, 가안).
/// </summary>
[CreateAssetMenu(menuName = "BoneBreaker/Trait Effects/Orb Recharge", fileName = "TraitFx_")]
public class OrbRechargeTrait : TraitBehaviour
{
    [Tooltip("구슬 회복 시간에 곱하는 배율 (0.8 = 5초 → 4초). 가안")]
    [SerializeField, Range(0.1f, 1f)] private float _rechargeScale = 1f;

    /// <summary>구슬 회복 시간 배율. 확인 화면이 기댓값으로 읽는다.</summary>
    public float RechargeScale => _rechargeScale;

    public override IDisposable Bind(TraitHost host)
    {
        return host.Owner.TryGetComponent(out MageOrbMana mana) ? new Binding(this, host, mana) : null;
    }

    private sealed class Binding : IDisposable
    {
        private readonly TraitHost _host;
        private readonly MageOrbMana _mana;

        public Binding(OrbRechargeTrait trait, TraitHost host, MageOrbMana mana)
        {
            _host = host;
            _mana = mana;
            _mana.SetRechargeScale(this, trait._rechargeScale);
            _mana.OrbRecharged += OnOrbRecharged;
        }

        public void Dispose()
        {
            if (_mana != null)
            {
                _mana.OrbRecharged -= OnOrbRecharged;
                _mana.SetRechargeScale(this, 1f);
            }
        }

        private void OnOrbRecharged(Transform orb)
        {
            TraitFeedback.Sheen(_host, orb);
        }
    }
}
