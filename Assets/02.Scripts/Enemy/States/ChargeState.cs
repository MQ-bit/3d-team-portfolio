using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// Brute 돌진 (설계서 5-5): 조준(대상 쪽으로 회전) → 방향 고정(피할 수 있는 시간) → 일직선 돌진 → 숨 고르기 → Chase.
    /// 돌진은 매 프레임 지나간 구간을 SphereCast로 훑는다 (14m/s라 프레임 사이를 건너뛸 수 있어서).
    /// 맞은 대상에게 피해(Skill)를 주고 넘어뜨림(EnemyData.SpecialStatus)이 걸리면 그 자리에서 멈춘다.
    /// 거부·무적(회피)이거나 넘어뜨림이 안 걸리면 빗나간 것으로 보고 계속 달린다.
    /// NavMesh 가장자리(벽)에 막히면 WallStunState로 간다. 숨 고르기 중에만 경직으로 끊긴다.
    /// 돌진부터 상태가 끝날 때까지 내 몸과 파티원 몸의 물리 충돌을 끈다. 돌진의 결과(적중·빗나감)는 판정만 정하고,
    /// 몸 콜라이더가 회피한 대상을 앞으로 밀어내지 않게 한다 (기획 7.3 ‘회피하면 빗나감으로 보고 계속 달린다’).
    /// 경고(조준·고정) 동안 바닥에 경로를 그린다 (HJ13 경고 표시, TelegraphView). 벽이 있으면 벽까지만 그린다.
    /// </summary>
    public sealed class ChargeState : IEnemyState
    {
        // 조준 중 회전 속도(도/초). 기본 공격 예비 동작(AttackState)과 같은 값
        private const float AimTurnSpeed = 540f;
        // SphereCast를 쏘는 높이 (발밑 기준). 반지름 0.7 구가 0.3~1.7m를 덮어 사람 크기 대상의 몸통에 걸린다
        private const float CastHeight = 1f;
        private const int MaxCastHits = 16;

        private enum Phase { Aim, Locked, Dash, Recover }

        // 모든 Brute가 공유한다 (메인 스레드에서만 부른다)
        private static readonly RaycastHit[] CastHits = new RaycastHit[MaxCastHits];
        private static bool _warnedBufferFull;

        private readonly EnemyController _controller;
        private readonly BruteBehaviour _behaviour;
        private readonly float _warning;
        private readonly float _aimLockAt;
        private readonly float _dashDistance;
        private readonly float _speed;
        private readonly float _radius;
        private readonly float _damage;
        private readonly float _recovery;
        // 돌진 속도 곡선 k (EnemyData.ChargeEaseOut): 거리 = D × (u + k·u·(1−u)), u = 경과 / (D ÷ ChargeSpeed).
        // 평균 속도·총 시간·거리는 그대로이고, 출발은 (1+k)배로 튀어 나가 끝은 (1−k)배로 미끄러지며 멈춘다. 0이면 등속
        private readonly float _easeOut;
        private readonly StatusType _hitStatus;
        private readonly LayerMask _targetMask;
        private readonly TelegraphView _telegraph;     // 없으면 표시 없이 돌진만 한다
        private readonly HashSet<IDamageable> _alreadyHit = new HashSet<IDamageable>();
        // 내 몸 콜라이더(트리거 제외)와, 돌진하는 동안 충돌을 끈 파티원 콜라이더
        private readonly List<Collider> _bodyColliders = new List<Collider>();
        private readonly List<Collider> _ignoredColliders = new List<Collider>();
        private readonly List<Collider> _colliderBuffer = new List<Collider>();

        private Phase _phase;
        private float _elapsed;
        private float _dashed;
        private float _dashTime;
        private int _attackId;
        private Vector3 _direction;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _warnedBufferFull = false;
        }

        public ChargeState(EnemyController controller, BruteBehaviour behaviour, LayerMask targetMask, TelegraphView telegraph)
        {
            _controller = controller;
            _behaviour = behaviour;
            _targetMask = targetMask;
            _telegraph = telegraph;

            EnemyData data = controller.Data;
            _warning = Mathf.Max(0f, data.SpecialWarning);
            float aimLockAt = data.ChargeAimLockSeconds;
            _aimLockAt = Mathf.Clamp(aimLockAt, 0f, _warning);
            if (aimLockAt > _warning)
                Debug.LogWarning($"[ChargeState] {data.name}: 방향 고정 시점({aimLockAt})이 경고 시간({_warning})보다 길어 경고 끝에 고정합니다.", data);
            _dashDistance = Mathf.Max(0f, data.SpecialRange);
            _speed = data.ChargeSpeed;
            if (_speed <= 0f)
            {
                Debug.LogWarning($"[ChargeState] {data.name}: ChargeSpeed가 0 이하라 돌진하지 않습니다.", data);
                _speed = 0f;
            }

            _radius = Mathf.Max(0.05f, data.ChargeWidth * 0.5f);
            _damage = data.SpecialDamage;
            _recovery = Mathf.Max(0f, data.ChargeRecoverySeconds);
            _easeOut = Mathf.Clamp01(data.ChargeEaseOut);
            _hitStatus = data.SpecialStatus;

            controller.GetComponentsInChildren(true, _colliderBuffer);
            foreach (Collider body in _colliderBuffer)
            {
                if (!body.isTrigger)
                    _bodyColliders.Add(body);
            }
            _colliderBuffer.Clear();
        }

        // 숨 고르기 중에만 끊긴다 (Brute 경직 내성: 기본 1 = 안 끊김, 스킬 0.5)
        public bool CanStagger => _phase == Phase.Recover;
        // Brute는 끌림·밀림 면역이지만 돌진 중 위치가 바뀌지 않게 상태로도 막는다
        public bool CanDisplace => false;

        /// <summary>방향이 고정됐는지 (경고 표시 HJ14가 색을 진하게 바꾸는 시점).</summary>
        public bool IsDirectionLocked => _phase != Phase.Aim;
        /// <summary>조준 중이면 지금 바라보는 방향, 고정 뒤에는 돌진 방향 (수평 단위 벡터).</summary>
        public Vector3 Direction => _phase == Phase.Aim ? Flatten(_controller.transform.forward) : _direction;
        /// <summary>앞으로 달릴 남은 거리. 돌진 전에는 전체 거리.</summary>
        public float RemainingDistance => _phase == Phase.Dash ? _dashDistance - _dashed : (_phase == Phase.Recover ? 0f : _dashDistance);
        /// <summary>경고 진행률 0~1 (조준 시작 → 돌진 시작).</summary>
        public float WarningProgress => _phase is Phase.Aim or Phase.Locked
            ? (_warning > 0f ? Mathf.Clamp01(_elapsed / _warning) : 1f)
            : 1f;

        public void Enter()
        {
            _phase = Phase.Aim;
            _elapsed = 0f;
            _dashed = 0f;
            _dashTime = 0f;
            _direction = Flatten(_controller.transform.forward);
            // 돌진 한 번 = 공격 하나. 같은 대상은 이 돌진에서 한 번만 맞는다
            _attackId = AttackIds.Next();
            _alreadyHit.Clear();
            _controller.Motor.Stop();
            // 경고 앞부분(조준)은 포효로 크게, 방향이 고정되면 웅크려 힘을 모은다 (기획 4.3·7.3)
            _controller.Anim.PlayChargeRoar(_aimLockAt);

            if (_aimLockAt <= 0f)
                LockDirection();
        }

        public void Tick(float deltaTime)
        {
            _elapsed += deltaTime;

            switch (_phase)
            {
                case Phase.Aim:
                    if (_controller.HasTarget)
                        _controller.Motor.FaceTowards(_controller.Target.Object.transform.position, AimTurnSpeed);
                    if (_elapsed < _aimLockAt)
                    {
                        ShowTelegraph();
                        return;
                    }

                    LockDirection();
                    goto case Phase.Locked;

                case Phase.Locked:
                    if (_elapsed < _warning)
                    {
                        ShowTelegraph();
                        return;
                    }

                    _phase = Phase.Dash;
                    HideTelegraph();
                    _controller.Anim.PlayCharge(_speed);
                    IgnorePartyCollisions();
                    goto case Phase.Dash;

                case Phase.Dash:
                    TickDash(deltaTime);
                    return;

                case Phase.Recover:
                    if (_elapsed < _recovery)
                        return;

                    _controller.ChangeState(_controller.ChaseState);
                    return;
            }
        }

        public void Exit()
        {
            // 경직·사망으로 경고 중에 끊겨도 표시가 남지 않게
            HideTelegraph();
            // 대상 참조를 붙잡아 두지 않는다
            _alreadyHit.Clear();
            // 숨 고르기·벽 기절까지 끈 채로 두다가 여기서 되돌린다. 돌진이 끝난 직후 되돌리면
            // 아직 겹쳐 있는 회피한 대상을 물리가 밀어내기 때문이다
            RestorePartyCollisions();
            _controller.Motor.Stop();
            _controller.Anim.SetMoveSpeed(0f);
            // 어떻게 끝났든(숨 고르기 끝·벽 충돌·경직·사망) 이 시점부터 대기시간을 센다
            _behaviour.StartChargeCooldown();
        }

        private void LockDirection()
        {
            // 고정 순간 대상 쪽을 정확히 본다 (회전 속도 때문에 덜 돌았어도 이 방향으로 달린다)
            if (_controller.HasTarget)
            {
                Vector3 toTarget = Flatten(_controller.Target.Object.transform.position - _controller.transform.position);
                if (toTarget.sqrMagnitude > 0.0001f)
                    _direction = toTarget;
            }

            _controller.transform.rotation = Quaternion.LookRotation(_direction);
            _phase = Phase.Locked;
            _controller.Anim.PlayChargeWindup(_warning - _aimLockAt);
        }

        private void TickDash(float deltaTime)
        {
            // 속도 곡선을 따라 이번 프레임까지 가 있어야 할 거리를 구한다 (위 _easeOut)
            _dashTime += deltaTime;
            float duration = _speed > 0f ? _dashDistance / _speed : 0f;
            float u = duration > 0f ? Mathf.Clamp01(_dashTime / duration) : 1f;
            float planned = _dashDistance * (u + _easeOut * u * (1f - u));
            float step = Mathf.Clamp(planned - _dashed, 0f, _dashDistance - _dashed);
            // 다리 속도도 지금 속도 배율에 맞춘다 (출발 빠르게 → 끝 느리게)
            _controller.Anim.SetChargePace(1f + _easeOut * (1f - 2f * u));
            Vector3 from = _controller.transform.position;
            bool clear = _controller.Motor.DashStep(_direction, step, out float moved);
            _dashed += moved;

            // 이번 프레임에 지나간 구간을 훑는다. 벽에 막혀 덜 갔으면 간 만큼만
            if (Sweep(from + Vector3.up * CastHeight, moved, out float hitDistance))
            {
                // 판정이 일으킨 연쇄(대상 사망 이벤트 등)로 이미 상태가 바뀌었으면 손대지 않는다
                if (_controller.CurrentState != this)
                    return;

                // 한 프레임 이동량만큼 대상 안으로 파고들었으면 닿은 자리까지 되돌린다 (맞은 자리에서 멈춤)
                float overshoot = moved - hitDistance;
                if (overshoot > 0f)
                    _controller.Motor.DashStep(-_direction, overshoot, out _);
                BeginRecover();
                return;
            }

            if (_controller.CurrentState != this)
                return;

            if (!clear)
            {
                _controller.ChangeState(_behaviour.WallStunState);
                return;
            }

            if (_dashed >= _dashDistance - 0.001f || (u >= 1f && step <= 0f))
                BeginRecover();
        }

        // 넘어뜨림이 걸린 대상이 있으면 true (돌진을 멈춘다). hitDistance = 그 대상에 닿은 이동 거리
        private bool Sweep(Vector3 origin, float distance, out float hitDistance)
        {
            hitDistance = 0f;
            GameObject self = _controller.gameObject;
            int count = Physics.SphereCastNonAlloc(origin, _radius, _direction, CastHits, distance, _targetMask,
                                                   QueryTriggerInteraction.Ignore);
            // shortcut: 버퍼 16칸 상한. 마스크가 Everything인 동안은 바닥·소품·다른 적(Minion 무리)도 걸려 넘칠 수 있다.
            // 재조회하지 않고 경고만 한다(대상 누락 가능). 레이어 배정 후 Player·Companion으로 좁히면 해결된다
            if (count >= CastHits.Length && !_warnedBufferFull)
            {
                _warnedBufferFull = true;
                Debug.LogWarning($"[ChargeState] 돌진 판정 버퍼({CastHits.Length}칸)가 가득 찼습니다. 대상이 누락될 수 있습니다. 레이어 마스크를 좁히세요.");
            }

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = CastHits[i];
                if (!EnemyHitbox.TryResolveTarget(self, hit.collider, out IDamageable target))
                    continue;

                // 시작 위치에서 이미 겹친 콜라이더는 distance 0, point (0,0,0)으로 나온다
                Vector3 hitPoint = hit.distance <= 0f && hit.point == Vector3.zero
                    ? hit.collider.ClosestPoint(origin)
                    : hit.point;

                EnemyHitbox.TryHitOnce(self, target, hitPoint, _damage, DamageKind.Skill, _attackId, _alreadyHit,
                                       out DamageResult result);
                // 거부·무적(회피 중)이면 빗나간 것. 이 돌진에서는 다시 검사하지 않고 계속 달린다
                if (!result.Accepted || result.FinalAmount <= 0f)
                    continue;

                if (TryApplyHitStatus(hit.collider))
                {
                    hitDistance = hit.distance;
                    return true;
                }
            }

            return false;
        }

        // 맞은 대상에게 넘어뜨림을 건다. 걸렸으면 true. (11/16 기획)
        // 플레이어: ChargeKnockdownPlayerSeconds 뒤 저절로 일어난다.
        // 동료: 플레이어가 F로 일으켜 줄 때까지(RescuePoint) 누워 있다. 건 쪽(Source)을 비워 두어 내가 죽어도 풀리지 않게 한다
        //       (StatusReceiver는 건 쪽이 사라지면 지속시간 0 효과를 푼다).
        private bool TryApplyHitStatus(Collider collider)
        {
            IStatusReceiver status = collider.GetComponentInParent<IStatusReceiver>();
            // TODO(MG): 플레이어 프리팹에 상태 수신기(StatusReceiver)가 아직 안 붙었다. 없으면 피해가 들어간 것만으로 맞은 것으로 보고 멈춘다.
            // 수신기가 붙으면 아래 Apply → 확인 경로로 자동 전환된다
            if (status == null)
                return true;

            GameObject self = _controller.gameObject;
            if (!TryFindMember(status, out PartyMember member) || member.IsPlayer)
            {
                float seconds = member.IsPlayer ? Mathf.Max(0f, _controller.Data.ChargeKnockdownPlayerSeconds) : 0f;
                status.Apply(new StatusEffect(_hitStatus, seconds, 0f, self, null, DamageKind.Skill));
                // Apply가 void라 걸렸는지 직접 확인한다. 다른 적이 건 같은 상태와 구분하려고 Source를 본다
                return status.TryGet(_hitStatus, out StatusEffect effect) && effect.Source == self;
            }

            // 동료: 건 쪽 없이 건다. 이미 넘어져 있던 동료에게는 돌진하지 않으므로(PickSpecialState) Has로 확인한다
            status.Apply(new StatusEffect(_hitStatus, 0f, 0f, null, null, DamageKind.Skill));
            if (!status.Has(_hitStatus))
                return false;

            RescuePoint.Watch(member);
            return true;
        }

        // 상태 수신기의 주인인 파티원을 찾는다 (파티원은 목록이 있으니 물리 쿼리로 찾지 않는다)
        private static bool TryFindMember(IStatusReceiver status, out PartyMember member)
        {
            foreach (PartyMember candidate in Party.Members)
            {
                if (candidate.Status == status)
                {
                    member = candidate;
                    return true;
                }
            }

            member = default;
            return false;
        }

        private void ShowTelegraph()
        {
            if (_telegraph == null)
                return;

            Vector3 origin = _controller.transform.position;
            Vector3 direction = Direction;
            // 실제로 달릴 수 있는 거리만큼만 그린다. 벽이 있으면 벽 기절 지점이 보인다
            float length = _dashDistance;
            if (EnemyMotor.RaycastWall(origin, origin + direction * _dashDistance, NavMesh.AllAreas, out NavMeshHit hit))
            {
                Vector3 toWall = hit.position - origin;
                toWall.y = 0f;
                length = toWall.magnitude;
            }

            _telegraph.ShowRect(origin, direction, _radius * 2f, length, WarningProgress, IsDirectionLocked);
        }

        private void HideTelegraph()
        {
            if (_telegraph != null)
                _telegraph.Hide();
        }

        private void IgnorePartyCollisions()
        {
            RestorePartyCollisions();
            // 파티원은 이미 목록이 있으니 물리 쿼리로 찾지 않는다. 돌진 중 새로 합류한 동료는 다음 돌진부터
            foreach (PartyMember member in Party.Members)
            {
                if (member.Object == null)
                    continue;

                member.Object.GetComponentsInChildren(_colliderBuffer);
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
            }
            _colliderBuffer.Clear();
        }

        private void RestorePartyCollisions()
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

        private void BeginRecover()
        {
            _phase = Phase.Recover;
            _elapsed = 0f;
            _controller.Motor.Stop();
            _controller.Anim.SetMoveSpeed(0f);
        }

        private static Vector3 Flatten(Vector3 vector)
        {
            vector.y = 0f;
            return vector.sqrMagnitude > 0.0001f ? vector.normalized : Vector3.forward;
        }
    }
}
