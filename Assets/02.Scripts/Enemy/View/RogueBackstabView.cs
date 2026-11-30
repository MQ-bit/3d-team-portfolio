using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// Rogue 등 뒤 공격 연출 (11/24). RogueBehaviour가 부른다.
    /// 파고들기: 둘레를 돌다 등 뒤로 파고들 때 붉은 잔상을 남긴다 (재욱님 AfterimageVfx 재사용). 숨어 있을 때는 남기지 않는다.
    /// 예고: 파고들기 시작(적중 약 0.6초 전)부터 적중까지 두 칼에 별빛 반짝임이 계속 터진다 (돌아보면 피할 수 있다는 신호).
    /// 대상이 돌아봐 등 뒤가 아닌 공격이 되면 바로 꺼진다. 파고들기 없이 등 뒤 예비 동작을 시작해도 켜진다.
    /// 적중: 대상 몸에 화면 기준으로 고정된 대칭 X자 칼자국 두 줄(각 줄은 Rogue 쪽 끝에서 그어짐)·섬광·충격 고리·공격 방향으로 튀는 불꽃·뼛가루,
    /// Rogue 모션이 잠깐 멈춘다(타격 멈춤).
    /// 반짝임은 칼 뼈의 자식으로 한 번 만들어 재사용한다 (사망 디졸브·뼈 조각·은신은 파티클 렌더러를 건드리지 않는다).
    /// 칼자국은 부모 없이 하나만 만들어 매번 옮겨 재생한다. 수치는 모두 연출 값이다.
    /// </summary>
    public sealed class RogueBackstabView : MonoBehaviour
    {
        [Header("예고 반짝임")]
        [Tooltip("예비 동작 반짝임 (VFX_Enemy_RogueBackstabGlint). 칼마다 하나씩 붙는다")]
        [SerializeField] private GameObject _glintPrefab;
        [Tooltip("반짝임을 붙일 뼈 이름 (칼을 쥔 손)")]
        [SerializeField] private string[] _glintBones = { "handslot.l", "handslot.r" };
        [Tooltip("손 뼈 기준 반짝임 위치 (칼날 위쪽)")]
        [SerializeField] private Vector3 _glintOffset = new Vector3(0f, 0.7f, 0f);
        [Tooltip("반짝임을 다시 터뜨리는 간격(초). 파고들기부터 적중까지 계속 빛나게 한다 (반짝임 한 번 0.3초)")]
        [SerializeField, Min(0.05f)] private float _glintRepeat = 0.22f;
        [Tooltip("반짝임을 유지하는 최대 시간(초). 파고들다 끊겨(경직 등) 공격이 안 나와도 여기서 멈춘다")]
        [SerializeField, Min(0f)] private float _glintMaxSeconds = 1.2f;

        [Header("적중 칼자국")]
        [Tooltip("적중 칼자국 (VFX_Enemy_RogueBackstab). 루트가 카메라를 보고, 자식 회전이 칼자국 각도다")]
        [SerializeField] private GameObject _slashPrefab;
        [Tooltip("대상 발밑에서 칼자국 높이(m)")]
        [SerializeField] private float _slashHeight = 1.1f;
        [Tooltip("대상 중심에서 Rogue 쪽(대상 등)으로 내미는 거리(m). 0이면 대상 몸 한가운데에 그린다 (카메라 쪽으로 당기므로 몸에 묻히지 않는다)")]
        [SerializeField] private float _slashOutward = 0.05f;
        [Tooltip("카메라 쪽(시선 방향)으로 당기는 거리(m). 화면 위치는 그대로이고 대상·Rogue 몸에 가리지 않게 앞에 그린다")]
        [SerializeField] private float _slashTowardCamera = 2f;
        [Tooltip("X 전체를 화면에서 무작위로 기울이는 범위(±도). 같은 그림 반복을 줄인다")]
        [SerializeField] private float _slashRollJitter = 10f;
        [Tooltip("등 뒤 공격이 맞은 순간 Rogue 모션을 멈추는 시간(초). 칼이 박히는 느낌")]
        [SerializeField, Min(0f)] private float _hitPauseSeconds = 0.06f;

        [Header("파고들기 잔상")]
        [Tooltip("잔상 재질 (M_Enemy_RogueAfterimage). 비우면 잔상 없음")]
        [SerializeField] private Material _afterimageMaterial;
        [Tooltip("잔상 하나가 사라지는 시간(초)")]
        [SerializeField, Min(0.05f)] private float _afterimageSeconds = 0.22f;
        [Tooltip("잔상을 남기는 간격(초)")]
        [SerializeField, Min(0.02f)] private float _afterimageInterval = 0.09f;
        [Tooltip("파고들기 시작 후 잔상을 남기는 최대 시간(초). 공격 예비 동작이 시작되면 그 전에 멈춘다")]
        [SerializeField, Min(0f)] private float _afterimageDuration = 0.3f;

        private ParticleSystem[][] _glints;
        private GameObject _slash;
        private ParticleSystem[] _slashSystems;
        private Transform[] _strokes;
        private float[] _strokeAngles;
        private Transform _sparks;
        private Transform _model;
        private Animator _animator;
        private IConcealable _concealable;
        private bool _bound;

        private float _trailRemaining;
        private float _nextAfterimage;
        private float _glintRemaining;
        private float _nextGlint;
        private bool _paused;
        private float _pauseRemaining;
        private float _pausedSpeed;

        /// <summary>RogueBehaviour.BuildSpecialStates에서 모델 루트를 넘긴다. 반짝임을 칼 뼈에 붙인다.</summary>
        public void Bind(Transform model)
        {
            if (_bound)
                return;

            _bound = true;
            _model = model;
            _animator = model != null ? model.GetComponentInChildren<Animator>() : null;
            _concealable = GetComponent<IConcealable>();
            if (_glintPrefab == null || model == null)
                return;

            _glints = new ParticleSystem[_glintBones.Length][];
            for (int i = 0; i < _glintBones.Length; i++)
            {
                Transform bone = FindChild(model, _glintBones[i]);
                if (bone == null)
                {
                    Debug.LogWarning($"[RogueBackstabView] {name}: 뼈 '{_glintBones[i]}'를 찾지 못해 그 칼의 반짝임을 생략합니다.", this);
                    continue;
                }

                GameObject glint = Instantiate(_glintPrefab, bone);
                glint.transform.localPosition = _glintOffset;
                glint.transform.localRotation = Quaternion.identity;
                _glints[i] = glint.GetComponentsInChildren<ParticleSystem>();
            }
        }

        /// <summary>등 뒤로 파고들기 시작: 잠깐 동안 잔상을 남긴다.</summary>
        public void StartDashTrail()
        {
            if (_afterimageMaterial == null || _model == null)
                return;

            _trailRemaining = _afterimageDuration;
            _nextAfterimage = 0f;
        }

        /// <summary>
        /// 등 뒤 경고 시작: 두 칼을 반짝이고, 적중(PlaySlash)·취소(CancelWarning)·최대 시간까지 계속 다시 터뜨린다.
        /// 파고들기 시작(약 0.6초 전)과 등 뒤 예비 동작 시작에서 부른다. 이미 빛나는 중이면 이어 간다.
        /// </summary>
        public void StartGlint()
        {
            if (_glints == null)
                return;

            if (_glintRemaining <= 0f)
            {
                _nextGlint = 0f;
                _glintRemaining = _glintMaxSeconds;
                // 반짝임은 반복되지만 소리는 경고가 새로 시작될 때 한 번만
                SoundManager.Play(SoundId.Enemy_RogueBackstabGlint, transform.position);
            }
        }

        /// <summary>등 뒤가 아닌 공격이 시작됐거나(대상이 돌아봄) 공격이 끊겼다: 잔상·반짝임을 멈춘다. 이미 터진 반짝임은 마저 사라진다.</summary>
        public void CancelWarning()
        {
            _trailRemaining = 0f;
            _glintRemaining = 0f;
        }

        /// <summary>경고(반짝임 반복·잔상)가 진행 중인지.</summary>
        public bool IsWarning => _glintRemaining > 0f || _trailRemaining > 0f;

        /// <summary>
        /// 경고를 멈추고 이미 터진 반짝임도 바로 지운다. 파고들다 공격이 아닌 다른 행동(은신·덮치기 준비·경직 등)으로 바뀌었을 때 쓴다.
        /// 은신한 로그 위에 반짝임이 남으면 위치가 드러나고, 오지 않을 베기를 경고하게 된다.
        /// </summary>
        public void HideWarning()
        {
            CancelWarning();
            if (_glints == null)
                return;

            foreach (ParticleSystem[] systems in _glints)
                Stop(systems);
        }

        /// <summary>등 뒤 공격 적중: 대상 등 쪽(Rogue 쪽)에 칼자국을 띄우고 Rogue 모션을 잠깐 멈춘다.</summary>
        public void PlaySlash(Vector3 targetPosition, Vector3 attackerPosition)
        {
            _glintRemaining = 0f;
            PauseMotion();
            SoundManager.Play(SoundId.Enemy_RogueBackstab, targetPosition);
            if (_slashPrefab == null)
                return;

            if (_slash == null)
                CreateSlash();

            Vector3 through = targetPosition - attackerPosition;
            through.y = 0f;
            if (through.sqrMagnitude < 0.0001f)
                through = -transform.forward;
            through.Normalize();

            Vector3 position = targetPosition + Vector3.up * _slashHeight - through * _slashOutward;
            // X 모양은 화면 기준으로 고정한다(넓은 대칭 X, 무작위로 조금만 기울임). 공격 방향으로 통째로 돌리면
            // 위·아래에서 맞을 때 X가 세로로 눌리고 대각선에서는 + 모양이 되어 어색하다 (11/24 확인).
            // 방향은 모양 대신 각 줄이 Rogue 쪽 끝에서 그어지는 것과 불꽃이 튀는 쪽으로 보여 준다. 맞을 때만 부르므로 매번 찾아도 된다
            var rotation = Quaternion.LookRotation(through);
            Camera view = Camera.main;
            if (view != null)
            {
                Transform camera = view.transform;
                position -= camera.forward * _slashTowardCamera;
                float roll = Random.Range(-_slashRollJitter, _slashRollJitter);
                rotation = Quaternion.LookRotation(camera.forward, camera.up) * Quaternion.Euler(0f, 0f, roll);
                float screenAngle = Mathf.Atan2(Vector3.Dot(through, camera.up), Vector3.Dot(through, camera.right)) * Mathf.Rad2Deg;
                AimStrokes(screenAngle - roll);
            }

            _slash.transform.SetPositionAndRotation(position, rotation);
            Play(_slashSystems);
        }

        // 칼자국을 한 번 만들고, 줄(Stroke*)의 기본 각도와 불꽃 위치를 기억한다
        private void CreateSlash()
        {
            _slash = Instantiate(_slashPrefab);
            _slashSystems = _slash.GetComponentsInChildren<ParticleSystem>();

            int count = 0;
            foreach (Transform child in _slash.transform)
            {
                if (child.name.StartsWith("Stroke"))
                    count++;
                else if (child.name == "Sparks")
                    _sparks = child;
            }

            _strokes = new Transform[count];
            _strokeAngles = new float[count];
            int index = 0;
            foreach (Transform child in _slash.transform)
            {
                if (!child.name.StartsWith("Stroke"))
                    continue;

                _strokes[index] = child;
                _strokeAngles[index] = child.localEulerAngles.z;
                index++;
            }
        }

        // attackAngle = 칼자국 면 안에서 공격이 지나가는 방향(도). 줄마다 기본 각도 또는 반대 방향 중
        // 공격 방향과 같은 쪽을 골라, Rogue 쪽 끝에서 시작해 반대쪽으로 그어지게 한다 (선 모양은 같다). 불꽃은 그 방향으로 튄다
        private void AimStrokes(float attackAngle)
        {
            float radians = attackAngle * Mathf.Deg2Rad;
            var attack = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians));
            for (int i = 0; i < _strokes.Length; i++)
            {
                float angle = _strokeAngles[i];
                float strokeRadians = angle * Mathf.Deg2Rad;
                if (Vector2.Dot(new Vector2(Mathf.Cos(strokeRadians), Mathf.Sin(strokeRadians)), attack) < 0f)
                    angle += 180f;
                _strokes[i].localRotation = Quaternion.Euler(0f, 0f, angle);
            }

            if (_sparks != null)
                _sparks.localRotation = Quaternion.Euler(0f, 0f, attackAngle);
        }

        /// <summary>죽거나 풀로 돌아갈 때 남은 연출을 지운다.</summary>
        public void StopAll()
        {
            _trailRemaining = 0f;
            _glintRemaining = 0f;
            ResumeMotion();
            if (_glints != null)
            {
                foreach (ParticleSystem[] systems in _glints)
                    Stop(systems);
            }

            Stop(_slashSystems);
        }

        private void Update()
        {
            float deltaTime = Time.deltaTime;

            if (_paused)
            {
                _pauseRemaining -= deltaTime;
                if (_pauseRemaining <= 0f)
                    ResumeMotion();
            }

            if (_glintRemaining > 0f)
            {
                _glintRemaining -= deltaTime;
                _nextGlint -= deltaTime;
                if (_nextGlint <= 0f && _glintRemaining > 0f)
                {
                    _nextGlint = _glintRepeat;
                    foreach (ParticleSystem[] systems in _glints)
                        Play(systems);
                }
            }

            if (_trailRemaining <= 0f)
                return;

            _trailRemaining -= deltaTime;
            _nextAfterimage -= deltaTime;
            if (_nextAfterimage > 0f)
                return;

            _nextAfterimage = _afterimageInterval;
            // 숨어 있으면 잔상이 위치를 드러내므로 남기지 않는다
            if (_concealable == null || !_concealable.IsConcealed)
                AfterimageVfx.Spawn(_model, _afterimageMaterial, _afterimageSeconds);
        }

        // 공격 타이머는 그대로 흐르므로 모션만 잠깐 늦어진다 (0.06초, 복귀 동작 끝이 그만큼 잘린다)
        private void PauseMotion()
        {
            if (_animator == null || _hitPauseSeconds <= 0f || _paused)
                return;

            _paused = true;
            _pausedSpeed = _animator.speed;
            _animator.speed = 0f;
            _pauseRemaining = _hitPauseSeconds;
        }

        private void ResumeMotion()
        {
            if (!_paused)
                return;

            _paused = false;
            _pauseRemaining = 0f;
            // 멈춘 사이 다른 동작(경직 등)이 속도를 바꿨으면 그 값을 둔다
            if (_animator != null && _animator.speed == 0f)
                _animator.speed = _pausedSpeed;
        }

        private void OnDisable()
        {
            StopAll();
        }

        private void OnDestroy()
        {
            if (_slash != null)
                Destroy(_slash);
        }

        private static void Play(ParticleSystem[] systems)
        {
            if (systems == null)
                return;

            foreach (ParticleSystem system in systems)
            {
                system.Clear(false);
                system.Play(false);
            }
        }

        private static void Stop(ParticleSystem[] systems)
        {
            if (systems == null)
                return;

            foreach (ParticleSystem system in systems)
            {
                if (system != null)
                    system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        private static Transform FindChild(Transform root, string childName)
        {
            if (root.name == childName)
                return root;

            foreach (Transform child in root)
            {
                Transform found = FindChild(child, childName);
                if (found != null)
                    return found;
            }

            return null;
        }
    }
}
