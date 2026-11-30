using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// Rogue 붙잡기 (HJ15, 설계서 5-6). PounceState가 붙잡힘을 건 뒤 Prepare로 대상을 넘기고 들어온다.
    /// 쓰러진 대상 위에 올라타(11/16, 재욱님 Enemy_Pounce_Pin. 클립이 없는 프리팹은 곁에 서서) 1초마다 피해(EnemyData.SpecialDamagePerSecond, SkillTick)를 준다. 경직·밀림으로 풀리지 않는다.
    /// 풀리는 길은 전부 Release 하나로 모인다:
    /// 대상의 붙잡힘 해제(플레이어는 연타, 동료는 플레이어의 F 구출 발차기 RescuePoint, 또는 나를 때려 떼어 냄), 대상 사망, 플레이어 부활, 내 사망·풀 반환(Exit).
    /// 붙잡은 동안 받은 피해가 최대 체력 × EnemyData.GrabBreakDamageRatio를 넘으면 대상의 붙잡힘을 지워 놓는다 (11/27, 원거리 직업도 멀리서 구출). 0이면 맞아도 놓지 않는다.
    /// 내가 건 붙잡힘만 지운다 (Remove는 그 종류 전체를 지우므로 Source를 먼저 확인한다).
    /// </summary>
    public sealed class GrabState : IEnemyState
    {
        // 초당 피해를 이 간격으로 한 번씩 준다. 값은 EnemyData
        private float TickSeconds => _controller.Data.GrabTickSeconds;
        // 올라탈 때 대상 발밑 기준 내 위치(뒤·위)와 옮겨 붙는 데 걸리는 시간. 연출 값.
        // 대상은 뒤로 쓰러지므로(Player_Knockdown_Fall) 몸통이 발밑 뒤쪽에 있다. 그 위에서 머리 쪽을 보고 앉는다 (11/16 사진으로 맞춤)
        // shortcut: 광전사 누운 자세에 맞춘 값이다. 몸집이 많이 다른 파티원이 생기면 대상별 값을 받아야 한다
        private const float PinBack = 0.35f;
        private const float PinUp = 0.22f;
        private const float PinAttachSeconds = 0.3f;
        // 풀릴 때 대상 발밑에서 머리 쪽으로 이만큼 떨어진 자리에 내려선다. 몸이 겹친 채 충돌을 되살리면 대상이 밀려나므로 두 몸 반지름 합보다 크게 둔다
        private const float PinReleaseBack = 1f;
        // 매달리지 못할 때(애니메이션 없음) 대상과 두는 거리(연출 값). 0.9·1.3m에서는 찌를 때 숙이면서 두 모델의 머리가 겹쳐 보였다 (11/16 스크린샷 확인)
        private const float HoldDistance = 1.6f;
        // 풀린 자리 근처에서 걸을 수 있는 곳을 찾는 반경
        private const float NavMeshSampleRadius = 2f;
        // 맞아서 떼어 낼 때 대상 발밑에 퍼지는 바람 크기 (연출 값)
        private const float BreakDustRadius = 1.5f;

        private enum ReleaseReason
        {
            MashedFree,     // 대상의 붙잡힘이 풀림 (플레이어 연타, 동료는 F 구출)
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
        // 붙잡은 뒤 받은 피해 합 (떼어 내기 판정)
        private float _damageTaken;
        // 이번 피해 간격의 찌르기 모션을 이미 시작했는지
        private bool _stabStarted;
        private Vector3 _holdDirection;
        // 올라타는 방식인지 (false면 곁에 서서 찌른다)
        private bool _isPinning;
        private float _attachElapsed;
        private Vector3 _attachFromPosition;
        private Quaternion _attachFromRotation;
        // 올라탄 동안 대상과 몸이 겹치므로 서로 밀어내지 않게 충돌을 끈 짝
        private readonly List<Collider> _bodyColliders = new List<Collider>();
        private readonly List<Collider> _ignoredColliders = new List<Collider>();
        private readonly List<Collider> _colliderBuffer = new List<Collider>();

        public GrabState(EnemyController controller, RogueBehaviour behaviour)
        {
            _controller = controller;
            _behaviour = behaviour;
            _damagePerSecond = Mathf.Max(0f, controller.Data.SpecialDamagePerSecond);
            _grabStatus = controller.Data.SpecialStatus;

            controller.GetComponentsInChildren(true, _colliderBuffer);
            foreach (Collider body in _colliderBuffer)
            {
                if (!body.isTrigger)
                    _bodyColliders.Add(body);
            }
            _colliderBuffer.Clear();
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
            _damageTaken = 0f;
            _stabStarted = false;

            _holdDirection = _controller.transform.position - _victim.Object.transform.position;
            _holdDirection.y = 0f;
            _holdDirection = _holdDirection.sqrMagnitude > 0.0001f
                ? _holdDirection.normalized
                : -_victim.Object.transform.forward;

            // 대상에 붙어 다니므로 에이전트를 끈다 (켜 두면 다른 적이 빈자리를 피해 다닌다). Exit에서 다시 켠다
            _controller.Motor.Disable();
            _controller.Anim.SetMoveSpeed(0f);

            _isPinning = _controller.Anim.PlayGrabPin();
            if (_isPinning)
            {
                _attachElapsed = 0f;
                _attachFromPosition = _controller.transform.position;
                _attachFromRotation = _controller.transform.rotation;
                IgnoreVictimCollisions();
            }

            _victim.Status.StatusChanged += OnVictimStatusChanged;
            _victim.Health.Died += OnVictimDied;
            GameEvents.PlayerRespawned += OnPlayerRespawned;
            _controller.Health.Damaged += OnSelfDamaged;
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
            if (_isPinning)
            {
                FollowOnTop(victimObject.transform, deltaTime);
            }
            else
            {
                _controller.transform.position = victimPosition + _holdDirection * HoldDistance;
                _controller.transform.rotation = Quaternion.LookRotation(-_holdDirection);
            }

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

        // 쓰러진 대상의 몸통 위에서 머리 쪽을 보고 앉는다. 대상이 돌면 따라 돈다. 처음 잠깐은 착지한 자리에서 몸 위로 옮겨 붙는다
        private void FollowOnTop(Transform victim, float deltaTime)
        {
            Vector3 forward = victim.forward;
            forward.y = 0f;
            forward = forward.sqrMagnitude > 0.0001f ? forward.normalized : -_holdDirection;

            Vector3 position = victim.position - forward * PinBack + Vector3.up * PinUp;
            var rotation = Quaternion.LookRotation(-forward);

            if (_attachElapsed < PinAttachSeconds)
            {
                _attachElapsed += deltaTime;
                float t = Mathf.SmoothStep(0f, 1f, _attachElapsed / PinAttachSeconds);
                position = Vector3.Lerp(_attachFromPosition, position, t);
                rotation = Quaternion.Slerp(_attachFromRotation, rotation, t);
            }

            _controller.transform.SetPositionAndRotation(position, rotation);
        }

        private void IgnoreVictimCollisions()
        {
            _victim.Object.GetComponentsInChildren(_colliderBuffer);
            foreach (Collider other in _colliderBuffer)
            {
                if (other.isTrigger || !other.enabled)
                    continue;

                foreach (Collider body in _bodyColliders)
                {
                    if (body.enabled && body.gameObject.activeInHierarchy)
                        Physics.IgnoreCollision(body, other, true);
                }
                _ignoredColliders.Add(other);
            }
            _colliderBuffer.Clear();
        }

        private void RestoreVictimCollisions()
        {
            foreach (Collider other in _ignoredColliders)
            {
                // 파괴됐거나 꺼진 콜라이더는 무시 설정이 이미 풀려 있다 (꺼진 콜라이더에 부르면 Unity가 에러를 낸다)
                if (other == null || !other.enabled || !other.gameObject.activeInHierarchy)
                    continue;

                foreach (Collider body in _bodyColliders)
                {
                    if (body != null && body.enabled && body.gameObject.activeInHierarchy)
                        Physics.IgnoreCollision(body, other, false);
                }
            }
            _ignoredColliders.Clear();
        }

        // 올라탄 자세를 풀고 대상 머리 쪽 바닥에 내려선다
        private void EndPin()
        {
            if (!_isPinning)
                return;
            _isPinning = false;

            _controller.Anim.StopGrabPin();

            Vector3 facing = _controller.transform.forward;
            facing.y = 0f;
            if (facing.sqrMagnitude > 0.0001f)
            {
                facing.Normalize();
                _controller.transform.rotation = Quaternion.LookRotation(facing);
                if (_victim.Object != null)
                {
                    // 대상 머리 쪽(내가 보던 쪽)으로 내려선다. 벽이 있으면 벽 앞까지만 (벽 속에 내려서면 Exit의 NavMesh 찾기가 벽 너머를 고를 수 있다)
                    Vector3 from = _victim.Object.transform.position;
                    Vector3 to = from + facing * PinReleaseBack;
                    if (EnemyMotor.RaycastWall(from, to, NavMesh.AllAreas, out NavMeshHit wall))
                        to = wall.position;
                    _controller.transform.position = to;
                }
            }

            RestoreVictimCollisions();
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
            GameEvents.PlayerRespawned -= OnPlayerRespawned;
            _controller.Health.Damaged -= OnSelfDamaged;
            EndPin();

            bool needRemove = reason == ReleaseReason.Reset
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

            if (reason == ReleaseReason.MashedFree)
            {
                SoundManager.Play(SoundId.Enemy_GrabRelease, _controller.transform.position);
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

        // 맞아서 떼어 내기: 대상의 붙잡힘(·덮치기 넘어짐)을 지우면 OnVictimStatusChanged → MashedFree로 F 구출과 같이 튕겨 나간다
        private void OnSelfDamaged(DamageInfo info, DamageResult result)
        {
            float ratio = _controller.Data.GrabBreakDamageRatio;
            if (!_isGrabbing || ratio <= 0f || !result.Accepted || result.IsKilled)
                return;

            _damageTaken += result.AppliedAmount;
            if (_damageTaken < _controller.Health.Max * ratio)
                return;

            // 떼어 낸 순간이 보이게 대상 발밑에 작은 바람을 일으키고 화면을 짧게 흔든다
            Vector3 victimPosition = _victim.Object.transform.position;
            RescuePoint.SpawnDust(_behaviour.RescueDustVfx, victimPosition, BreakDustRadius);
            CameraShake.Play(ShakeKind.RoguePounce, info.Attacker, victimPosition, Vector3.zero);

            IStatusReceiver status = _victim.Status;
            status.Remove(_grabStatus);
            status.Remove(StatusType.Knockdown);
        }

        private void OnVictimDied()
        {
            Release(ReleaseReason.TargetDied);
        }

        private void OnPlayerRespawned()
        {
            Release(ReleaseReason.Reset);
        }
    }
}
