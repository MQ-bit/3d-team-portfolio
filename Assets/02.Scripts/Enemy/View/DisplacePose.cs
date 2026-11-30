using System;
using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 끌림·밀림 자세를 코드로 만든다 (맞는 클립이 없어 서 있는 자세 위에 뼈 회전을 덧붙인다).
    /// 끌림 = 빨려 듦: 몸이 살짝 떠서 중심 쪽으로 기울어 끌려가고, 팔다리는 뒤로 휘날리며 허우적댄다.
    /// 밀림 = 날아감: 상체가 앞으로 접히고 팔다리가 앞으로 휘날리며 짧게 떴다 내려온다.
    /// 끌림이 이어서 들어오면(블랙홀처럼 0.1초마다) 처음부터 다시 하지 않고 이어 간다.
    /// EnemyAnimator가 Begin을 부르고 LateUpdate(애니메이터가 자세를 정한 뒤)에서 Tick을 부른다.
    /// 값은 모두 연출 파라미터라 코드·인스펙터에 둔다. 각도는 모델 기준, +피치 = 앞으로 숙임.
    /// </summary>
    [Serializable]
    public class DisplacePose
    {
        [Tooltip("자세로 들어가는 시간(초): 끌림")]
        [SerializeField] private float _pullBlendIn = 0.12f;
        [Tooltip("자세로 들어가는 시간(초): 밀림")]
        [SerializeField] private float _pushBlendIn = 0.05f;
        [Tooltip("이동이 끝난 뒤 평소 자세로 돌아오는 시간(초). 이 시간도 경직으로 붙잡아 둔다")]
        [SerializeField] private float _recoverSeconds = 0.3f;

        [Header("끌림 (빨려 듦)")]
        [Tooltip("몸이 뜨는 높이(m, 모델 크기 기준)")]
        [SerializeField] private float _pullLift = 0.25f;
        [Tooltip("몸이 중심 쪽으로 기우는 각도(골반+척추+가슴 합계). 골반이 기울면 다리는 뒤로 남는다")]
        [SerializeField] private float _pullLean = 55f;
        [Tooltip("팔이 뒤로 휘날리는 각도")]
        [SerializeField] private float _pullArmTrail = 70f;
        [Tooltip("팔 허우적거림 크기(도)·빠르기(Hz)")]
        [SerializeField] private float _pullFlailDegrees = 28f;
        [SerializeField] private float _pullFlailHz = 6.5f;
        [Tooltip("다리 버둥거림 크기(도)·빠르기(Hz)")]
        [SerializeField] private float _pullKickDegrees = 22f;
        [SerializeField] private float _pullKickHz = 5f;
        [Tooltip("몸·머리 떨림 크기(도). 쿼터뷰에서는 머리 흔들림이 가장 잘 보인다")]
        [SerializeField] private float _pullShakeDegrees = 6f;

        [Header("밀림 (날아감)")]
        [Tooltip("떴다 내려오는 높이(m, 모델 크기 기준)")]
        [SerializeField] private float _pushLift = 0.3f;
        [Tooltip("상체가 앞으로 접히는 각도(골반+척추+가슴 합계)")]
        [SerializeField] private float _pushFold = 38f;
        [Tooltip("팔이 앞으로 휘날리는 각도")]
        [SerializeField] private float _pushArmFling = 90f;
        [Tooltip("팔이 양옆으로 벌어지는 각도")]
        [SerializeField] private float _pushArmSpread = 65f;
        [Tooltip("맞는 순간 고개가 뒤로 젖혀지는 각도와, 젖혀졌다가 상체가 접히기까지의 시간(초)")]
        [SerializeField] private float _pushHeadSnap = 30f;
        [SerializeField] private float _pushSnapSeconds = 0.12f;
        [Tooltip("다리가 앞으로 끌리는 각도·무릎 굽힘")]
        [SerializeField] private float _pushLegTrail = 30f;
        [SerializeField] private float _pushKneeBend = 35f;

        // 0 hips, 1 spine, 2 chest, 3 head, 4/5 upperarm l/r, 6/7 lowerarm l/r, 8/9 upperleg l/r, 10/11 lowerleg l/r
        private static readonly string[] BoneNames =
        {
            "hips", "spine", "chest", "head", "upperarm.l", "upperarm.r", "lowerarm.l", "lowerarm.r",
            "upperleg.l", "upperleg.r", "lowerleg.l", "lowerleg.r",
        };

        private Transform _model;
        private Transform[] _bones;
        // 서 있는 클립(Idle)은 root 뼈 위치를 정하지 않아, 등장 클립이 남긴 땅속 위치(약 -3m)가 그대로 남을 수 있다.
        // 자세를 보이는 동안 기본 위치로 잡아 둔다
        private Transform _rigRoot;
        private Vector3 _rigRootRest;
        // 애니메이터가 본을 쓰지 않은 프레임에 덧붙인 회전이 쌓이지 않게, 마지막으로 쓴 값과 그 전 기준을 기억한다
        private Quaternion[] _baseRotation;
        private Quaternion[] _writtenRotation;
        private Vector3 _hipsBasePosition;
        private Vector3 _hipsWrittenPosition;
        private bool _hasWritten;

        private bool _active;
        private bool _pull;
        private float _startTime;
        private float _moveEndTime;
        private float _weight;

        public void Init(Transform model, Func<string, Transform> findChild)
        {
            _model = model;
            _bones = new Transform[BoneNames.Length];
            for (int i = 0; i < BoneNames.Length; i++)
            {
                _bones[i] = findChild(BoneNames[i]);
            }

            _rigRoot = findChild("root");
            if (_rigRoot != null)
            {
                _rigRootRest = _rigRoot.localPosition;
            }

            _baseRotation = new Quaternion[BoneNames.Length];
            _writtenRotation = new Quaternion[BoneNames.Length];
        }

        /// <summary>
        /// 자세를 시작하거나(같은 종류가 이어서 들어오면) 늘린다. moveSeconds = 실제로 움직이는 시간.
        /// 돌려주는 값 = 지금부터 평소 자세로 돌아오기까지의 시간.
        /// </summary>
        public float Begin(bool pull, float moveSeconds)
        {
            float now = Time.time;
            bool continuing = _active && _pull == pull && now <= _moveEndTime + _recoverSeconds;
            if (!continuing)
            {
                _active = true;
                _pull = pull;
                _startTime = now;
                _weight = 0f;
            }

            float end = now + Mathf.Max(0f, moveSeconds);
            _moveEndTime = continuing ? Mathf.Max(_moveEndTime, end) : end;
            return _moveEndTime + _recoverSeconds - now;
        }

        public void Stop()
        {
            _active = false;
            _weight = 0f;
        }

        public bool IsActive => _active;

        public void Tick()
        {
            if (_bones == null)
            {
                return;
            }

            RestoreIfNotAnimated();
            if (!_active)
            {
                return;
            }

            float now = Time.time;
            float blendIn = _pull ? _pullBlendIn : _pushBlendIn;
            if (now <= _moveEndTime)
            {
                _weight = blendIn > 0f ? Mathf.MoveTowards(_weight, 1f, Time.deltaTime / blendIn) : 1f;
            }
            else
            {
                float u = _recoverSeconds > 0f ? (now - _moveEndTime) / _recoverSeconds : 1f;
                if (u >= 1f)
                {
                    Stop();
                    return;
                }

                // 남아 있던 무게에서 부드럽게 0으로
                _weight = Mathf.Min(_weight, 1f - Mathf.SmoothStep(0f, 1f, u));
            }

            if (_rigRoot != null)
            {
                _rigRoot.localPosition = _rigRootRest;
            }

            CaptureBase();
            float t = now - _startTime;
            if (_pull)
            {
                ApplyPull(t, _weight);
            }
            else
            {
                ApplyPush(t, _weight);
            }

            CaptureWritten();
        }

        private void ApplyPull(float t, float w)
        {
            Vector3 right = _model.right;
            Vector3 forward = _model.forward;
            float flail = Mathf.Sin(t * _pullFlailHz * Mathf.PI * 2f);
            float flail2 = Mathf.Sin(t * _pullFlailHz * Mathf.PI * 2f + 2.1f);
            float kick = Mathf.Sin(t * _pullKickHz * Mathf.PI * 2f);
            float shake = Mathf.Sin(t * 23f) * _pullShakeDegrees;

            // 살짝 떠서 위아래로 흔들림
            float lift = _pullLift * (1f + 0.25f * Mathf.Sin(t * 9f));
            Lift(lift * w);

            // 몸통이 중심 쪽(앞)으로 끌려 기움 (골반 50%, 척추 25%, 가슴 25%) + 좌우 떨림
            Pitch(0, _pullLean * 0.5f * w, right);
            Roll(0, shake * w, forward);
            Pitch(1, _pullLean * 0.25f * w, right);
            Pitch(2, _pullLean * 0.25f * w, right);
            // 머리는 버티듯 살짝 젖힘
            Pitch(3, (-12f + shake) * w, right);

            // 팔: 뒤로 휘날리며 바깥으로 벌어진 채 허우적
            Pitch(4, (_pullArmTrail + flail * _pullFlailDegrees) * w, right);
            Pitch(5, (_pullArmTrail + flail2 * _pullFlailDegrees) * w, right);
            Roll(4, (-35f - flail2 * 15f) * w, forward);
            Roll(5, (35f + flail * 15f) * w, forward);
            Pitch(6, -20f * w, right);
            Pitch(7, -20f * w, right);

            // 다리: 뒤에 남아 끌리며 번갈아 버둥
            Pitch(8, (10f + kick * _pullKickDegrees) * w, right);
            Pitch(9, (10f - kick * _pullKickDegrees) * w, right);
            Pitch(10, (25f + Mathf.Max(0f, kick) * 30f) * w, right);
            Pitch(11, (25f + Mathf.Max(0f, -kick) * 30f) * w, right);
        }

        private void ApplyPush(float t, float w)
        {
            Vector3 right = _model.right;
            Vector3 forward = _model.forward;
            float moveSeconds = Mathf.Max(0.05f, _moveEndTime - _startTime);
            float u = Mathf.Clamp01(t / moveSeconds);

            // 맞는 순간 툭 떴다가 이동 끝에 내려옴
            Lift(_pushLift * Mathf.Sin(u * Mathf.PI) * w);

            // 맞는 순간 고개가 뒤로 젖혀졌다가(_pushSnapSeconds) 상체가 앞으로 접힘. 끝으로 갈수록 조금 풀림
            float snapU = _pushSnapSeconds > 0f ? Mathf.Clamp01(t / _pushSnapSeconds) : 1f;
            float fold = _pushFold * Mathf.Lerp(0.3f, 1f, snapU) * Mathf.Lerp(1f, 0.7f, u);
            Pitch(0, fold * 0.25f * w, right);
            Pitch(1, fold * 0.4f * w, right);
            Pitch(2, fold * 0.35f * w, right);
            Pitch(3, Mathf.Lerp(-_pushHeadSnap, 5f, snapU) * w, right);

            // 팔이 앞으로 휘날리며 벌어짐 (처음 0.1초에 더 크게 튕김)
            float snap = 1f + 0.3f * Mathf.Clamp01(1f - t / 0.1f);
            Pitch(4, -_pushArmFling * snap * w, right);
            Pitch(5, -_pushArmFling * 0.85f * snap * w, right);
            Roll(4, -_pushArmSpread * w, forward);
            Roll(5, _pushArmSpread * w, forward);
            Pitch(6, -25f * w, right);
            Pitch(7, -25f * w, right);

            // 다리는 앞에 끌리고 무릎이 굽음
            Pitch(8, -_pushLegTrail * w, right);
            Pitch(9, -_pushLegTrail * 0.7f * w, right);
            Pitch(10, _pushKneeBend * w, right);
            Pitch(11, _pushKneeBend * 1.2f * w, right);
        }

        private void Lift(float meters)
        {
            Transform hips = _bones[0];
            if (hips != null)
            {
                hips.position += _model.TransformVector(Vector3.up * meters);
            }
        }

        // 모델의 오른쪽 축으로 돌림: +각도 = 앞으로 숙임(팔다리는 뒤로)
        private void Pitch(int index, float degrees, Vector3 axis)
        {
            Transform bone = _bones[index];
            if (bone != null && degrees != 0f)
            {
                bone.rotation = Quaternion.AngleAxis(degrees, axis) * bone.rotation;
            }
        }

        // 모델의 앞 축으로 돌림: +각도 = 오른쪽으로 벌어짐
        private void Roll(int index, float degrees, Vector3 axis)
        {
            Pitch(index, degrees, axis);
        }

        private void CaptureBase()
        {
            for (int i = 0; i < _bones.Length; i++)
            {
                if (_bones[i] != null)
                {
                    _baseRotation[i] = _bones[i].localRotation;
                }
            }

            if (_bones[0] != null)
            {
                _hipsBasePosition = _bones[0].localPosition;
            }
        }

        private void CaptureWritten()
        {
            for (int i = 0; i < _bones.Length; i++)
            {
                if (_bones[i] != null)
                {
                    _writtenRotation[i] = _bones[i].localRotation;
                }
            }

            if (_bones[0] != null)
            {
                _hipsWrittenPosition = _bones[0].localPosition;
            }

            _hasWritten = true;
        }

        // 애니메이터가 이번 프레임에 본을 다시 쓰지 않았으면(값이 지난번 쓴 그대로) 덧붙이기 전 기준으로 되돌린다
        private void RestoreIfNotAnimated()
        {
            if (!_hasWritten)
            {
                return;
            }

            for (int i = 0; i < _bones.Length; i++)
            {
                Transform bone = _bones[i];
                if (bone != null && bone.localRotation == _writtenRotation[i])
                {
                    bone.localRotation = _baseRotation[i];
                }
            }

            Transform hips = _bones[0];
            if (hips != null && hips.localPosition == _hipsWrittenPosition)
            {
                hips.localPosition = _hipsBasePosition;
            }

            _hasWritten = false;
        }
    }
}
