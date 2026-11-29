using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BoneBreaker;
using BoneBreaker.Enemy;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

/// <summary>
/// 스킬 미리보기 자동 녹화 (11/28 송재현). 던전 씬을 플레이해 세 직업의 일곱 칸을 차례로 쓰고 3초씩 찍는다 (SkillPreviewCapture).
/// 직업마다 다시 시작해(GameFlow.Restart) 무적을 켜고, 스킬을 모두 열고(SkillBook 해금 규칙을 이번 플레이에서만 끈다), HUD를 숨기고 카메라를 당긴 뒤
/// (자원·마법 구슬은 칸마다 가득 채운다). 적은 처치하지 않고 풀로 되돌리고(경험치가 쌓이지 않게), 그래도 레벨업 창 등이 게임을 멈추면 바로 푼다.
/// 튜토리얼 안내 카드·길잡이 말풍선도 닫고, 녹화 중에는 길잡이 길 안내가 뜨지 않게 막는다 (Wayfinder._holding).
/// 11/28: 패시브만 다시 찍기(BeginPassiveOnly). 직업마다 새로 시작해 패시브 하나만 찍는다 (앞 칸의 궁극기가 남지 않게).
/// 메이지 패시브는 Q→E→R을 차례로 써 마법 구슬이 하나씩 줄어드는 모습을 찍는다 (그동안 구슬을 채우지 않는다).
/// 칸마다 잡몹을 앞에 불러 마우스를 그쪽에 두고 키 입력을 흉내 낸다 (Input System 이벤트). 끝나면 플레이 모드를 끈다.
/// 도는 동안 마우스·키보드를 건드리면 입력이 섞인다. 연출 값은 모두 여기 둔다 (녹화 전용 도구).
/// </summary>
public static class SkillPreviewAutoRecorder
{
    private const string DungeonScene = "Assets/01.Scenes/Dungeon.unity";
    private const float RecordSeconds = 3f;
    private const float ZoomScale = 0.6f;   // 녹화 중 카메라 화각 배율 (캐릭터가 크게 보이게)

    private static readonly ClassType[] Classes = { ClassType.Berserker, ClassType.Crossbow, ClassType.Mage };
    private static readonly SkillSlot[] Slots =
    {
        SkillSlot.Basic, SkillSlot.Heavy, SkillSlot.Dodge, SkillSlot.Q, SkillSlot.E, SkillSlot.R, SkillSlot.Passive,
    };

    private static IEnumerator _run;
    private static double _waitUntil;
    private static readonly List<EnemyController> Spawned = new();
    private static readonly List<Canvas> Hidden = new();
    private static Vector2 _aim;
    private static Camera _zoomed;
    private static float _baseFov;
    private static readonly List<Behaviour> Muted = new();

    private static SkillSlot[] _only;
    private static ClassType[] _onlyClasses;
    private static readonly FieldInfo GuideHolding = typeof(Wayfinder).GetField("_holding", BindingFlags.NonPublic | BindingFlags.Instance);

    public static bool Running => _run != null;
    public static string Status { get; private set; } = "대기";

    [MenuItem("BoneBreaker/스킬 미리보기 전부 자동 녹화")]
    public static void Begin() => Begin(null);

    [MenuItem("BoneBreaker/스킬 미리보기 패시브만 다시 녹화")]
    public static void BeginPassiveOnly() => Begin(new[] { SkillSlot.Passive });

    // 11/29 (송재현): 우클릭 표시(두 부채꼴을 한 도형으로)가 바뀌어 광전사 우클릭만 다시 찍는다
    [MenuItem("BoneBreaker/스킬 미리보기 광전사 우클릭만 다시 녹화")]
    public static void BeginBerserkerHeavyOnly() => Begin(new[] { SkillSlot.Heavy }, new[] { ClassType.Berserker });

    private static void Begin(SkillSlot[] only, ClassType[] classes = null)
    {
        if (_run != null)
        {
            return;
        }

        _only = only;
        _onlyClasses = classes;
        _run = Run();
        _waitUntil = 0;
        EditorApplication.update += Tick;
    }

    public static void Cancel()
    {
        Finish("멈췄어요.");
    }

    private static void Finish(string status)
    {
        SkillPreviewCapture.Stop();
        ReleaseInput();
        RestoreHud();
        Unzoom();
        _run = null;
        EditorApplication.update -= Tick;
        Status = status;
        if (EditorApplication.isPlaying)
        {
            EditorApplication.ExitPlaymode();
        }
    }

    private static void Tick()
    {
        if (_run == null)
        {
            return;
        }

        // 숨긴 레벨업 창 등이 게임을 멈추면 바로 푼다 (보이지 않는 창이 녹화를 멈춰 세우지 않게)
        if (EditorApplication.isPlaying && TimeControl.IsPaused)
        {
            TimeControl.Clear();
        }

        // 녹화 중 길잡이 길 안내를 막는다 (오래 머물러 '헤맨다'고 보고 빛이 나타나지 않게)
        if (EditorApplication.isPlaying && Wayfinder.Current != null)
        {
            GuideHolding?.SetValue(Wayfinder.Current, true);
        }

        // 녹화 중 늘 무적 (적이 때려도 쓰러지지 않게)
        if (EditorApplication.isPlaying && Party.HasPlayer && Party.Player.Object != null && Party.Player.Object.TryGetComponent(out Health health))
        {
            health.SetInvulnerable(1f);
        }

        if (EditorApplication.timeSinceStartup < _waitUntil)
        {
            return;
        }

        try
        {
            if (!_run.MoveNext())
            {
                Finish("다 찍었어요. 직업 선택 화면에서 스킬 아이콘에 마우스를 올려 보세요.");
            }
            else if (_run.Current is float seconds)
            {
                _waitUntil = EditorApplication.timeSinceStartup + seconds;
            }
        }
        catch (System.Exception e)
        {
            Debug.LogException(e);
            Finish("오류로 멈췄어요: " + e.Message);
        }
    }

    private static IEnumerator Run()
    {
        // 던전 씬에서 플레이한다 (지금 씬에 저장 안 한 변경이 있으면 멈춘다)
        if (!EditorApplication.isPlaying)
        {
            if (SceneManager.GetActiveScene().path != DungeonScene)
            {
                if (SceneManager.GetActiveScene().isDirty)
                {
                    Status = "지금 씬에 저장하지 않은 변경이 있어 멈췄어요. 저장한 뒤 다시 눌러 주세요.";
                    yield break;
                }

                EditorSceneManager.OpenScene(DungeonScene);
            }

            ClassSelection.Select((_onlyClasses ?? Classes)[0]);
            EditorApplication.EnterPlaymode();
        }

        Status = "플레이 모드 들어가는 중";
        double timeout = EditorApplication.timeSinceStartup + 60;
        while (!(EditorApplication.isPlaying && Party.HasPlayer))
        {
            if (EditorApplication.timeSinceStartup > timeout)
            {
                Status = "플레이어가 나오지 않아 멈췄어요.";
                yield break;
            }

            yield return 0.2f;
        }

        FocusGameView();
        foreach (ClassType type in _onlyClasses ?? Classes)
        {
            // 이 직업으로 다시 시작
            if (Party.Player.Class != type)
            {
                ClassSelection.Select(type);
                Object.FindFirstObjectByType<GameFlow>()?.Restart();
                yield return 1.5f;
                timeout = EditorApplication.timeSinceStartup + 40;
                while (!(Party.HasPlayer && Party.Player.Class == type))
                {
                    if (EditorApplication.timeSinceStartup > timeout)
                    {
                        Status = $"{SkillPreviewCapture.ClassName(type)}로 다시 시작하지 못했어요.";
                        yield break;
                    }

                    yield return 0.2f;
                }
            }

            Status = $"{SkillPreviewCapture.ClassName(type)} 준비 중";
            yield return 3f;   // 화면이 밝아지고 시작 연출이 끝나게
            UnlockSkills();
            HideHud();
            Zoom();
            MoveToOpenSpot();
            yield return 0.5f;
            FocusGameView();

            foreach (SkillSlot slot in _only ?? Slots)
            {
                Status = $"{SkillPreviewCapture.ClassName(type)} {UI_SkillSlot.KeyName(slot)} 찍는 중";
                KillSpawned();
                MoveToOpenSpot();   // 앞 스킬(회피·도약)로 벽 뒤에 들어갔을 수 있다
                yield return 0.8f;
                SpawnInFront(type);
                yield return 1.2f;
                HideHud();   // 그사이 새로 생긴 화면(안내 등)도 숨긴다
                Refill();
                Aim();
                SendInput(false, false);
                yield return 0.15f;

                if (!SkillPreviewCapture.Start(type, slot))
                {
                    yield break;
                }

                IEnumerator perform = Perform(slot, type);
                while (perform.MoveNext())
                {
                    yield return perform.Current;
                }
                SkillPreviewCapture.Stop();
                ReleaseInput();
                yield return 0.6f;
            }

            KillSpawned();
            RestoreHud();
            Unzoom();
        }

        // 마지막 파일을 가져올 때까지 기다린다
        timeout = EditorApplication.timeSinceStartup + 20;
        while (SkillPreviewCapture.HasPending && EditorApplication.timeSinceStartup < timeout)
        {
            yield return 0.3f;
        }
    }

    // 칸마다 키 입력: 평타·패시브는 누르고 있고, 나머지는 잠깐 누른다. 마우스는 늘 적 쪽
    private static IEnumerator Perform(SkillSlot slot, ClassType type)
    {
        if (slot == SkillSlot.Passive && type == ClassType.Mage)
        {
            IEnumerator orbs = PerformOrbSpend();
            while (orbs.MoveNext())
            {
                yield return orbs.Current;
            }

            yield break;
        }

        float elapsed = 0f;
        const float step = 0.1f;
        float press = slot switch
        {
            SkillSlot.Basic or SkillSlot.Passive => RecordSeconds,
            SkillSlot.Heavy => 0.6f,
            SkillSlot.Dodge => 0.12f,
            _ => 0.4f,
        };

        while (elapsed < RecordSeconds)
        {
            Refill();
            Aim();
            bool down = elapsed < press;
            switch (slot)
            {
                case SkillSlot.Basic:
                case SkillSlot.Passive:
                    SendInput(down, false);
                    break;
                case SkillSlot.Heavy:
                    SendInput(false, down);
                    break;
                default:
                    SendInput(false, false, down ? KeyFor(slot) : (Key?)null);
                    break;
            }

            yield return step;
            elapsed += step;
        }
    }

    // 메이지 패시브: Q → E → R을 차례로 써 마법 구슬이 하나씩 빠지는 모습 (구슬은 채우지 않는다)
    private static IEnumerator PerformOrbSpend()
    {
        (float at, Key key)[] casts = { (0.15f, Key.Q), (1.0f, Key.E), (1.85f, Key.R) };
        const float press = 0.3f;
        const float step = 0.05f;
        float elapsed = 0f;
        while (elapsed < RecordSeconds)
        {
            Aim();
            Key? down = null;
            foreach ((float at, Key key) in casts)
            {
                if (elapsed >= at && elapsed < at + press)
                {
                    down = key;
                }
            }

            SendInput(false, false, down);
            yield return step;
            elapsed += step;
        }
    }

    private static Key? KeyFor(SkillSlot slot)
    {
        return slot switch
        {
            SkillSlot.Dodge => Key.Space,
            SkillSlot.Q => Key.Q,
            SkillSlot.E => Key.E,
            SkillSlot.R => Key.R,
            _ => null,
        };
    }

    // ---------------------------------------------------------------- 입력 흉내

    private static void SendInput(bool left, bool right, Key? key = null)
    {
        if (Mouse.current != null)
        {
            var mouse = new MouseState { position = _aim };
            if (left)
            {
                mouse = mouse.WithButton(MouseButton.Left);
            }

            if (right)
            {
                mouse = mouse.WithButton(MouseButton.Right);
            }

            InputSystem.QueueStateEvent(Mouse.current, mouse);
        }

        if (Keyboard.current != null)
        {
            InputSystem.QueueStateEvent(Keyboard.current, key.HasValue ? new KeyboardState(key.Value) : new KeyboardState());
        }
    }

    private static void ReleaseInput()
    {
        if (EditorApplication.isPlaying)
        {
            SendInput(false, false);
        }
    }

    // 살아 있는 소환 적 가운데를 화면 좌표로
    private static void Aim()
    {
        Camera camera = Camera.main;
        if (camera == null)
        {
            return;
        }

        Vector3 sum = Vector3.zero;
        int count = 0;
        foreach (EnemyController enemy in Spawned)
        {
            if (enemy != null && enemy.isActiveAndEnabled)
            {
                sum += enemy.transform.position;
                count++;
            }
        }

        Vector3 target = count > 0 ? sum / count
            : Party.HasPlayer ? Party.Player.Object.transform.position + Party.Player.Object.transform.forward * 6f : Vector3.zero;
        Vector3 screen = camera.WorldToScreenPoint(target);
        _aim = new Vector2(screen.x, screen.y);
    }

    // ---------------------------------------------------------------- 무대

    private static void SpawnInFront(ClassType type)
    {
        EnemyPool pool = Object.FindFirstObjectByType<EnemyPool>();
        if (pool == null || !Party.HasPlayer)
        {
            return;
        }

        Transform player = Party.Player.Object.transform;
        float distance = type == ClassType.Berserker ? 4.5f : 7f;
        Vector3 forward = ScreenUp();
        if (forward.sqrMagnitude < 0.01f)
        {
            forward = Vector3.forward;
        }

        Vector3 right = Vector3.Cross(Vector3.up, forward);
        Vector3[] offsets = { Vector3.zero, right * 1.6f, -right * 1.6f, forward * 1.5f };
        foreach (Vector3 offset in offsets)
        {
            Vector3 point = player.position + forward * distance + offset;
            if (NavMesh.SamplePosition(point, out NavMeshHit hit, 2.5f, NavMesh.AllAreas))
            {
                EnemyController enemy = pool.Spawn(EnemyType.Minion, hit.position, Quaternion.LookRotation(-forward));
                if (enemy != null)
                {
                    Spawned.Add(enemy);
                }
            }
        }
    }

    // 화면 위쪽 방향 (바닥 기준). 적을 이쪽에 두면 캐릭터 앞(화면 위)에 보인다
    private static Vector3 ScreenUp()
    {
        Camera camera = Camera.main;
        Vector3 up = camera != null ? Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up) : Vector3.forward;
        return up.sqrMagnitude > 0.01f ? up.normalized : Vector3.forward;
    }

    // 카메라에서 캐릭터와 그 앞(적 자리)이 벽에 가리지 않는 빈자리로 옮긴다 (시작 방 배치는 판마다 달라 벽 뒤에 설 때가 있다)
    private static void MoveToOpenSpot()
    {
        Camera camera = Camera.main;
        if (camera == null || !Party.HasPlayer)
        {
            return;
        }

        int walls = LayerMask.GetMask("Default", "Environment");   // 아직 Default인 벽 프리팹이 있다
        Transform player = Party.Player.Object.transform;
        Vector3 origin = player.position;
        Vector3 up = ScreenUp();
        Vector3 cameraOffset = camera.transform.position - origin;
        for (int i = 0; i < 60; i++)
        {
            Vector2 random = i == 0 ? Vector2.zero : Random.insideUnitCircle * Mathf.Lerp(3f, 25f, i / 60f);
            if (!NavMesh.SamplePosition(origin + new Vector3(random.x, 0f, random.y), out NavMeshHit hit, 2f, NavMesh.AllAreas))
            {
                continue;
            }

            Vector3 eye = hit.position + cameraOffset;   // 옮긴 뒤 카메라가 설 자리 (따라오는 카메라)
            bool clear = true;
            foreach (Vector3 spot in new[] { hit.position, hit.position + up * 3f, hit.position + up * 6f })
            {
                Vector3 target = spot + Vector3.up * 1f;
                if (Physics.Linecast(eye, target, walls, QueryTriggerInteraction.Ignore)
                    || !NavMesh.SamplePosition(spot, out _, 1.5f, NavMesh.AllAreas))
                {
                    clear = false;
                    break;
                }
            }

            if (!clear)
            {
                continue;
            }

            if (player.TryGetComponent(out Rigidbody body))
            {
                body.position = hit.position;
                body.linearVelocity = Vector3.zero;
            }

            if (player.TryGetComponent(out NavMeshAgent agent) && agent.enabled)
            {
                agent.Warp(hit.position);
            }

            player.position = hit.position;
            return;
        }
    }

    // 처치하지 않고 풀로 되돌린다 (경험치 뼛조각이 떨어져 레벨업 창이 뜨지 않게)
    private static void KillSpawned()
    {
        Object.FindFirstObjectByType<EnemyPool>()?.DespawnAll();
        Spawned.Clear();
    }

    // 이번 플레이에서만 Q·E·R 해금 규칙을 끈다 (규칙이 없으면 모두 열린다)
    private static void UnlockSkills()
    {
        if (!Party.HasPlayer || !Party.Player.Object.TryGetComponent(out SkillBook book))
        {
            return;
        }

        FieldInfo rules = typeof(SkillBook).GetField("_rules", BindingFlags.NonPublic | BindingFlags.Instance);
        rules?.SetValue(book, null);
    }

    // 스킬 자원(분노·기력·마나)과 마법 구슬을 가득 채운다 (처음엔 비어 있어 Q·E·R이 나가지 않는다)
    private static void Refill()
    {
        if (!Party.HasPlayer)
        {
            return;
        }

        GameObject player = Party.Player.Object;
        if (player.TryGetComponent(out ClassResource resource))
        {
            resource.Restore(resource.Max);
        }

        if (player.TryGetComponent(out MageOrbMana orbs))
        {
            orbs.Refill();
            orbs.RestoreMana(orbs.MaxMana);
        }
    }

    // 카메라를 당겨 캐릭터·스킬이 크게 보이게 한다 (화각만 줄인다, 끝나면 되돌린다)
    private static void Zoom()
    {
        Unzoom();
        _zoomed = Camera.main;
        if (_zoomed != null)
        {
            _baseFov = _zoomed.fieldOfView;
            _zoomed.fieldOfView = _baseFov * ZoomScale;
        }
    }

    private static void Unzoom()
    {
        if (_zoomed != null)
        {
            _zoomed.fieldOfView = _baseFov;
        }

        _zoomed = null;
    }

    // 화면 위 UI(HUD·안내)를 숨겨 게임 화면만 찍는다
    private static void HideHud()
    {
        foreach (Canvas canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        {
            // 화면 위 UI만 (게임 화면을 그리는 카메라 캔버스는 두어야 화면이 까맣게 되지 않는다)
            if (canvas.enabled && canvas.isRootCanvas && canvas.renderMode == RenderMode.ScreenSpaceOverlay)
            {
                canvas.enabled = false;
                Hidden.Add(canvas);
            }
        }

        // 튜토리얼 안내를 멈추고 떠 있던 카드·길잡이 말풍선을 닫는다 (길잡이는 던전 루트에 붙어 있어 오브젝트는 끄지 않는다)
        FieldInfo cardField = typeof(UI_Tutorial).GetField("_card", BindingFlags.NonPublic | BindingFlags.Instance);
        foreach (UI_Tutorial tutorial in Object.FindObjectsByType<UI_Tutorial>(FindObjectsSortMode.None))
        {
            object card = cardField?.GetValue(tutorial);
            card?.GetType().GetMethod("Close", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, System.Type.EmptyTypes, null)?.Invoke(card, null);
            if (tutorial.enabled)
            {
                tutorial.enabled = false;
                Muted.Add(tutorial);
            }
        }

        Wayfinder.Current?.EndNarration();
    }

    private static void RestoreHud()
    {
        foreach (Canvas canvas in Hidden)
        {
            if (canvas != null)
            {
                canvas.enabled = true;
            }
        }

        Hidden.Clear();
        foreach (Behaviour behaviour in Muted)
        {
            if (behaviour != null)
            {
                behaviour.enabled = true;
            }
        }

        Muted.Clear();
    }

    // 입력은 Game 창에 초점이 있을 때만 들어간다
    private static void FocusGameView()
    {
        System.Type gameView = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
        if (gameView != null)
        {
            EditorWindow.GetWindow(gameView, false, null, true);
        }
    }
}
