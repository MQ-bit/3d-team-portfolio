using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BoneBreaker
{
    /// <summary>판 진행 상태. 직렬화하지 않지만 값은 다른 Enum과 같은 규칙으로 번호를 쓴다.</summary>
    public enum RunState
    {
        Starting = 0,
        Playing = 1,
        Cleared = 2,
        GameOver = 3
    }

    /// <summary>
    /// 던전 씬에 하나. 판의 시작 순서(맵 → 플레이어 → 감옥 동료)를 정하고, 끝나는 사건(탈출·사망)을 한 번만 처리한다.
    /// 판이 어떻게 시작하고 끝나는지는 이 파일 하나만 보면 된다.
    /// 결과 화면은 모른다. Ended 이벤트만 내보내고 ResultScreen이 그것을 듣는다.
    /// </summary>
    public class GameFlow : MonoBehaviour
    {
        [SerializeField] private GameConfig _config;
        [SerializeField] private ClassPrefabs _prefabs;
        [SerializeField] private PlayerSpawner _playerSpawner;
        [SerializeField] private CompanionSpawner _companionSpawner;
        [Tooltip("이 판의 맵 (Map_Fixed 또는 ProceduralDungeon의 DungeonLayout). 비워 두면 씬에서 찾는다")]
        [SerializeField] private DungeonLayout _layout;
        [Tooltip("사망 후 결과 화면까지 기다리는 시간(초, 실제 시간)")]
        [SerializeField, Min(0f)] private float _gameOverDelay = 1.5f;

        public RunState State { get; private set; } = RunState.Starting;

        /// <summary>결과가 정해지고 화면을 보여 줄 때 한 번 (Cleared 또는 GameOver). 결과 화면·사운드가 듣는다.</summary>
        public event Action<RunState> Ended;

        private void OnEnable()
        {
            GameEvents.PlayerDied += OnPlayerDied;
            GameEvents.Escaped += OnEscaped;
        }

        private void OnDisable()
        {
            GameEvents.PlayerDied -= OnPlayerDied;
            GameEvents.Escaped -= OnEscaped;
        }

        private void Start()
        {
            // 맵 프리팹만 씬에 놓으면 연결 없이 동작하게 한다. 절차적 맵은 생성기가 Awake에서 이미 채워 두었다
            if (_layout == null)
            {
                _layout = FindFirstObjectByType<DungeonLayout>();
            }

            if (_layout == null || _playerSpawner == null || _companionSpawner == null)
            {
                Debug.LogError($"[GameFlow] {name}: 맵(DungeonLayout)·PlayerSpawner·CompanionSpawner 중 비어 있는 칸이 있어 판을 시작하지 않습니다.", this);
                return;
            }

            var factory = new PartyFactory(_prefabs, _config);
            ClassType selected = ClassSelection.Selected;

            // 0. 맵 (고정 맵이든 생성 맵이든 같은 DungeonLayout)
            DungeonLayout layout = _layout;
            // 1. 플레이어 (파티 등록까지)
            _playerSpawner.Spawn(selected, layout.StartPoint, factory);
            // 2. 감옥 동료 (파티 등록은 구출 때)
            _companionSpawner.Spawn(selected, layout.Jails, factory);
            // 3. 시작
            State = RunState.Playing;
        }

        private void OnEscaped()
        {
            End(RunState.Cleared, 0f);
        }

        private void OnPlayerDied()
        {
            End(RunState.GameOver, _gameOverDelay);
        }

        // 먼저 온 사건만 처리한다 (탈출 지점에서 동시에 죽는 경우 등). 시작 전(Starting)에 온 사건도 무시한다.
        private void End(RunState result, float delay)
        {
            if (State != RunState.Playing)
            {
                return;
            }

            State = result;
            Debug.Log($"[GameFlow] 판 종료: {result}");

            // 결과 화면 버튼을 누를 때 공격이 나가거나 키 입력이 쌓이지 않게 파티 전원의 입력을 끈다.
            // 사망 시 조작 잠금도 이것으로 한다 (MG08에는 잠금이 없다)
            foreach (PartyMember member in Party.Members)
            {
                CharacterInput.SetEnabled(member.Object, false);
            }

            StartCoroutine(ShowResult(result, delay));
        }

        private IEnumerator ShowResult(RunState result, float delay)
        {
            if (delay > 0f)
            {
                yield return new WaitForSecondsRealtime(delay);
            }

            Time.timeScale = 0f;
            Ended?.Invoke(result);
        }

        /// <summary>같은 씬을 다시 불러온다. 직업 선택은 GameSession.Reset이 지우지 않으므로 같은 직업으로 다시 시작한다.</summary>
        public void Restart()
        {
            Time.timeScale = 1f;
            GameSession.Reset();
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        // 결과 화면에서 Play를 멈추거나 다른 씬으로 가도 시간이 멈춘 채 남지 않게 한다
        private void OnDestroy()
        {
            if (State == RunState.Cleared || State == RunState.GameOver)
            {
                Time.timeScale = 1f;
            }
        }

        [ContextMenu("테스트/탈출 성공")]
        private void DebugEscape()
        {
            GameEvents.RaiseEscaped();
        }

        [ContextMenu("테스트/플레이어 사망")]
        private void DebugKillPlayer()
        {
            // 실제 사망 경로(Health.Died → PlayerSpawner → PlayerDied)를 그대로 탄다
            if (Party.HasPlayer && Party.Player.Object.TryGetComponent(out Health health))
            {
                health.Kill();
                return;
            }

            GameEvents.RaisePlayerDied();
        }
    }
}
