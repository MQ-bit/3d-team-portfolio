using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// Rogue 붙잡기 (HJ15, 설계서 5-6). PounceState가 붙잡힘을 건 뒤 Prepare로 대상을 넘기고 들어온다.
    /// 대상 곁에 붙어 1초마다 피해(EnemyData.SpecialDamagePerSecond, SkillTick)를 준다. 경직·밀림으로 풀리지 않는다.
    /// 풀리는 길은 전부 Release 하나로 모인다:
    /// 대상의 붙잡힘 해제(연타), 플레이어가 나를 때림(구출), 대상 사망, 플레이어 부활, 내 사망·풀 반환(Exit).
    /// 내가 건 붙잡힘만 지운다 (Remove는 그 종류 전체를 지우므로 Source를 먼저 확인한다).
    /// </summary>
    public sealed class GrabState : IEnemyState
    {
        // 초당 피해를 이 간격으로 한 번씩 준다
        private const float TickSeconds = 1f;
        // 대상과 두는 거리(연출 값). 0.9·1.3m에서는 찌를 때 숙이면서 두 모델의 머리가 겹쳐 보였다 (11/16 스크린샷 확인)
        private const float HoldDistance = 1.6f;
        // 풀린 자리 근처에서 걸을 수 있는 곳을 찾는 반경
        private const float NavMeshSampleRadius = 2f;

        private enum ReleaseReason
        {
            MashedFree,     // 대상이 스스로 풀려남 (플레이어 연타)
            Rescued,        // 플레이어가 나를 때려 풀어 줌
            TargetDied,
            TargetLost,     // 대상이 사라졌거나 내 붙잡힘이 아니게 됨
            Reset,          // 플레이어 부활
            Interrupted     // 상태가 바뀜 (내 사망·풀 반환)
        }

        private readonly EnemyController _controller;
        private readonly RogueBehaviour _behaviour;
        private readonly float _damagePerSecond;
        private readonly StatusType _grabStatus;

        private PartyMember _victim;
        private bool _isGrabbing;
        private int _castId;
        private float _tickElapsed;
        // 이번 피해 간격의 찌르기 모션을 이미 시작했는지
        private bool _stabStarted;
        private Vector3 _holdDirection;

        public GrabState(EnemyController controller, RogueBehaviour behaviour)
        {
            _controller = controller;
            _behaviour = behaviour;
            _damagePerSecond = Mathf.Max(0f, controller.Data.SpecialDamagePerSecond);
            _grabStatus = controller.Data.SpecialStatus;
        }

        // 경직은 붙잡기를 풀지 않는다 (설계서 4장)
        public bool CanStagger => false;
        public bool CanDisplace => false;

        /// <summary>붙잡고 있는 대상. 없으면 null.</summary>
        public GameObject Victim => _isGrabbing ? _victim.Object : null;

        /// <summary>들어오기 전에 붙잡은 대상을 넣는다. 붙잡힘은 PounceState가 이미 걸었다.</summary>
        public void Prepare(PartyMember victim)
        {
            _victim = victim;
        }

        public void Enter()
        {
            _isGrabbing = true;
            // 붙잡기 한 번 = 시전 하나. 틱마다 AttackId만 새로 받는다
            _castId = AttackIds.Next();
            _tickElapsed = 0f;
            _stabStarted = false;

            _holdDirection = _controller.transform.position - _victim.Object.transform.position;
            _holdDirection.y = 0f;
            _holdDirection = _holdDirection.sqrMagnitude > 0.0001f
                ? _holdDirection.normalized
                : -_victim.Object.transform.forward;

            // 대상에 붙어 다니므로 에이전트를 끈다 (켜 두면 다른 적이 빈자리를 피해 다닌다). Exit에서 다시 켠다
            _controller.Motor.Disable();
            _controller.Anim.SetMoveSpeed(0f);

            _victim.Status.StatusChanged += OnVictimStatusChanged;
            _victim.Health.Died += OnVictimDied;
            _controller.Health.Damaged += OnDamaged;
            GameEvents.PlayerRespawned += OnPlayerRespawned;
        }

        public void Tick(float deltaTime)
        {
            // 풀린 뒤에도 이 상태에 남아 있으면(상태 전환 없이 꺼졌다 켜짐) 추격으로 돌아간다
            if (!_isGrabbing)
            {
                _controller.ChangeState(_controller.ChaseState);
                return;
            }

            // 알림 없이 대상이 사라졌거나, 다른 쪽이 붙잡힘을 덮어썼으면 놓는다
            GameObject victimObject = _victim.Object;
            if (victimObject == null || !victimObject.activeInHierarchy || !IsHoldingVictim())
            {
                Release(ReleaseReason.TargetLost);
                return;
            }

            Vector3 victimPosition = victimObject.transform.position;
            _controller.transform.position = victimPosition + _holdDirection * HoldDistance;
            _controller.transform.rotation = Quaternion.LookRotation(-_holdDirection);

            _tickElapsed += deltaTime;
            // 무기가 닿는 순간이 피해와 겹치게, 닿기까지 걸리는 시간만큼 먼저 찌르기 모션을 시작한다
            if (!_stabStarted && _tickElapsed >= TickSeconds - _controller.Anim.GetGrabStabLead(TickSeconds))
            {
                _stabStarted = true;
                _controller.Anim.PlayGrabStab(TickSeconds);
            }

            if (_tickElapsed < TickSeconds)
                return;

            _tickElapsed -= TickSeconds;
            _stabStarted = false;
            var info = new DamageInfo(_damagePerSecond * TickSeconds, _controller.gameObject, Team.Enemy, victimPosition,
                                      DamageKind.SkillTick, SkillSlot.None, AttackIds.Next(), _castId);
            // 이 피해로 대상이 죽으면 Died가 바로 와서 Release까지 끝난다
            _victim.Health.TakeDamage(in info);
        }

        public void Exit()
        {
            Release(ReleaseReason.Interrupted);

            // 에이전트를 다시 켜고 가까운 NavMesh 위에 세운다
            Vector3 position = _controller.transform.position;
            if (NavMesh.SamplePosition(position, out NavMeshHit hit, NavMeshSampleRadius, NavMesh.AllAreas))
                position = hit.position;
            _controller.Motor.Warp(position);
        }

        /// <summary>상태 전환 없이 꺼질 때(씬 정리 등) RogueBehaviour가 부른다. 붙잡고 있으면 놓고 구독을 푼다.</summary>
        public void Abort()
        {
            Release(ReleaseReason.Interrupted);
        }

        private void Release(ReleaseReason reason)
        {
            // 두 경로가 같은 프레임에 와도 한 번만
            if (!_isGrabbing)
                return;
            _isGrabbing = false;

            // 구독 해제를 가장 먼저 한다. 아래 Remove가 StatusChanged를 올려도 다시 들어오지 않는다
            _victim.Status.StatusChanged -= OnVictimStatusChanged;
            _victim.Health.Died -= OnVictimDied;
            _controller.Health.Damaged -= OnDamaged;
            GameEvents.PlayerRespawned -= OnPlayerRespawned;

            bool needRemove = reason == ReleaseReason.Rescued || reason == ReleaseReason.Reset
                || reason == ReleaseReason.Interrupted;
            if (needRemove && IsHoldingVictim())
                _victim.Status.Remove(_grabStatus);

            Vector3 victimPosition = _victim.Object != null
                ? _victim.Object.transform.position
                : _controller.transform.position - _holdDirection * HoldDistance;
            _victim = default;

            // 덮치기 대기시간은 풀린 시점부터 센다
            _behaviour.StartPounceCooldown();

            // Exit에서 불렸으면 다음 상태가 이미 정해져 있다
            if (reason == ReleaseReason.Interrupted)
                return;

            if (reason == ReleaseReason.MashedFree || reason == ReleaseReason.Rescued)
            {
                _behaviour.RecoverState.PrepareReleased(victimPosition);
                _controller.ChangeState(_behaviour.RecoverState);
                return;
            }

            _controller.ChangeState(_controller.ChaseState);
        }

        // 대상에게 걸린 붙잡힘이 내가 건 것인지
        private bool IsHoldingVictim()
        {
            return _victim.Status != null
                && _victim.Status.TryGet(_grabStatus, out StatusEffect effect)
                && effect.Source == _controller.gameObject;
        }

        private void OnVictimStatusChanged(StatusType type, bool isApplied)
        {
            if (type == _grabStatus && !isApplied)
                Release(ReleaseReason.MashedFree);
        }

        private void OnVictimDied()
        {
            Release(ReleaseReason.TargetDied);
        }

        // 동료가 붙잡혔을 때 플레이어의 공격이 나에게 실제로 들어가면 동료가 풀린다 (구출).
        // 플레이어가 붙잡혔으면 공격으로는 풀리지 않는다. 플레이어는 연타(대상의 붙잡힘 해제)로만 빠져나온다.
        // 동료는 플레이어를 구출하지 않는다 (11/16 사용자 결정)
        private void OnDamaged(DamageInfo info, DamageResult result)
        {
            if (!result.Accepted || result.FinalAmount <= 0f || !Party.HasPlayer)
                return;

            GameObject player = Party.Player.Object;
            if (info.Attacker == player && _victim.Object != player)
                Release(ReleaseReason.Rescued);
        }

        private void OnPlayerRespawned()
        {
            Release(ReleaseReason.Reset);
        }
    }
}
