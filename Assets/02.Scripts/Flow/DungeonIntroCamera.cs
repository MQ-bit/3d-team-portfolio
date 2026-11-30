using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace BoneBreaker
{
    /// <summary>
    /// 던전 시작 연출 (11/29 송재현). 판이 시작되면 먼저 탈출구를 높이서 비춘 뒤, 카메라가 위로 올라가 탈출구와 플레이어가 한 화면에
    /// 들어오게 맵을 내려다보고, 플레이어 자리로 내려와 평소 카메라로 넘긴다.
    /// 11/30: 탈출구에서 플레이어로 옆으로 날아오면 맵에 따라 맵 밖 빈 곳(검은 화면)만 보이거나, 길을 따라 날면 어지러워서
    /// 올라갔다 내려오는 움직임으로 바꿨다 (옆으로 훑지 않아 어지럽지 않고, 맵 전체가 화면 가운데를 채운다).
    /// 카메라 스크립트(CameraRig의 CameraMove·PartyCameraPullback)는 고치지 않는다: 그 스크립트들은 매 프레임 자기 위치에서 따라가므로,
    /// CameraShaker처럼 화면을 그리는 동안에만 카메라를 연출 자리로 옮기고 다 그리면 되돌린다 (평소 따라가기는 그대로 돈다).
    /// 연출 동안은 플레이어 조작을 막고, 건너뛸 수 없다 (11/30). 적 스폰도 이 동안 멈춘다 (SpawnDirector가 IsPlaying을 읽는다).
    /// GameFlow가 있는 씬이 열리면 스스로 하나 만든다. 맵에 탈출구(DungeonLayout.EscapePoint)가 없으면 아무것도 하지 않는다.
    /// </summary>
    public sealed class DungeonIntroCamera : MonoBehaviour
    {
        // 연출 값 (게임플레이 수치 아님, 실제 시간)
        private const float MaxWaitSeconds = 3f;      // 플레이어·카메라가 준비되기를 기다리는 최대 시간
        private const float HoldSeconds = 1.6f;       // 탈출구를 비추는 시간
        private const float RiseSeconds = 1.4f;       // 탈출구에서 맵 전체가 보이는 높이로 올라가는 시간
        private const float TopSeconds = 0.6f;        // 맵 전체를 내려다보는 시간
        private const float DescendSeconds = 1.6f;    // 플레이어 자리로 내려오는 시간
        private const float HighViewScale = 1.6f;     // 탈출구는 평소 카메라 거리의 이 배수만큼 떨어져 높이서 비춘다
        private const float FramePadding = 12f;       // 내려다볼 때 탈출구·플레이어 바깥으로 남기는 여백 (m)
        private const float FarClipMargin = 1.5f;     // 내려다보는 거리보다 이 배수만큼 멀리까지 그린다

        private Camera _camera;
        private Transform _player;
        private Transform _escape;
        private float _elapsed = -1f;   // -1: 아직, 0~: 연출 시간 (일시정지 중엔 멈춘다)
        private bool _overriding;
        private bool _shifted;
        private Vector3 _restorePosition;
        private float _restoreFarClip;
        private float _restoreFogDensity;

        private static float TotalSeconds => HoldSeconds + RiseSeconds + TopSeconds + DescendSeconds;

        /// <summary>시작 연출 중 (준비를 기다리는 동안 포함). 캐릭터 책·전체 지도·적 스폰이 이 동안 멈추게 읽는다 (11/29).</summary>
        public static bool IsPlaying { get; private set; }

        private void Awake()
        {
            IsPlaying = true;
        }

        private void OnDestroy()
        {
            IsPlaying = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        // 씬이 열릴 때 한 번만 찾는다 (프레임마다 찾지 않는다)
        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single || FindFirstObjectByType<GameFlow>() == null)
            {
                return;
            }

            var go = new GameObject(nameof(DungeonIntroCamera));
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<DungeonIntroCamera>();
        }

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
            RenderPipelineManager.endCameraRendering += OnEndCameraRendering;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            RenderPipelineManager.endCameraRendering -= OnEndCameraRendering;
            Restore();
        }

        private IEnumerator Start()
        {
            // GameFlow.Start가 플레이어를 만들 때까지 기다린다
            float giveUpAt = Time.unscaledTime + MaxWaitSeconds;
            DungeonLayout layout = null;
            while (Time.unscaledTime < giveUpAt)
            {
                layout = layout != null ? layout : FindFirstObjectByType<DungeonLayout>();
                if (layout != null && Party.HasPlayer && Party.Player.Object != null && Camera.main != null)
                {
                    break;
                }

                yield return null;
            }

            if (layout == null || layout.EscapePoint == null || !Party.HasPlayer || Party.Player.Object == null || Camera.main == null)
            {
                Debug.LogWarning("[DungeonIntroCamera] 탈출구·플레이어·카메라를 찾지 못해 시작 연출을 건너뜁니다.", this);
                Destroy(gameObject);
                yield break;
            }

            _camera = Camera.main;
            GameObject player = Party.Player.Object;
            _player = player.transform;
            _escape = layout.EscapePoint;
            CharacterInput.SetEnabled(player, false);
            _elapsed = 0f;
            _overriding = true;

            // 탈출구 → 올라가 내려다보기 → 플레이어로 내려오기 (건너뛰기 없음).
            // 일시정지 동안은 연출도 멈춘다 (11/30: 멈춘 사이 연출이 끝나 버려 안내 시작이 어긋났다)
            while (_elapsed < TotalSeconds)
            {
                if (!TimeControl.IsPaused)
                {
                    _elapsed += Time.unscaledDeltaTime;
                }

                yield return null;
            }

            _overriding = false;
            GameFlow flow = FindFirstObjectByType<GameFlow>();
            if (player != null && (flow == null || flow.State == RunState.Playing))
            {
                CharacterInput.SetEnabled(player, true);
            }

            Destroy(gameObject);
        }

        // 화면을 그리기 직전: 평소 카메라 자리(따라가기 스크립트가 이번 프레임 정한 자리)를 기억하고 연출 자리로 옮긴다
        private void OnBeginCameraRendering(ScriptableRenderContext context, Camera rendering)
        {
            Restore();
            if (!_overriding || rendering != _camera || _player == null || _escape == null)
            {
                return;
            }

            Transform view = rendering.transform;
            Vector3 natural = view.position;

            // 평소 카메라와 같은 각도로 본다. 오프셋은 매번 다시 잰다 (처음에 카메라가 플레이어를 따라잡는 중일 수 있다)
            Vector3 offset = natural - _player.position;
            Vector3 escapeView = _escape.position + offset * HighViewScale;
            Vector3 topView = TopView(rendering, offset, out float topDistance);

            float near = offset.magnitude;
            float escapeDistance = near * HighViewScale;
            Vector3 position;
            float distance;   // 지금 보고 있는 바닥까지의 거리 (안개를 맞추는 데 쓴다)
            float time = _elapsed - HoldSeconds;
            if (time <= 0f)
            {
                position = escapeView;
                distance = escapeDistance;
            }
            else if (time < RiseSeconds)
            {
                float t = Ease(time / RiseSeconds);
                position = Vector3.Lerp(escapeView, topView, t);
                distance = Mathf.Lerp(escapeDistance, topDistance, t);
            }
            else if (time < RiseSeconds + TopSeconds)
            {
                position = topView;
                distance = topDistance;
            }
            else
            {
                float t = Ease((time - RiseSeconds - TopSeconds) / DescendSeconds);
                position = Vector3.Lerp(topView, natural, t);
                distance = Mathf.Lerp(topDistance, near, t);
            }

            _restorePosition = natural;
            _restoreFarClip = rendering.farClipPlane;
            _restoreFogDensity = RenderSettings.fogDensity;
            _shifted = true;
            view.position = position;
            rendering.farClipPlane = Mathf.Max(_restoreFarClip, distance * FarClipMargin);

            // 던전 안개(지수 안개)는 100m만 떨어져도 화면을 거의 덮는다. 멀어진 만큼 옅게 해서 바닥이 평소와 같은 정도로 보이게 한다
            if (distance > near && near > 0.01f)
            {
                RenderSettings.fogDensity = _restoreFogDensity * near / distance;
            }
        }

        // 탈출구와 플레이어가 한 화면에 들어오는 자리: 둘의 가운데를 평소 각도로, 둘 사이 거리가 화면에 들어올 만큼 떨어져서 본다
        private Vector3 TopView(Camera rendering, Vector3 offset, out float distance)
        {
            Vector3 center = (_escape.position + _player.position) * 0.5f;
            float halfSpan = Vector3.Distance(_escape.position, _player.position) * 0.5f + FramePadding;
            float halfVertical = rendering.fieldOfView * 0.5f * Mathf.Deg2Rad;
            float halfHorizontal = Mathf.Atan(Mathf.Tan(halfVertical) * rendering.aspect);
            float halfAngle = Mathf.Min(halfVertical, halfHorizontal);
            distance = Mathf.Max(halfSpan / Mathf.Tan(halfAngle), offset.magnitude * HighViewScale);
            return center + offset.normalized * distance;
        }

        // 천천히 출발해 천천히 도착
        private static float Ease(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        private void OnEndCameraRendering(ScriptableRenderContext context, Camera rendering)
        {
            if (rendering == _camera)
            {
                Restore();
            }
        }

        // 다 그리면 평소 자리로 되돌린다 (따라가기 스크립트는 연출을 모른 채 이어서 따라간다)
        private void Restore()
        {
            if (_shifted && _camera != null)
            {
                _camera.transform.position = _restorePosition;
                _camera.farClipPlane = _restoreFarClip;
                RenderSettings.fogDensity = _restoreFogDensity;
            }

            _shifted = false;
        }
    }
}
