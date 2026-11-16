using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 테스트 씬 전용: 플레이어·동료에 붙여, 넘어짐·붙잡힘이 걸리면 넘어짐 클립(쓰러짐 → 누워 버둥 반복 → 일어남)을 틀어 본다.
    /// 플레이어 Animator 컨트롤러는 건드리지 않는다. 쓰러져 있는 동안만 PlayableGraph로 Animator 출력을 덮어쓰고,
    /// 일어나면 그래프를 지워 원래 컨트롤러로 돌아간다.
    /// 실제 연결은 플레이어 담당(MG)이 직업 Animator에 넣는다. 그 전까지 Rogue 올라타기·Brute 돌진 연출을 확인하는 용도다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DebugKnockdownPose : MonoBehaviour
    {
        // 쓰러짐 → 누움으로 넘어갈 때 섞는 시간(초). 연출 값
        private const float LieBlendSeconds = 0.1f;

        private enum Phase { Standing, Falling, Lying, GettingUp }

        [Tooltip("Player_Knockdown_Fall: 뒤로 쓰러져 눕는다")]
        [SerializeField] private AnimationClip _fallClip;
        [Tooltip("Player_Knockdown_Lie: 누운 채 버둥거린다 (반복)")]
        [SerializeField] private AnimationClip _lieClip;
        [Tooltip("Player_Knockdown_GetUp: 일어나 선 자세로 끝난다")]
        [SerializeField] private AnimationClip _getUpClip;
        [Tooltip("쓰러져 있는 동안 끌 컴포넌트 (발 IK 등 누운 자세를 비트는 것)")]
        [SerializeField] private Behaviour[] _disableWhileDown;

        private IStatusReceiver _status;
        private Animator _animator;
        private PlayableGraph _graph;
        private AnimationMixerPlayable _mixer;
        private AnimationClipPlayable _fall;
        private AnimationClipPlayable _lie;
        private AnimationClipPlayable _getUp;
        private Phase _phase;
        private float _elapsed;

        private void Awake()
        {
            _status = GetComponent<IStatusReceiver>();
            _animator = GetComponentInChildren<Animator>();
            if (_status == null || _animator == null || _fallClip == null || _lieClip == null || _getUpClip == null)
            {
                Debug.LogWarning($"[DebugKnockdownPose] {name}: 상태 수신기·Animator·클립 중 빠진 것이 있어 꺼집니다.", this);
                enabled = false;
            }
        }

        private void OnEnable()
        {
            if (_status != null)
                _status.StatusChanged += OnStatusChanged;
        }

        private void OnDisable()
        {
            if (_status != null)
                _status.StatusChanged -= OnStatusChanged;
            StopGraph();
            _phase = Phase.Standing;
        }

        private bool IsDown => _status.Has(StatusType.Knockdown) || _status.Has(StatusType.Grabbed);

        private void OnStatusChanged(StatusType type, bool isOn)
        {
            if (type != StatusType.Knockdown && type != StatusType.Grabbed)
                return;

            if (IsDown && (_phase == Phase.Standing || _phase == Phase.GettingUp))
                BeginFall();
            else if (!IsDown && (_phase == Phase.Falling || _phase == Phase.Lying))
                BeginGetUp();
        }

        private void Update()
        {
            if (_phase == Phase.Standing)
                return;

            _elapsed += Time.deltaTime;
            switch (_phase)
            {
                case Phase.Falling:
                    {
                        float fallLength = _fallClip.length;
                        _fall.SetTime(Mathf.Min(_elapsed, fallLength));
                        if (_elapsed >= fallLength)
                        {
                            _phase = Phase.Lying;
                            _elapsed = 0f;
                        }

                        SetWeights(1f, 0f, 0f);
                        break;
                    }

                case Phase.Lying:
                    {
                        _lie.SetTime(Mathf.Repeat(_elapsed, _lieClip.length));
                        float blend = Mathf.Clamp01(_elapsed / LieBlendSeconds);
                        SetWeights(1f - blend, blend, 0f);
                        break;
                    }

                case Phase.GettingUp:
                    {
                        _getUp.SetTime(Mathf.Min(_elapsed, _getUpClip.length));
                        SetWeights(0f, 0f, 1f);
                        if (_elapsed >= _getUpClip.length)
                        {
                            StopGraph();
                            _phase = Phase.Standing;
                        }

                        break;
                    }
            }
        }

        private void BeginFall()
        {
            EnsureGraph();
            _phase = Phase.Falling;
            _elapsed = 0f;
            SetDownComponents(false);
        }

        private void BeginGetUp()
        {
            EnsureGraph();
            _phase = Phase.GettingUp;
            _elapsed = 0f;
        }

        private void EnsureGraph()
        {
            if (_graph.IsValid())
                return;

            _graph = PlayableGraph.Create($"{name}_DebugKnockdown");
            _graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            _mixer = AnimationMixerPlayable.Create(_graph, 3);
            _fall = AnimationClipPlayable.Create(_graph, _fallClip);
            _lie = AnimationClipPlayable.Create(_graph, _lieClip);
            _getUp = AnimationClipPlayable.Create(_graph, _getUpClip);
            // 재생 위치는 Update에서 직접 정한다
            _fall.Pause();
            _lie.Pause();
            _getUp.Pause();
            _graph.Connect(_fall, 0, _mixer, 0);
            _graph.Connect(_lie, 0, _mixer, 1);
            _graph.Connect(_getUp, 0, _mixer, 2);
            var output = AnimationPlayableOutput.Create(_graph, "DebugKnockdown", _animator);
            output.SetSourcePlayable(_mixer);
            _graph.Play();
        }

        private void LateUpdate()
        {
            // 그래프는 수동 갱신이라 애니메이터 갱신 뒤 여기서 자세를 덮어쓴다
            if (_graph.IsValid())
                _graph.Evaluate(0f);
        }

        private void SetWeights(float fall, float lie, float getUp)
        {
            _mixer.SetInputWeight(0, fall);
            _mixer.SetInputWeight(1, lie);
            _mixer.SetInputWeight(2, getUp);
        }

        private void StopGraph()
        {
            if (_graph.IsValid())
                _graph.Destroy();
            SetDownComponents(true);
        }

        private void SetDownComponents(bool isEnabled)
        {
            if (_disableWhileDown == null)
                return;

            foreach (Behaviour component in _disableWhileDown)
            {
                if (component != null)
                    component.enabled = isEnabled;
            }
        }
    }
}
