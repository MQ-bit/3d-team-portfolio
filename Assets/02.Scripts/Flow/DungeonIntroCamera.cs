using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace BoneBreaker
{
    /// <summary>
    /// 던전 시작 연출 (11/29 송재현). 판이 시작되면 먼저 탈출구를 높이서 비춘 뒤, 카메라가 내려오며 플레이어 자리로 날아와 평소 카메라로 넘긴다.
    /// 카메라 스크립트(CameraRig의 CameraMove·PartyCameraPullback)는 고치지 않는다: 그 스크립트들은 매 프레임 자기 위치에서 따라가므로,
    /// CameraShaker처럼 화면을 그리는 동안에만 카메라를 연출 자리로 옮기고 다 그리면 되돌린다 (평소 따라가기는 그대로 돈다).
    /// 연출 동안은 플레이어 조작을 막고, 아무 키·클릭으로 건너뛸 수 있다 (다시 하기를 자주 할 때).
    /// GameFlow가 있는 씬이 열리면 스스로 하나 만든다. 맵에 탈출구(DungeonLayout.EscapePoint)가 없으면 아무것도 하지 않는다.
    /// </summary>
    public sealed class DungeonIntroCamera : MonoBehaviour
    {
        // 연출 값 (게임플레이 수치 아님, 실제 시간)
        private const float MaxWaitSeconds = 3f;      // 플레이어·카메라가 준비되기를 기다리는 최대 시간
        private const float HoldSeconds = 1.6f;       // 탈출구를 비추는 시간
        private const float TravelSeconds = 2.6f;     // 탈출구에서 플레이어까지 날아오는 시간
        private const float HighViewScale = 1.6f;     // 탈출구는 평소 카메라 거리의 이 배수만큼 떨어져 높이서 비춘다
        private const float ArcHeight = 6f;           // 날아오는 동안 위로 볼록하게 지나가는 높이 (m)
        private const float SkipBlendSeconds = 0.35f; // 건너뛰면 이 시간 동안 평소 자리로 빠르게 넘어간다

        private Camera _camera;
        private Transform _player;
        private Transform _escape;
        private Vector3 _fromPosition;
        private float _progress = -1f;   // -1: 아직, 0~1: 날아오는 중 (0 = 탈출구 자리)
        private bool _overriding;
        private bool _shifted;
        private Vector3 _restorePosition;

        /// <summary>시작 연출 중 (준비를 기다리는 동안 포함). 캐릭터 책·전체 지도가 이 동안 열리지 않게 읽는다 (11/29).</summary>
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
            _progress = 0f;
            _overriding = true;

            // 탈출구를 잠깐 보여 준 뒤 날아온다. 아무 키·클릭이면 빠르게 넘어간다
            float holdUntil = Time.unscaledTime + HoldSeconds;
            float duration = TravelSeconds;
            while (_progress < 1f)
            {
                if (SkipPressed() && duration > SkipBlendSeconds)
                {
                    holdUntil = 0f;
                    duration = SkipBlendSeconds;
                }

                if (Time.unscaledTime >= holdUntil)
                {
                    _progress = Mathf.Min(1f, _progress + Time.unscaledDeltaTime / duration);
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

            // 탈출구 자리: 평소 카메라와 같은 각도로, 플레이어를 보는 오프셋을 늘려 높이서 비춘다.
            // 처음에 카메라가 플레이어를 따라잡는 중일 수 있어, 탈출구를 비추는 동안(아직 출발 전)에는 매번 다시 잰다
            if (_progress <= 0f)
            {
                _fromPosition = _escape.position + (natural - _player.position) * HighViewScale;
            }

            float t = _progress * _progress * (3f - 2f * _progress);   // 천천히 출발해 천천히 도착
            _restorePosition = natural;
            _shifted = true;
            view.position = Vector3.Lerp(_fromPosition, natural, t) + Vector3.up * (ArcHeight * Mathf.Sin(Mathf.PI * t));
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
            }

            _shifted = false;
        }

        private static bool SkipPressed()
        {
            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            return (keyboard != null && keyboard.anyKey.wasPressedThisFrame)
                || (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame));
        }
    }
}
