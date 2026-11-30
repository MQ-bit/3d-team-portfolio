using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// CompanionBrain의 몸(ICompanionMotor). Brain이 정한 이동과 공격을 Intent로 바꿔 AIControl에 넣는다.
    /// 몸은 PlayerMovement와 직업 공격 코드가 움직이므로 수치(속도·피해)는 직업 에셋을 따른다.
    /// 조종 모드가 AI일 때만 Brain을 켠다. 플레이어가 조종하는 동안 Brain은 꺼져 있다.
    /// 프리팹의 CompanionBrain은 _paintBody를 꺼 둔다 (자기 모델의 색과 이름을 Brain이 바꾸지 않게).
    /// </summary>
    [DefaultExecutionOrder(ControlOrder.CompanionBody)]
    [RequireComponent(typeof(CharacterControl), typeof(AIControl), typeof(NavSteering))]
    public class CompanionBody : MonoBehaviour, ICompanionMotor
    {
        // 목적지 근처에서 멈추는 거리(m). Brain의 에이전트 설정(stoppingDistance 0.3)과 비슷하다
        private const float ArriveDistance = 0.4f;

        // Brain이 TryBasic을 부르면 평타 입력을 이 시간(초) 동안 누른다. 공격 간격은 Brain이 정한다
        private const float AttackHoldSeconds = 0.25f;

        private CompanionBrain _brain;
        private CompanionProfile _profile;
        private CharacterControl _control;
        private AIControl _ai;
        private NavSteering _steering;
        private PlayerMovement _movement;

        private bool _hasGoal;
        private Vector3 _goal;
        private float _attackUntil;
        private float _aimUntil;
        private Vector3 _attackPoint;
        private bool _heavyRequested;   // 다음 Intent에 우클릭을 한 번 싣는다
        private bool _dodgeRequested;   // 다음 Intent에 Space를 한 번 싣는다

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

            if (Time.time < _aimUntil)
            {
                intent.HasAim = true;
                intent.AimPoint = _attackPoint;
            }

            intent.BasicHeld = Time.time < _attackUntil;

            // Pressed는 AIControl이 한 번 읽으면 지우므로, 여기서도 한 번만 싣는다
            intent.HeavyPressed = _heavyRequested;
            intent.DodgePressed = _dodgeRequested;
            _heavyRequested = false;
            _dodgeRequested = false;

            _ai.SetIntent(intent);
        }

        // Brain은 Party에 등록하지 않는다 (정식 흐름은 PartyFactory.Join). 그 흐름이 없는 테스트 씬(Test_Player)에서는 몸이 파티원으로 등록해
        // 적과 동료 UI가 이 캐릭터를 알게 한다. 플레이어 표시(isPlayer)는 PartyControl.SwitchTo가 옮기므로 조종 모드에 맞춰 처음 한 번만 등록한다.
        // shortcut: 정식 흐름에서 이 몸을 감옥 동료로 쓰면 구출 전에도 파티에 들어간다, 그 몸을 쓰게 될 때 이 등록을 흐름 쪽으로 옮긴다.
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

        public float AttackRange => _profile != null ? _profile.AttackRange : 0f;

        // 이동·공격 수치는 직업 에셋을 따르는 몸 쪽(PlayerMovement, 직업 공격)에 있으므로 거리만 가져간다
        public void Apply(CompanionProfile profile)
        {
            _profile = profile;
        }

        public void MoveTo(Vector3 destination, bool urgent)
        {
            _goal = destination;
            _hasGoal = true;
            // 급한 이동(회피 핑) 배율은 CompanionData에서 읽는다 (CompanionProfile로 받음)
            _movement.SetSpeedScale(this, urgent && _profile != null ? _profile.UrgentSpeedMultiplier : 1f);
        }

        public void Stop()
        {
            _hasGoal = false;
            _steering.Stop();
        }

        public bool TryBasic(ICompanionThreat target)
        {
            _attackUntil = Time.time + AttackHoldSeconds;
            _aimUntil = _attackUntil;
            _attackPoint = target.PingTransform.position;
            return true;
        }

        // 우클릭 한 번. 직업 공격 코드가 조준점 쪽으로 돌고 나서 시작하므로 조준은 평타와 같은 시간 동안 유지한다
        public bool TryHeavy(ICompanionThreat target)
        {
            _attackUntil = 0f;
            _aimUntil = Time.time + AttackHoldSeconds;
            _attackPoint = target.PingTransform.position;
            _heavyRequested = true;
            return true;
        }

        // Space 한 번. 회피 방향은 이번 Intent의 이동 방향(뇌가 고른 경고 밖 지점 쪽)이다
        public bool TryDodge()
        {
            _dodgeRequested = true;
            return true;
        }

        // 조종을 플레이어에게 넘기거나 꺼질 때: 목표·공격·속도 배율을 지운다
        private void Release()
        {
            _hasGoal = false;
            _attackUntil = 0f;
            _aimUntil = 0f;
            _heavyRequested = false;
            _dodgeRequested = false;
            if (_steering != null)
                _steering.Stop();
            if (_movement != null)
                _movement.ClearSpeedScale(this);
            if (_ai != null)
                _ai.SetIntent(default);
        }
    }
}
