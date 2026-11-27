using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// Rogue 덮치기 (HJ15, 설계서 5-6): 조준(착지 지점이 대상 발밑을 따라감) → 고정(피할 수 있는 시간) → 포물선 도약 → 착지 판정.
    /// 착지 원(중심 = 고정한 대상 발밑, 반경 EnemyData.PounceCatchRadius) 안에 파티원이 있으면 붙잡힘(EnemyData.SpecialStatus)을 걸고
    /// 걸렸으면 GrabState, 아니면 빗나감(RogueRecoverState 비틀거림)으로 간다. 덮치기 자체는 피해가 없다.
    /// 경직·넘어짐·밀림으로 끊기지 않는다(피해는 받음). 도약 중에는 NavMeshAgent를 끄고 위치를 직접 옮긴다.
    /// </summary>
    public sealed class PounceState : IEnemyState
    {
        // 조준 중 회전 속도(도/초). 기본 공격 예비 동작(AttackState)·돌진 조준과 같은 EnemyData 값
        private float AimTurnSpeed => _controller.Data.AimTurnSpeed;
        // 도약 최고 높이(m) = 수평 거리 × 비율, 최소·최대로 자른다. 멀리 뛸수록 높이 솟는다. 연출 값
        private const float PeakHeightPerMeter = 0.35f;
        private const float MinPeakHeight = 0.8f;
        private const float MaxPeakHeight = 2.2f;
        // 가까이 뛸 때 도약 시간이 이보다 짧아지지 않게 한다(초). 연출 값
        private const float MinLeapSeconds = 0.3f;
        // 대상 발밑에서 이만큼 앞에 내려선다. 붙잡기(GrabState.HoldDistance)와 같은 거리라 붙잡을 때 자리가 튀지 않는다
        private const float LandingStandoff = 1.6f;
        // 착지 지점 근처에서 걸을 수 있는 자리를 찾는 반경
        private const float NavMeshSampleRadius = 1f;

        private enum Phase { Aim, Locked, Leap }

        private readonly EnemyController _controller;
        private readonly RogueBehaviour _behaviour;
        private readonly TelegraphView _telegraph;     // 없으면 표시 없이 덮치기만 한다
        private readonly float _warning;
        private readonly float _aimLockAt;
        private readonly float _leapSeconds;
        private readonly float _catchRadius;
        private readonly StatusType _grabStatus;

        private Phase _phase;
        private float _elapsed;
        private float _leapElapsed;
        private bool _isAirborne;
        private Vector3 _center;
        private Vector3 _start;
        private Vector3 _landing;
        // 이번 도약의 시간·최고 높이. 거리에 따라 BeginLeap에서 정한다
        private float _leapDuration;
        private float _peakHeight;

        public PounceState(EnemyController controller, RogueBehaviour behaviour, TelegraphView telegraph)
        {
            _controller = controller;
            _behaviour = behaviour;
            _telegraph = telegraph;

            EnemyData data = controller.Data;
            _warning = Mathf.Max(0f, data.SpecialWarning);
            float aimLockAt = data.PounceAimLockSeconds;
            _aimLockAt = Mathf.Clamp(aimLockAt, 0f, _warning);
            if (aimLockAt > _warning)
                Debug.LogWarning($"[PounceState] {data.name}: 착지 고정 시점({aimLockAt})이 경고 시간({_warning})보다 길어 경고 끝에 고정합니다.", data);
            _leapSeconds = Mathf.Max(0f, data.PounceLeapSeconds);
            _catchRadius = Mathf.Max(0f, data.PounceCatchRadius);
            _grabStatus = data.SpecialStatus;
        }

        // 덮치기를 시작하면 경고(웅크림)부터 착지까지 경직·넘어짐·끌림·밀림으로 끊기지 않는다 (11/23 기획 변경, 원래는 경고 중에만 끊김).
        // 피해는 그대로 받고, 죽으면 끊긴다
        public bool CanStagger => false;
        public bool CanDisplace => false;

        /// <summary>착지 지점이 고정됐는지 (경고 표시 HJ16이 색을 바꾸는 시점).</summary>
        public bool IsLocked => _phase != Phase.Aim;
        /// <summary>착지 원의 중심 (대상 발밑). 고정 전에는 대상을 따라간다.</summary>
        public Vector3 Center => _center;
        public float CatchRadius => _catchRadius;
        /// <summary>경고 진행률 0~1 (조준 시작 → 도약 시작).</summary>
        public float WarningProgress => _phase == Phase.Leap || _warning <= 0f ? 1f : Mathf.Clamp01(_elapsed / _warning);

        public void Enter()
        {
            _phase = Phase.Aim;
            _elapsed = 0f;
            _leapElapsed = 0f;
            _isAirborne = false;
            _center = _controller.transform.position;
            _landing = _center;
            _controller.Motor.Stop();
            // 웅크리고 팔을 뒤로 당긴 자세로 경고 시간 동안 버틴다 (Enemy_Pounce_Windup). 없으면 돌진 웅크림으로 대신한다
            _controller.Anim.PlayPounceWindup(_warning);
            _lead.Reset();
            Aim(0f);

            if (_aimLockAt <= 0f)
                _phase = Phase.Locked;
            ShowTelegraph();
        }

        // 예측 조준 (11/26 송재현): 조준하는 동안 대상 속도를 재서 착지할 때 있을 자리에 원을 둔다
        private readonly TargetLead _lead = new TargetLead();

        public void Tick(float deltaTime)
        {
            _elapsed += deltaTime;
            if (_phase == Phase.Aim && _controller.HasTarget)
                _lead.Sample(_controller.Target.Object.transform.position, deltaTime);
            // 경고부터 착지까지 붙잡히는 원을 보여 준다 (HJ16). 고정 전에는 대상을 따라가고, 고정 뒤에는 그 자리에서 깜빡인다
            ShowTelegraph();

            switch (_phase)
            {
                case Phase.Aim:
                    if (_elapsed < _aimLockAt)
                    {
                        Aim(deltaTime);
                        return;
                    }

                    _phase = Phase.Locked;
                    goto case Phase.Locked;

                case Phase.Locked:
                    if (_elapsed < _warning)
                        return;

                    BeginLeap();
                    return;

                case Phase.Leap:
                    TickLeap(deltaTime);
                    return;
            }
        }

        public void Exit()
        {
            if (_telegraph != null)
                _telegraph.Hide();

            // 공중에서 끊겼으면(사망·풀 반환) 지나던 자리의 바닥에 내려 두고 에이전트를 다시 켠다
            if (_isAirborne)
            {
                _isAirborne = false;
                _controller.Motor.Warp(Vector3.Lerp(_start, _landing, LeapProgress()));
            }

            _controller.Motor.Stop();
            _controller.Anim.SetMoveSpeed(0f);
            // 어떻게 끝났든 이 시점부터 대기시간을 센다. 붙잡았으면 풀릴 때 GrabState가 다시 센다
            _behaviour.StartPounceCooldown();
        }

        // 착지 원을 대상 발밑에 맞추고 내려설 지점을 정한다. 대상이 없어졌으면 마지막 지점을 그대로 둔다
        private void Aim(float deltaTime)
        {
            if (!_controller.HasTarget)
                return;

            Vector3 self = _controller.transform.position;
            // 11/26: 남은 경고 시간 + 도약 시간 뒤 대상이 있을 자리 (움직이던 속도대로). 원이 그 자리를 따라가므로 보고 피할 수 있다
            // 예측이 바뀌어도 원이 순간이동하지 않게 조준점이 부드럽게 따라간다
            Vector3 center = _lead.Track(_lead.Predict(_controller.Target.Object.transform.position,
                                                       Mathf.Max(0f, _warning - _elapsed) + _leapSeconds, _controller.Data.AimLeadRatio),
                                         deltaTime);
            _controller.Motor.FaceTowards(center, AimTurnSpeed);

            Vector3 toCenter = center - self;
            toCenter.y = 0f;
            float distance = toCenter.magnitude;
            Vector3 direction = distance > 0.01f ? toCenter / distance : _controller.transform.forward;
            Vector3 landing = center - direction * Mathf.Min(LandingStandoff, distance);

            // 벽 너머로는 뛰지 않는다. 벽이 있으면 벽 앞에 내려선다
            if (EnemyMotor.RaycastWall(self, landing, NavMesh.AllAreas, out NavMeshHit wall))
                landing = wall.position;
            else if (NavMesh.SamplePosition(landing, out NavMeshHit ground, NavMeshSampleRadius, NavMesh.AllAreas))
                landing = ground.position;
            else
                landing = self;

            _center = center;
            _landing = landing;
        }

        private void BeginLeap()
        {
            _phase = Phase.Leap;
            _leapElapsed = 0f;
            _isAirborne = true;
            _start = _controller.transform.position;

            Vector3 direction = _landing - _start;
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.0001f)
                _controller.transform.rotation = Quaternion.LookRotation(direction);

            // 높이를 거리에 비례시키고 시간은 높이의 제곱근에 비례시켜(던진 물체처럼) 가까우면 낮고 짧게, 멀면 높고 길게 뛴다.
            // PounceLeapSeconds는 가장 멀리(SpecialRange에서 착지 여유만큼 뺀 거리) 뛸 때의 시간이다
            float travel = direction.magnitude;
            float maxTravel = Mathf.Max(0.01f, _controller.Data.SpecialRange - LandingStandoff);
            _peakHeight = Mathf.Clamp(travel * PeakHeightPerMeter, MinPeakHeight, MaxPeakHeight);
            float maxPeak = Mathf.Clamp(maxTravel * PeakHeightPerMeter, MinPeakHeight, MaxPeakHeight);
            _leapDuration = _leapSeconds > 0f
                ? Mathf.Max(Mathf.Min(MinLeapSeconds, _leapSeconds), _leapSeconds * Mathf.Sqrt(_peakHeight / maxPeak))
                : 0f;

            // 에이전트가 켜져 있으면 공중 위치를 NavMesh로 되돌린다. 착지 때 Warp로 다시 켠다
            _controller.Motor.Disable();
            _controller.Anim.PlayLeap();
        }

        private void TickLeap(float deltaTime)
        {
            _leapElapsed += deltaTime;
            float t = LeapProgress();
            if (t >= 1f)
            {
                Land();
                return;
            }

            // t = 0.5에서 최고 높이, 0과 1에서 바닥
            var flat = Vector3.Lerp(_start, _landing, t);
            _controller.transform.position = flat + Vector3.up * (4f * _peakHeight * t * (1f - t));
        }

        private float LeapProgress()
        {
            return _leapDuration > 0f ? Mathf.Clamp01(_leapElapsed / _leapDuration) : 1f;
        }

        private void ShowTelegraph()
        {
            if (_telegraph != null)
                _telegraph.ShowCircle(_center, _catchRadius, WarningProgress, IsLocked);
        }

        private void Land()
        {
            if (_telegraph != null)
                _telegraph.Hide();
            _isAirborne = false;
            _controller.Motor.Warp(_landing);

            if (TryFindVictim(out PartyMember victim) && TryGrab(victim))
            {
                // 동료가 잡혔으면 플레이어가 F(발차기)로 구출할 수 있게 지점을 띄운다 (플레이어는 연타로 빠져나온다)
                RescuePoint.Watch(victim, _behaviour.RescueKickClip, _behaviour.RescueKickImpact, _controller.Data, _behaviour.RescueDustVfx);
                _behaviour.GrabState.Prepare(victim);
                _controller.ChangeState(_behaviour.GrabState);
                return;
            }

            _behaviour.RecoverState.PrepareStumble();
            _controller.ChangeState(_behaviour.RecoverState);
        }

        // 착지 원 안에서 중심에 가장 가까운 파티원. 파티원은 목록이 있으니 물리 쿼리로 찾지 않는다
        private bool TryFindVictim(out PartyMember victim)
        {
            victim = default;
            float bestSqr = _catchRadius * _catchRadius;
            bool found = false;
            foreach (PartyMember member in Party.Members)
            {
                if (member.Object == null || member.Health == null || !member.Health.IsAlive)
                    continue;
                // 이미 넘어졌거나 다른 Rogue에게 붙잡힌 대상은 붙잡지 않는다
                if (TargetSelector.IsIncapacitated(member))
                    continue;

                Vector3 offset = member.Object.transform.position - _center;
                offset.y = 0f;
                float sqr = offset.sqrMagnitude;
                if (sqr > bestSqr)
                    continue;

                bestSqr = sqr;
                victim = member;
                found = true;
            }

            return found;
        }

        // 붙잡힘을 건다. 걸렸으면 true
        private bool TryGrab(PartyMember victim)
        {
            IStatusReceiver status = victim.Status;
            // TODO(JU12·MG): 플레이어·동료에 상태 수신기가 아직 없다. 수신기가 없으면 붙잡을 수 없어 빗나간 것으로 본다.
            // 수신기가 붙으면 아래 Apply → TryGet 확인 경로로 자동 전환된다
            if (status == null)
                return false;

            // 회피 무적 중에는 붙잡히지 않는다 (설계서 2-2 B). 덮치기는 피해가 없어 DamageResult로 가릴 수 없으므로 직접 본다
            if (victim.Health is Health health && health.IsInvulnerable)
                return false;

            GameObject self = _controller.gameObject;
            status.Apply(new StatusEffect(_grabStatus, 0f, 0f, self, null, DamageKind.Skill));
            // Apply가 void라 걸렸는지 직접 확인한다. 다른 Rogue의 붙잡기와 구분하려고 Source를 본다
            return status.TryGet(_grabStatus, out StatusEffect effect) && effect.Source == self;
        }
    }
}
