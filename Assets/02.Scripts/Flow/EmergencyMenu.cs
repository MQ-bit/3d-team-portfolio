using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 시연 중 예상치 못한 버그가 났을 때 쓰는 비상 메뉴 (11/29). 디버그 키(DebugCheats)와 달리 빌드에서도 동작한다.
    /// F12로 열고 닫는다. 열려 있는 동안은 게임 시간이 멈추고, 숫자 키(1~8, 숫자 패드 포함)로 고르면 실행한 뒤 닫힌다.
    /// 플레이어가 우연히 누르지 않게 화면에 안내는 띄우지 않는다. 씬에 두지 않아도 플레이를 시작하면 스스로 만들어진다.
    /// 던전(GameFlow가 있는 씬):
    ///   1 끼임 탈출: 파티 전원을 조금 전 지나온 바닥 자리로 되돌린다
    ///   2 다음 목표 앞으로 이동 (갇힌 동료 → 막힌 벽 → 탈출구)
    ///   3 파티 회복·부활
    ///   4 살아 있는 적 전부 처치 (습격 무리가 안 끝날 때 등)
    ///   5 조작·시간 복구: 멈추거나 느려진 시간을 풀고 플레이어 조작을 다시 켠다
    ///   6 탈출 성공 처리 → 엔딩
    ///   7 이 판 다시 시작 (같은 직업)
    ///   8 타이틀로
    /// 그 밖의 씬: 1 다음 씬으로 건너뛰기 (Build Settings 순서: 타이틀 → 직업 선택 → 던전, 엔딩 → 타이틀), 8 타이틀로.
    /// </summary>
    public class EmergencyMenu : MonoBehaviour
    {
        // 연출·판정 값 (게임플레이 수치 아님)
        private const int SortingOrder = 1100;            // 씬 전환 페이드(1000)보다 위
        private const float SafeRecordInterval = 1f;      // 안전 위치를 기억하는 간격 (초)
        private const int SafeHistory = 4;                // 끼임 탈출은 이만큼 전(약 3~4초 전) 위치로 되돌린다
        private const float SafeNavSample = 0.5f;         // 이 거리 안에 NavMesh가 있어야 안전한 자리로 본다
        private const float StuckSearchRadius = 15f;      // 기억한 자리가 없을 때 가까운 바닥을 찾는 거리
        private const float SafeMinMove = 1f;             // 이만큼 움직여야 새 자리로 기억한다

        private static readonly Key[] NumberKeys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8 };
        private static readonly Key[] NumpadKeys = { Key.Numpad1, Key.Numpad2, Key.Numpad3, Key.Numpad4, Key.Numpad5, Key.Numpad6, Key.Numpad7, Key.Numpad8 };

        private readonly Queue<Vector3> _safePositions = new Queue<Vector3>();
        private Vector3 _lastSafe;
        private readonly List<(string Label, System.Action Run)> _actions = new List<(string, System.Action)>();
        private float _nextRecordTime;
        private GameObject _panel;
        private Text _body;
        private bool _open;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (FindFirstObjectByType<EmergencyMenu>() != null)
            {
                return;
            }

            var go = new GameObject(nameof(EmergencyMenu));
            DontDestroyOnLoad(go);
            go.AddComponent<EmergencyMenu>();
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            TimeControl.Release(this);
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _safePositions.Clear();
            Close();
        }

        private void Update()
        {
            RecordSafePosition();

            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return;
            }

            if (keyboard.f12Key.wasPressedThisFrame)
            {
                if (_open)
                {
                    Close();
                }
                else
                {
                    Open();
                }

                return;
            }

            if (!_open)
            {
                return;
            }

            for (int i = 0; i < NumberKeys.Length; i++)
            {
                if (!keyboard[NumberKeys[i]].wasPressedThisFrame && !keyboard[NumpadKeys[i]].wasPressedThisFrame)
                {
                    continue;
                }

                System.Action action = FindAction(i + 1);
                if (action == null)
                {
                    return;
                }

                Close();
                action();
                return;
            }
        }

        // ── 메뉴 ──

        private void Open()
        {
            BuildActions();
            if (_panel == null)
            {
                BuildPanel();
            }

            var text = new System.Text.StringBuilder();
            text.Append("<b>비상 메뉴</b>  (F12 닫기)\n");
            foreach ((string label, System.Action _) in _actions)
            {
                text.Append('\n').Append(label);
            }

            _body.text = text.ToString();
            _panel.SetActive(true);
            _open = true;
            TimeControl.Set(this, 0f);
        }

        private void Close()
        {
            _open = false;
            if (_panel != null)
            {
                _panel.SetActive(false);
            }

            TimeControl.Release(this);
        }

        private System.Action FindAction(int number)
        {
            string prefix = number + " ";
            foreach ((string label, System.Action run) in _actions)
            {
                if (label.StartsWith(prefix))
                {
                    return run;
                }
            }

            return null;
        }

        private void BuildActions()
        {
            _actions.Clear();
            GameFlow flow = FindFirstObjectByType<GameFlow>();   // 메뉴를 열 때만
            if (flow != null)
            {
                bool playing = flow.State == RunState.Playing;
                if (playing)
                {
                    _actions.Add(("1  끼임 탈출 (조금 전 자리로)", Unstick));
                    _actions.Add(("2  다음 목표 앞으로 이동", DebugCheats.WarpToNextObjective));
                    _actions.Add(("3  파티 회복·부활", DebugCheats.HealParty));
                    _actions.Add(("4  적 전부 처치", DebugCheats.KillAllThreats));
                    _actions.Add(("5  조작·시간 복구", RestoreControl));
                    _actions.Add(("6  탈출 성공 처리 → 엔딩", GameEvents.RaiseEscaped));
                }

                _actions.Add(("7  이 판 다시 시작", flow.Restart));
            }
            else
            {
                int next = NextSceneIndex();
                if (next >= 0)
                {
                    _actions.Add(("1  다음 씬으로 건너뛰기", () => LoadScene(next)));
                }
            }

            if (SceneManager.GetActiveScene().buildIndex != 0)
            {
                _actions.Add(("8  타이틀로", () => LoadScene(0)));
            }
        }

        private void BuildPanel()
        {
            UIKit.CreateCanvas("EmergencyCanvas", transform, SortingOrder, out CanvasGroup group);
            group.blocksRaycasts = false;
            Image back = UIKit.CreateImage("EmergencyPanel", group.transform, null, new Color(0f, 0f, 0f, 0.85f));
            UIKit.Place(back.rectTransform, new Vector2(0f, 1f), new Vector2(300f, -230f), new Vector2(520f, 400f));
            _body = UIKit.CreateText("Body", back.rectTransform, string.Empty, 26, Color.white);
            _body.alignment = TextAnchor.UpperLeft;
            _body.supportRichText = true;
            _body.horizontalOverflow = HorizontalWrapMode.Wrap;
            _body.verticalOverflow = VerticalWrapMode.Overflow;
            UIKit.Stretch(_body.rectTransform, 24f);
            _panel = back.gameObject;
            _panel.SetActive(false);
        }

        // ── 동작 ──

        // 플레이어가 NavMesh 위에 살아 서 있을 때만 자리를 기억한다 (끼임 탈출이 되돌아갈 곳)
        private void RecordSafePosition()
        {
            if (Time.unscaledTime < _nextRecordTime || !Party.HasPlayer || Party.Player.Object == null)
            {
                return;
            }

            _nextRecordTime = Time.unscaledTime + SafeRecordInterval;
            if (Party.Player.Health is Health health && !health.IsAlive)
            {
                return;
            }

            Vector3 position = Party.Player.Object.transform.position;
            if (!NavMesh.SamplePosition(position, out NavMeshHit hit, SafeNavSample, NavMesh.AllAreas))
            {
                return;
            }

            // 제자리에 끼어 있으면 같은 자리로 기록이 덮이지 않게, 움직였을 때만 새로 기억한다
            if (_safePositions.Count > 0 && (hit.position - _lastSafe).sqrMagnitude < SafeMinMove * SafeMinMove)
            {
                return;
            }

            _lastSafe = hit.position;
            _safePositions.Enqueue(hit.position);
            while (_safePositions.Count > SafeHistory)
            {
                _safePositions.Dequeue();
            }
        }

        private void Unstick()
        {
            if (!Party.HasPlayer || Party.Player.Object == null)
            {
                return;
            }

            Vector3 target;
            if (_safePositions.Count > 0)
            {
                target = _safePositions.Peek();   // 기억한 자리 중 가장 오래된 곳
            }
            else if (NavMesh.SamplePosition(Party.Player.Object.transform.position, out NavMeshHit hit, StuckSearchRadius, NavMesh.AllAreas))
            {
                target = hit.position;
            }
            else
            {
                DungeonLayout layout = FindFirstObjectByType<DungeonLayout>();
                if (layout == null)
                {
                    return;
                }

                target = layout.StartPoint.position;
            }

            _safePositions.Clear();
            DebugCheats.WarpParty(target, "끼임 탈출");
            RestoreControl();
        }

        private static void RestoreControl()
        {
            TimeControl.Clear();
            if (Party.HasPlayer)
            {
                CharacterInput.SetEnabled(Party.Player.Object, true);
            }
        }

        // Build Settings 순서(타이틀 → 직업 선택 → 던전 → 엔딩)의 다음 씬. 마지막(엔딩)이면 타이틀
        private static int NextSceneIndex()
        {
            int current = SceneManager.GetActiveScene().buildIndex;
            int count = SceneManager.sceneCountInBuildSettings;
            if (current < 0 || count <= 1)
            {
                return -1;
            }

            return current + 1 < count ? current + 1 : 0;
        }

        // 판 기록을 지우고 넘어간다 (직업 선택은 지우지 않아 직업 선택을 건너뛰면 지난번·기본 직업으로 시작한다)
        private static void LoadScene(int buildIndex)
        {
            TimeControl.Clear();
            GameSession.Reset();
            CompanionSession.Reset();
            RunResult.Clear();
            SceneFader.Load(buildIndex);
        }
    }
}
