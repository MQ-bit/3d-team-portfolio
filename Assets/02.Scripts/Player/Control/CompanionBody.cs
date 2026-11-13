using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// CompanionBrain의 몸. Brain이 정한 이동과 공격을 Intent로 바꿔 AIControl에 넣는다.
    /// 몸은 PlayerMovement와 직업 공격 코드가 움직이므로 수치(속도·피해·간격)는 직업 에셋을 따른다.
    /// 조종 모드가 AI일 때만 Brain을 켠다. 플레이어가 조종하는 동안 Brain은 꺼져 있다.
    /// 프리팹의 CompanionBrain은 _ownsBody를 꺼 둔다 (체력·색·이름·파티 등록을 Brain이 건드리지 않게).
    /// </summary>
    [DefaultExecutionOrder(ControlOrder.CompanionBody)]
    [RequireComponent(typeof(CharacterControl), typeof(AIControl), typeof(NavSteering))]
    public class CompanionBody : MonoBehaviour, ICompanionBody
    {
        // Brain의 급한 이동(회피 핑)이 쓰던 배율과 같다
        private const float UrgentSpeedScale = 1.3f;

        // 목적지 근처에서 멈추는 거리(m). Brain의 에이전트 설정(stoppingDistance 0.3)과 비슷하다
        private const float ArriveDistance = 0.4f;

        // Brain이 공격을 멈추면 평타 입력도 이 시간(초) 뒤에 풀린다. Brain은 사거리 안에 있는 동안 매 프레임 Attack을 부른다
        private const float AttackHoldSeconds = 0.25f;

        private CompanionBrain _brain;
        private CharacterControl _control;
        private AIControl _ai;
        private NavSteering _steering;
        private PlayerMovement _movement;

        private bool _hasGoal;
        private Vector3 _goal;
        private float _attackUntil;
        private Vector3 _attackPoint;

        private void Awake()
        {
            _control = GetComponent<CharacterControl>();
            _ai = GetComponent<AIControl>();
            _steering = GetComponent<NavSteering>();
            _movement = GetComponent<PlayerMovement>();
            _brain = GetComponent<CompanionBrain>();
            if (_brain == null)
            {
                Debug.LogWarning($"[CompanionBody] {name}에 CompanionBrain이 없어 AI 판단 없이 서 있는다");
                return;
            }

            _brain.Body = this;
            _brain.Setup(_movement.ClassStats.ClassType);
            // 처음 조종 모드에 맞춘다 (조종 중인 캐릭터의 Brain이 한 프레임이라도 돌지 않게)
            _brain.enabled = _control.Mode == ControlMode.AI;
        }

        private void Update()
        {
            if (_brain == null)
                return;

            bool ai = _control.Mode == ControlMode.AI;
            if (_brain.enabled != ai)
            {
                _brain.enabled = ai;
                if (!ai)
                    Release();
            }

            if (!ai)
                return;

            var intent = new ControlIntent
            {
                Move = _hasGoal ? _steering.Steer(_goal, ArriveDistance) : Vector3.zero,
            };

            if (Time.time < _attackUntil)
            {
                intent.HasAim = true;
                intent.AimPoint = _attackPoint;
                intent.BasicHeld = true;
            }

            _ai.SetIntent(intent);
        }

        // Brain은 _ownsBody가 꺼지면 Party에 등록하지 않는다. 그래서 몸이 파티원으로 등록해 적과 동료 UI가 이 캐릭터를 알게 한다.
        // 플레이어 표시(isPlayer)는 PartyControl.SwitchTo가 옮기므로 여기서는 조종 모드에 맞춰 처음 한 번만 등록한다.
        private void OnEnable()
        {
            foreach (PartyMember member in Party.Members)
            {
                if (member.Object == gameObject)
                    return;
            }

            Party.Register(new PartyMember(gameObject, _movement.ClassStats.ClassType, _control.Mode == ControlMode.Player,
                GetComponent<IHealth>(), GetComponent<IStatusReceiver>()));
        }

        private void OnDisable()
        {
            Release();
            Party.Unregister(gameObject);
        }

        public void MoveTo(Vector3 destination, bool urgent)
        {
            _goal = destination;
            _hasGoal = true;
            _movement.SetSpeedScale(this, urgent ? UrgentSpeedScale : 1f);
        }

        public void StopMoving()
        {
            _hasGoal = false;
            _steering.Stop();
        }

        public void Attack(ICompanionThreat target, Vector3 targetPosition)
        {
            _attackUntil = Time.time + AttackHoldSeconds;
            _attackPoint = targetPosition;
        }

        // 조종을 플레이어에게 넘기거나 꺼질 때: 목표·공격·속도 배율을 지운다
        private void Release()
        {
            _hasGoal = false;
            _attackUntil = 0f;
            if (_steering != null)
                _steering.Stop();
            if (_movement != null)
                _movement.ClearSpeedScale(this);
            if (_ai != null)
                _ai.SetIntent(default);
        }
    }
}
