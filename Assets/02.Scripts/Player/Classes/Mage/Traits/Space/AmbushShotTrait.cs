using System;
using UnityEngine;

namespace BoneBreaker
{
    internal interface IAmbushShot
    {
        float ConsumeBonus();
    }

    public sealed class AmbushShotTrait : TraitBehaviour
    {
        // 강화 섬광을 띄우는 손앞 위치 (발밑 기준 높이·앞쪽 거리, m. 연출 파라미터)
        private const float AmbushFlashHeight = 1.1f;
        private const float AmbushFlashForward = 0.7f;

        [SerializeField, Min(0f)] private float _window;
        [SerializeField, Min(0f)] private float _bonusDamage;
        [Tooltip("강화가 준비된 동안 거는 버프 효과 (손에 마력 충전). 강화된 마력탄이 나가거나 시간이 지나면 풀린다. 비우면 표시하지 않는다")]
        [SerializeField] private StatusDef _status;

        public override IDisposable Bind(TraitHost host)
        {
            return host.Owner.TryGetComponent(out MageAttack attack) && host.Owner.TryGetComponent(out PlayerDodge dodge)
                ? new Binding(host, attack, dodge, this)
                : null;
        }

        private sealed class Binding : IDisposable, IAmbushShot
        {
            private readonly TraitHost _host;
            private readonly MageAttack _attack;
            private readonly PlayerDodge _dodge;
            private readonly AmbushShotTrait _trait;
            private float _expiresAt = float.NegativeInfinity;

            public Binding(TraitHost host, MageAttack attack, PlayerDodge dodge, AmbushShotTrait trait)
            {
                _host = host;
                _attack = attack;
                _dodge = dodge;
                _trait = trait;
                _attack.AmbushShot = this;
                _dodge.Teleported += OnTeleported;
            }

            private void OnTeleported(Vector3 from, Vector3 to)
            {
                _expiresAt = Time.time + _trait._window;
                // 순간이동 직후 강화가 준비됐다는 표시
                TraitFeedback.Pulse(_host);
                TraitFeedback.Buff(_host.Owner, _trait._status, _trait._window);
            }

            public float ConsumeBonus()
            {
                if (Time.time >= _expiresAt)
                    return 0f;

                _expiresAt = float.NegativeInfinity;
                TraitFeedback.Unbuff(_host.Owner, _trait._status);
                _host.Timers.TryProc(_host.Trait, 0f);
                // 강화된 마력탄이 나가는 순간: 손앞(총구 쪽)에 강화 섬광
                Transform owner = _host.Owner.transform;
                TraitFeedback.Proc(_host, owner.position + Vector3.up * AmbushFlashHeight + owner.forward * AmbushFlashForward);
                return _trait._bonusDamage;
            }

            public void Dispose()
            {
                if (_dodge != null)
                    _dodge.Teleported -= OnTeleported;
                TraitFeedback.Unbuff(_host.Owner, _trait._status);
                if (_attack != null && _attack.AmbushShot == this)
                    _attack.AmbushShot = null;
            }
        }
    }
}
