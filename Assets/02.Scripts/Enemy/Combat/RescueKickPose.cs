using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 플레이어가 F로 동료를 구출할 때 발차기 모션을 한 번 틀고, 발이 닿는 순간에 구출을 실행한다 (11/16 기획, RescuePoint가 쓴다).
    /// 플레이어 Animator 컨트롤러는 건드리지 않는다. 차는 동안만 PlayableGraph로 Animator 출력을 덮어쓰고, 끝나면 그래프를 지워 원래 컨트롤러로 돌아간다.
    /// 처음 구출할 때 실행 중에 플레이어 오브젝트에 붙는다 (프리팹은 고치지 않는다).
    /// shortcut: 차는 동안 이동·공격을 막는 처리는 없다 (플레이어 입력은 플레이어 담당 코드가 다룬다). 플레이어 쪽에 구출 모션이 생기면 그쪽으로 옮긴다.
    /// </summary>
    /// 11/29 (송재현): 광전사 궁극기로 큰 몸(Rig_Large 뼈대)이 켜져 있으면 큰 몸용 발차기(LargeKickClip)를 튼다 (보통 발차기는 뼈대가 달라 먹지 않는다).
    [DisallowMultipleComponent]
    public sealed class RescueKickPose : MonoBehaviour
    {
        // 큰 몸용 발차기에서 발이 닿는 지점 (Melee_Unarmed_Kick, 연출 값)
        private const float LargeKickImpact = 0.45f;

        /// <summary>큰 몸(Rig_Large)용 발차기 클립. RogueBehaviour가 넣는다. 없으면 보통 발차기를 그대로 쓴다.</summary>
        public static AnimationClip LargeKickClip { get; set; }

        private Animator _animator;
        private AnimationClip _clip;
        private PlayableGraph _graph;
        private AnimationClipPlayable _playable;
        private float _elapsed;
        private float _impactAt;
        private Action _onImpact;

        public bool IsPlaying => _graph.IsValid();

        /// <summary>
        /// user가 victim 쪽을 보고 발차기를 튼다. 발이 닿는 순간(impactNormalized) onImpact를 한 번 부른다.
        /// 이미 차는 중이거나 Animator가 없으면 false (호출한 쪽이 바로 구출하거나 다음 입력을 기다린다).
        /// </summary>
        public static bool TryPlay(GameObject user, Transform victim, AnimationClip clip, float impactNormalized, Action onImpact)
        {
            if (user == null || clip == null)
                return false;

            if (!user.TryGetComponent(out RescueKickPose pose))
                pose = user.AddComponent<RescueKickPose>();
            return pose.Begin(victim, clip, impactNormalized, onImpact);
        }

        private bool Begin(Transform victim, AnimationClip clip, float impactNormalized, Action onImpact)
        {
            if (IsPlaying)
                return false;

            if (_animator == null)
                _animator = GetComponentInChildren<Animator>();
            if (_animator == null)
                return false;

            if (LargeKickClip != null && IsLargeRig())
            {
                clip = LargeKickClip;
                impactNormalized = LargeKickImpact;
            }

            FaceTowards(victim);
            _clip = clip;
            _elapsed = 0f;
            _impactAt = Mathf.Clamp01(impactNormalized) * clip.length;
            _onImpact = onImpact;

            _graph = PlayableGraph.Create($"{name}_RescueKick");
            _graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            _playable = AnimationClipPlayable.Create(_graph, clip);
            // 재생 위치는 Update에서 직접 정한다
            _playable.Pause();
            var output = AnimationPlayableOutput.Create(_graph, "RescueKick", _animator);
            output.SetSourcePlayable(_playable);
            _graph.Play();
            return true;
        }

        private void Update()
        {
            if (!IsPlaying)
                return;

            _elapsed += Time.deltaTime;
            _playable.SetTime(Mathf.Min(_elapsed, _clip.length));

            if (_onImpact != null && _elapsed >= _impactAt)
            {
                Action impact = _onImpact;
                _onImpact = null;
                SoundManager.Play(SoundId.Enemy_RescueKick, transform.position + transform.forward * 0.6f);
                impact();
            }

            if (_elapsed >= _clip.length)
                Stop();
        }

        private void LateUpdate()
        {
            // 그래프는 수동 갱신이라 애니메이터 갱신 뒤 여기서 자세를 덮어쓴다
            if (IsPlaying)
                _graph.Evaluate(0f);
        }

        private void OnDisable()
        {
            // 차는 도중 꺼지면(사망·씬 정리) 구출 없이 끝낸다
            _onImpact = null;
            Stop();
        }

        private void Stop()
        {
            if (_graph.IsValid())
                _graph.Destroy();
        }

        // 광전사 궁극기의 큰 몸(Rig_Large 뼈대)이 지금 켜져 있는지
        private bool IsLargeRig()
        {
            foreach (Transform child in _animator.transform)
            {
                if (child.gameObject.activeSelf && child.name.Contains("Rig_Large"))
                {
                    return true;
                }
            }

            return false;
        }

        // 구출할 동료 쪽으로 몸을 돌린다. 플레이어는 Rigidbody로 움직이므로 같이 맞춘다
        private void FaceTowards(Transform victim)
        {
            if (victim == null)
                return;

            Vector3 direction = victim.position - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f)
                return;

            var facing = Quaternion.LookRotation(direction);
            transform.rotation = facing;
            if (TryGetComponent(out Rigidbody body))
                body.rotation = facing;
        }
    }
}
