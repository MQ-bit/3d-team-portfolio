using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 기본 공격 한 번: 예비 동작(대상 쪽으로 회전) → 판정 정확히 한 번 → 판정 유지 → 복귀 → Chase.
    /// 타이밍은 타이머가 정하고 애니메이션은 총 시간에 맞춰 속도만 바꾼다 (애니메이션 이벤트 안 씀).
    /// 경직은 예비 동작 중에만 끊긴다. 판정이 나간 뒤에는 끝까지 간다.
    /// 가속 버프(마법사)를 받으면 판정 뒤·회복 시간만 줄어든다 (예비 동작은 그대로라 피할 시간은 같다).
    /// 달려들기 (11/26, EnemyData.AttackWindupChaseSpeed·AttackLungeDistance, 0이면 예전대로 제자리):
    /// 예비 동작 중에도 대상 쪽으로 따라붙고, 판정 순간 바라보는 방향으로 짧게 달려들어 그 자리에서 판정한다.
    /// 걷기만 해서 범위 밖으로 빠지던 플레이어를 놓치지 않게 한 것이다. 예비 동작 시간은 그대로라 옆으로 피하거나 회피하면 피할 수 있다.
    /// 대상에게 이미 붙어 있으면(공격 거리의 LungeStopRatio 안) 더 다가가지 않는다 (밀어붙이지 않게).
    /// 미니언은 거리에 따라 두 가지로 친다 (11/26 송재현):
    /// ① 가까우면(대상이 공격 거리 안) 짧은 공격: 예비 동작 AttackWindup, 대상을 따라 돌고 붙어서 친다. 걸어서는 못 피하고 회피해야 한다.
    /// ② 멀면(공격 거리 밖 ~ + 달려드는 거리) 돌진 공격: 예비 동작 DashWindup(더 김). 달려오는 동안 DashTurnSpeed로 플레이어 쪽으로 몸을 틀며
    ///    바라보는 쪽으로 돌진하고, 휘두르기 시작(마지막 AttackWindup초)부터 방향을 고정해 달려든다.
    ///    도는 속도에 한계가 있고 마지막에 고정되므로 둘레를 돌거나 휘두르는 순간 옆으로 빠지면 피한다.
    ///    모션: 공격 모션을 길게 늘이면 느리고 어색해서, 예비 동작 앞부분은 달려오는 모션으로 뛰어오고
    ///    마지막 AttackWindup초(짧은 공격과 같은 빠르기)에 휘두르기 시작한다.
    /// 다른 적(브루트·로그 등)의 기본 공격은 예전처럼 ①처럼 대상을 따라 돈다 (달려들기는 있음).
    /// 판정은 달려들기가 끝난 자리에서 (11/26 송재현): 예비 동작이 끝나면 달려들기를 시작하고, 몸이 실제로 도착한 순간 판정한다.
    /// 예전에는 달려들기 시작과 동시에 도착할 자리에서 판정해서, 창병처럼 길게 달려드는 적에게 닿기도 전에 맞았다.
    /// 모션의 타격 지점도 이 순간(예비 동작 + 달려들기)에 맞춘다.
    /// 회피하면 놓친다 (11/26 송재현): 예비 동작 중 대상이 회피(무적)를 쓰면 그 순간 방향을 고정하고 더 돌거나 따라붙지 않는다.
    /// 달려들기도 회피를 시작한 자리 기준이라, 적은 허공에 공격을 마저 한다.
    /// </summary>
    public sealed class AttackState : IEnemyState
    {
        // 예비 동작 중 대상 쪽으로 도는 속도(도/초). 값은 EnemyData
        private float TurnSpeed => _controller.Data.AimTurnSpeed;

        private enum Phase { Windup, Active, Recovery }

        // 대상에게 공격 거리의 이 비율까지만 다가간다 (판정 여유값. 몸을 밀어붙이지 않게)
        private const float LungeStopRatio = 0.85f;

        private readonly EnemyController _controller;
        private readonly float _windup;
        private readonly float _active;
        private readonly float _recovery;
        private readonly float _angle;
        private readonly LayerMask _targetMask;

        private Phase _phase;
        private float _elapsed;
        // 이번 공격의 판정 뒤·회복 시간 (가속 버프면 줄어든다. 예비 동작은 그대로 → 피할 시간은 같다)
        private float _activeNow;
        private float _recoveryNow;
        // 대상이 회피해서 놓쳤는지, 놓친 순간 대상이 있던 자리 (달려들기 기준)
        private bool _evaded;

        /// <summary>근접 공격 예비 동작 중 대상이 회피(무적)한 것을 봤을 때 (공격한 적, 회피한 대상). 이 공격은 허공에 끝난다.</summary>
        public static event System.Action<GameObject, GameObject> Evaded;
        private Vector3 _evadedPoint;
        // 이번 공격이 돌진 공격(멀리서, 방향 고정)인지와 이번 예비 동작 시간
        private bool _dash;
        private float _windupNow;
        // 돌진 공격에서 휘두르는 모션을 시작했는지 (그 전까지는 달려오는 모션)
        private bool _swingStarted;
        // 이번 공격의 달려들기 시간 = 판정까지 남은 시간 (Active 단계 길이)
        private float _lungeNow;
        private bool _struck;
        // 예비 동작 동안 대상 이동 속도를 잰다. 달려드는 동안 대상이 더 가는 만큼 더 달려든다 (11/26)
        private readonly TargetLead _lead = new TargetLead();

        public AttackState(EnemyController controller, float angle, LayerMask targetMask)
        {
            _controller = controller;
            _angle = angle;
            _targetMask = targetMask;

            EnemyData data = controller.Data;
            _windup = Mathf.Max(0f, data.AttackWindup);
            _recovery = Mathf.Max(0f, data.AttackRecovery);
            // EnemyData에 판정 시간이 없어 간격에서 계산한다 (Minion 1.0 − 0.4 − 0.5 = 0.1)
            _active = data.AttackInterval - _windup - _recovery;
            if (_active < 0f)
            {
                Debug.LogWarning($"[AttackState] {data.name}: AttackInterval({data.AttackInterval})이 Windup({_windup}) + Recovery({_recovery})보다 짧아 판정 시간을 0으로 둡니다.", data);
                _active = 0f;
            }
        }

        public bool CanStagger => _phase == Phase.Windup;
        public bool CanDisplace => true;

        public void Enter()
        {
            _phase = Phase.Windup;
            _elapsed = 0f;
            _evaded = false;
            _lead.Reset();
            float attackSpeed = Mathf.Max(0.01f, _controller.Haste.AttackSpeedMultiplier * _controller.Behaviour.AttackSpeedMultiplier);
            _activeNow = _active / attackSpeed;
            _recoveryNow = _recovery / attackSpeed;
            _controller.Motor.Stop();
            EnemyData data = _controller.Data;
            // 미니언이 공격 거리 밖에서 시작하면 돌진 공격, 안이면 짧은 공격
            Vector3 toTarget = _controller.HasTarget ? _controller.Target.Object.transform.position - _controller.transform.position : Vector3.zero;
            toTarget.y = 0f;
            _dash = IsMinion && toTarget.magnitude > data.AttackRange;
            _windupNow = _dash && data.DashWindup > 0f ? data.DashWindup : _windup;
            // 판정은 예비 동작 뒤 달려들기가 끝나는 순간. 달려들기는 판정 시간(_activeNow) 동안, 최소 LungeMinSeconds.
            // 미니언의 짧은 공격은 이미 붙어 있으니 달려들지 않는다
            bool lunges = data.AttackLungeDistance > 0f && (_dash || !IsMinion);
            _lungeNow = lunges ? Mathf.Max(LungeMinSeconds, _activeNow) : 0f;
            // 클립의 타격 지점이 판정 순간(예비 동작 + 달려들기 끝)과 겹치도록 앞뒤를 따로 맞춘다.
            // 돌진 공격은 달려오다가 마지막 _windup초에 휘두른다 (TickSwing)
            _swingStarted = !_dash || _windupNow <= _windup;
            if (_swingStarted)
                PlaySwing(_windupNow);
            // 돌진 공격은 달려오는 동안 플레이어 쪽으로 튼다 (Tick). 휘두르기를 시작하면 고정
            _controller.Behaviour.OnAttackWindup();
        }

        public void Tick(float deltaTime)
        {
            _elapsed += deltaTime;

            switch (_phase)
            {
                case Phase.Windup:
                    // 예비 동작 동안만 대상을 따라 돈다. 판정 순간 방향이 고정돼 플레이어가 옆으로 피할 수 있다
                    if (_controller.HasTarget)
                        _lead.Sample(_controller.Target.Object.transform.position, deltaTime);

                    if (_controller.HasTarget && !_evaded && IsEvading(_controller.Target))
                    {
                        // 회피를 봤다: 여기서 방향을 고정하고 하던 공격을 허공에 마저 한다
                        _evaded = true;
                        _evadedPoint = _controller.Target.Object.transform.position;
                        // 허공에 휘둘러 피해 호출이 없으므로 저스트 회피(PerfectDodgeWatcher)는 이 알림으로 안다 (11/30)
                        Evaded?.Invoke(_controller.gameObject, _controller.Target.Object);
                    }

                    float moved = 0f;
                    if (_controller.HasTarget && !_evaded)
                    {
                        if (!_dash)
                            _controller.Motor.FaceTowards(_controller.Target.Object.transform.position, TurnSpeed);
                        else if (!_swingStarted)
                            _controller.Motor.FaceTowards(_controller.Target.Object.transform.position, _controller.Data.DashTurnSpeed);
                        moved = FollowDuringWindup(deltaTime);
                    }

                    TickSwing(deltaTime, moved);
                    // 휘두르기 시작 뒤에도 걸어 붙는 동안은 다리를 달리게 한다 (11/26, 미끄러져 보이지 않게)
                    if (_swingStarted)
                        _controller.Anim.SetAttackMoving(deltaTime > 0f ? moved / deltaTime : 0f);

                    if (_elapsed < _windupNow)
                        return;

                    _elapsed -= _windupNow;
                    _phase = Phase.Active;
                    _struck = false;
                    _controller.Anim.SetAttackMoving(0f);
                    BeginLunge();
                    goto case Phase.Active;

                case Phase.Active:
                    // 달려들기가 끝나 몸이 도착한 순간 판정한다
                    if (!_struck && _elapsed >= _lungeNow)
                    {
                        _struck = true;
                        Strike();
                        // 판정이 일으킨 이벤트 연쇄(대상 사망 등)로 이 적이 반환·경직됐다면 더 진행하지 않는다
                        if (_controller.CurrentState != this)
                            return;
                    }

                    float activeEnd = Mathf.Max(_activeNow, _lungeNow);
                    if (_elapsed < activeEnd)
                        return;

                    _elapsed -= activeEnd;
                    _phase = Phase.Recovery;
                    goto case Phase.Recovery;

                case Phase.Recovery:
                    if (_elapsed < _recoveryNow)
                        return;

                    _controller.ChangeState(_controller.ChaseState);
                    return;
            }
        }

        public void Exit()
        {
            // 끝나든 경직·넘어짐·사망·반환으로 끊기든 여기서 공격 토큰을 돌려준다 (11/25)
            _controller.ReturnAttackToken();
        }

        private void Strike()
        {
            // 판정이 대상을 죽이는 등 연쇄가 일어나기 전에 남은 모션 속도부터 바꾼다
            _controller.Anim.PlayAttackFollowThrough();

            Transform self = _controller.transform;
            EnemyData data = _controller.Data;
            // 달려들기는 이미 끝났다: 지금 서 있는 자리에서 판정한다
            // 노린 대상에게만 붙는 배율: Rogue 등 뒤(AttackDamageMultiplier)와 넘어지거나 붙잡힌 대상(11/26 송재현, 로그·브루트와 잡몹 연계).
            // 부채꼴 안의 다른 파티원(구출하러 온 플레이어 등)은 기본 피해만 받는다 (11/27)
            float bonus = Mathf.Max(0f, _controller.Behaviour.AttackDamageMultiplier);
            GameObject bonusTarget = null;
            if (_controller.HasTarget)
            {
                bonusTarget = _controller.Target.Object;
                if (TargetSelector.IsIncapacitated(_controller.Target))
                    bonus *= Mathf.Max(0f, data.IncapacitatedDamageMultiplier);
            }

            Vector3 origin = self.position;
            int hitCount = EnemyHitbox.HitCone(_controller.gameObject, origin, self.forward, data.AttackRange, _angle,
                                               data.AttackDamage, DamageKind.Basic, _targetMask, bonusTarget, bonus);
            _controller.Behaviour.OnAttackStruck(hitCount);
        }

        // 예비 동작 중 대상 쪽으로 걸어 붙는다 (경로 없이 곧장, 벽·NavMesh 끝에서 멈춤)
        // 돌진 공격: 휘두르기 전까지는 움직인 만큼 달리는 모션, 남은 예비 동작이 _windup이 되면 휘두르기 시작
        private void TickSwing(float deltaTime, float moved)
        {
            if (_swingStarted)
                return;

            float remaining = _windupNow - _elapsed;
            if (remaining <= _windup)
            {
                _swingStarted = true;
                PlaySwing(Mathf.Max(0f, remaining));
                return;
            }

            _controller.Anim.SetMoveSpeed(deltaTime > 0f ? moved / deltaTime : 0f);
        }

        // 휘두르기 모션: 타격 지점이 판정 순간(남은 예비 동작 + 달려들기 끝)에 오게
        private void PlaySwing(float windupLeft)
        {
            _controller.Anim.PlayAttack(windupLeft + _lungeNow, Mathf.Max(0f, _activeNow - _lungeNow) + _recoveryNow);
        }

        // 움직인 거리를 돌려준다 (돌진 공격의 달리는 모션 속도)
        private float FollowDuringWindup(float deltaTime)
        {
            EnemyData data = _controller.Data;
            if (data.AttackWindupChaseSpeed <= 0f || _controller.Motor.IsDisplaced)
                return 0f;

            Vector3 toTarget = _controller.Target.Object.transform.position - _controller.transform.position;
            toTarget.y = 0f;
            // 돌진 공격은 바라보는 쪽으로만 돌진한다 (대상이 옆으로 빠지면 앞으로 지나간다)
            Vector3 direction = toTarget;
            float ahead = toTarget.magnitude;
            if (_dash)
            {
                direction = _controller.transform.forward;
                direction.y = 0f;
                ahead = Vector3.Dot(toTarget, direction.normalized);
            }

            float room = ahead - data.AttackRange * LungeStopRatio;
            if (room <= 0f)
                return 0f;

            float step = Mathf.Min(room, _controller.Motor.MaxSpeedNow * data.AttackWindupChaseSpeed * deltaTime);
            _controller.Motor.DashStep(direction, step, out float moved);
            return moved;
        }

        // 예비 동작이 끝나면 바라보는 쪽으로 달려든다. 몸은 _lungeNow 동안 미끄러지고, 끝나는 순간 판정한다
        private void BeginLunge()
        {
            EnemyData data = _controller.Data;
            Vector3 forward = _controller.transform.forward;
            forward.y = 0f;
            if (_lungeNow <= 0f || !_controller.HasTarget || forward.sqrMagnitude < 0.0001f)
                return;

            forward.Normalize();
            // 회피로 놓쳤으면 회피를 시작한 자리까지만 달려든다
            Vector3 aim = _evaded ? _evadedPoint : _controller.Target.Object.transform.position;
            Vector3 toTarget = aim - _controller.transform.position;
            toTarget.y = 0f;
            // 바라보는 방향으로 잰 대상까지 거리에서 붙을 거리만큼 뺀 만큼만 (뒤나 옆에 있으면 달려들지 않는다)
            float ahead = Vector3.Dot(toTarget, forward) - data.AttackRange * LungeStopRatio;
            // 앞으로 달아나는 대상은 달려드는 동안 더 가는 만큼 더 달려든다 (회피로 놓쳤으면 따라가지 않는다)
            if (!_evaded)
                ahead += Mathf.Max(0f, Vector3.Dot(_lead.Velocity, forward)) * _lungeNow;
            float distance = Mathf.Clamp(ahead, 0f, data.AttackLungeDistance);
            if (distance <= 0f)
                return;

            Vector3 from = _controller.transform.position;
            Vector3 to = from + forward * distance;
            if (EnemyMotor.RaycastWall(from, to, UnityEngine.AI.NavMesh.AllAreas, out UnityEngine.AI.NavMeshHit hit))
                to = hit.position;

            Vector3 offset = to - from;
            offset.y = 0f;
            _controller.Motor.Displace(forward, offset.magnitude, _lungeNow);
        }

        // 거리에 따라 짧은 공격·돌진 공격으로 나뉘는 적 (미니언 칼·창)
        private bool IsMinion => _controller.Type == EnemyType.Minion;

        // 회피 중(무적)인지. 플레이어 구르기·동료 회피 모두 Health 무적으로 나타난다
        private static bool IsEvading(PartyMember target)
        {
            return target.Health is Health health && health.IsInvulnerable;
        }

        // 달려드는 동작이 너무 순간이동처럼 보이지 않게 하는 최소 시간 (연출 값)
        private const float LungeMinSeconds = 0.12f;
    }
}