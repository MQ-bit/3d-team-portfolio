using System.Collections;
using System.Collections.Generic;
using BoneBreaker;
using BoneBreaker.Generation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

/// <summary>
/// 테스트 전용: 피격·사망·부활 모션을 키로 바로 확인하게 하는 도구. 테스트 씬(Test_PlayerReaction)에 하나 둔다.
/// H 피격 / J 연속 피격(0.15초 간격 3번, 연속 피격 간격 제한 확인) / K 사망 / L 쓰러진 캐릭터 전원 부활 / Shift+T 슬로모션.
/// N 넘어짐, B 붙잡힘: 누를 때마다 켜고 끈다(켜면 쓰러져 누워 있고, 끄면 일어난다). 둘 다 꺼져야 일어난다.
/// 붙잡힘 중에는 조종 중인 캐릭터가 Space를 연타해(횟수는 화면에 표시) 스스로 풀 수 있다. 넘어짐은 N을 다시 눌러야 풀린다.
/// V: 동료 전원을 붙잡힘으로 만들고 구출 지점을 만든다. 조종 캐릭터가 가까이(2m) 가서 F를 누르면 발차기로 구출된다 (한 번 더 V로 모두 푼다).
/// 동료(AI 조종)를 붙잡으면 화면 아래 "구출 대상"에 올라온다. 가까이 있는 상호작용 대상은 "상호작용" 줄에 나온다 (둘 다 UI 연결점 값).
/// 대상은 지금 조종 중인 캐릭터다. T로 전환해 직업별로 확인한다. 화면에는 캐릭터마다 체력과 FullBody 레이어 상태를 보여 준다.
/// X, Z: 진짜 Brute를 소환한다(에디터 전용). X는 동료를 조종 캐릭터 양옆에, Z는 Brute 쪽 일직선에 세운다. 돌진해 넘어뜨리고 민다. 한 번 더 누르면 지운다.
/// Y, U: 광전사 특성 확인(훈련 표적 세우기, 특성 4개 켜기). TraitTestOverlay가 같이 붙는다.
/// 에디터에서는 경험치·레벨 업 버튼으로 레벨 해금(Q·E·R)과 특성 포인트를 시험할 수 있다 (11/26 뼈 지갑 → 경험치).
/// 정식 씬에는 두지 않는다.
/// </summary>
public class ReactionTestOverlay : MonoBehaviour
{
    // 확인용 피해량 (테스트 도구 값이라 게임 수치가 아니다)
    [SerializeField, Min(1f)] private float _hitDamage = 10f;
    [SerializeField, Min(0.01f)] private float _slowScale = 0.3f;
    [SerializeField] private bool _showHudRings;

    private static readonly string[] StateNames =
    {
        "Empty", "HitA", "HitB", "Death", "DeathPose", "Revive", "KnockdownFall", "KnockdownLie", "KnockdownGetUp"
    };
    private static readonly Dictionary<int, string> StateByHash = BuildStateTable();

    // 밀림 시험(P) 값: Brute 돌진 밀림 가안(2.5m, 0.3초)과 같게 하고, 동료를 앞에 몸이 닿을 간격으로 세운다 (테스트 도구 값)
    private const float PushDistance = 2.5f;
    private const float PushSeconds = 0.3f;
    private const float PushFirstGap = 1.6f;
    private const float PushGap = 0.8f;

    // Brute 소환(X) 값 (테스트 도구 값): 조종 캐릭터에서 이만큼 떨어진 길 위에 소환한다
    private const float BruteSpawnDistance = 10f;
    private const float BruteLineFirstGap = 2.5f;
    private const float BruteSideGap = 1.5f;

    private readonly List<GameObject> _brutes = new List<GameObject>();
    private readonly HashSet<IStatusReceiver> _watched = new HashSet<IStatusReceiver>();
    private readonly Dictionary<GameObject, Vector3> _bruteStart = new Dictionary<GameObject, Vector3>();
    private string _bruteText = "없음 (X: 진짜 Brute 소환)";
    private float _bruteCaptureAt = -1f;

    private const float PushSideGap = 1.2f;
    private const float PushKnockdownSeconds = 2f;
    private const float PushCaptureSeconds = 0.8f;

    private readonly Dictionary<GameObject, Vector3> _pushStart = new Dictionary<GameObject, Vector3>();
    private string _pushText;
    private float _pushCaptureAt = -1f;
    private bool _slow;
    private UI_CharacterBook _characterBook;

    private static Dictionary<int, string> BuildStateTable()
    {
        var table = new Dictionary<int, string>();
        foreach (string name in StateNames)
        {
            table[Animator.StringToHash("FullBody." + name)] = name;
        }

        return table;
    }

#if UNITY_EDITOR
    // 광전사 특성 확인 도구(Y 표적, U 특성)를 같이 붙인다: 씬을 고치지 않고 이 오버레이가 있는 씬에서만 나온다
    private void Awake()
    {
        if (!TryGetComponent(out TraitTestOverlay _))
            gameObject.AddComponent<TraitTestOverlay>();
    }
#endif

    private void Start()
    {
        _characterBook = FindFirstObjectByType<UI_CharacterBook>();
        if (_showHudRings && FindFirstObjectByType<BoneCounter>() == null)
        {
            gameObject.AddComponent<BoneCounter>();
        }
    }

    private void OnDisable()
    {
        Time.timeScale = 1f;
    }

#if UNITY_EDITOR
    private const string ExperiencePath = "Assets/06.ScriptableObjects/Flow/ExperienceData.asset";
    private const string LevelTablePath = "Assets/06.ScriptableObjects/Rules/LevelTable.asset";
    private const string UpgradePath = "Assets/06.ScriptableObjects/Flow/HeroUpgradeData.asset";
    private const int TestExpStep = 20;
    private bool _walletInitialized;

    // 시험 씬에는 레벨이 없다. 조종 중인 몸에 레벨과 능력치 강화를 붙이고(PlayerSpawner와 같은 방식) 파티에 다시 등록한다.
    // 11/26: 뼈 지갑 → 경험치. Q·E·R은 레벨이 오르면 열린다 (아래 경험치·레벨업 버튼으로 시험)
    private void InitializeTestWallet()
    {
        PartyMember player = Party.Player;
        GameObject body = player.Object;
        if (!body.TryGetComponent(out PlayerLeveling leveling))
        {
            ExperienceData experience = UnityEditor.AssetDatabase.LoadAssetAtPath<ExperienceData>(ExperiencePath);
            LevelTableData table = UnityEditor.AssetDatabase.LoadAssetAtPath<LevelTableData>(LevelTablePath);
            if (experience == null)
            {
                Debug.LogWarning($"[ReactionTestOverlay] {ExperiencePath}를 찾지 못해 레벨을 붙이지 못했습니다.", this);
                return;
            }

            leveling = body.AddComponent<PlayerLeveling>();
            leveling.Init(experience, table);
            Party.Register(new PartyMember(body, player.Class, true, player.Health, player.Status, leveling));
        }

        // 던전은 Run 프리팹에 경험치 바가 있다. 테스트 씬에는 없으니 레벨을 붙일 때 같이 만들어 화면에서 확인할 수 있게 한다
        if (FindFirstObjectByType<ExpBarOverlay>() == null)
        {
            new GameObject(nameof(ExpBarOverlay)).AddComponent<ExpBarOverlay>();
        }

        if (!body.TryGetComponent(out HeroUpgrades upgrades))
        {
            upgrades = body.AddComponent<HeroUpgrades>();
            upgrades.Init(UnityEditor.AssetDatabase.LoadAssetAtPath<HeroUpgradeData>(UpgradePath));
        }

        if (!leveling.TryGetComponent<UI_LevelUpReward>(out _))
        {
            leveling.gameObject.AddComponent<UI_LevelUpReward>();
        }
    }
#endif

    private void Update()
    {
#if UNITY_EDITOR
        if (!_walletInitialized && Party.HasPlayer && Party.Player.Object != null)
        {
            _walletInitialized = true;
            InitializeTestWallet();
        }
#endif

        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
        {
            return;
        }

        if (keyboard.hKey.wasPressedThisFrame)
        {
            Hit(PartyControl.Controlled);
        }

        if (keyboard.jKey.wasPressedThisFrame)
        {
            StartCoroutine(HitBurst(PartyControl.Controlled));
        }

        if (keyboard.kKey.wasPressedThisFrame)
        {
            Kill(PartyControl.Controlled);
        }

        if (keyboard.lKey.wasPressedThisFrame)
        {
            ReviveAll();
        }

        if (keyboard.nKey.wasPressedThisFrame)
        {
            ToggleStatus(PartyControl.Controlled, StatusType.Knockdown);
        }

        if (keyboard.bKey.wasPressedThisFrame)
        {
            ToggleStatus(PartyControl.Controlled, StatusType.Grabbed);
        }

        if (keyboard.vKey.wasPressedThisFrame)
        {
            ToggleCompanionGrab();
        }

        if (keyboard.pKey.wasPressedThisFrame)
        {
            PushDemo(PartyControl.Controlled, false);
        }

        if (keyboard.oKey.wasPressedThisFrame)
        {
            PushDemo(PartyControl.Controlled, true);
        }

        if (keyboard.xKey.wasPressedThisFrame)
        {
            ToggleBrute(PartyControl.Controlled, false);
        }

        if (keyboard.zKey.wasPressedThisFrame)
        {
            ToggleBrute(PartyControl.Controlled, true);
        }

        if (_bruteCaptureAt > 0f && Time.time >= _bruteCaptureAt)
        {
            CaptureBrute();
        }

        // AI 동료가 밀린 뒤 걸어서 거리가 섞이지 않게, 밀림이 끝날 즈음의 값으로 고정한다
        if (_pushCaptureAt > 0f && Time.time >= _pushCaptureAt)
        {
            _pushText = PushText();
            _pushCaptureAt = -1f;
            foreach (GameObject character in _pushStart.Keys)
            {
                if (character != null && character.TryGetComponent(out PlayerMovement frozen))
                {
                    frozen.ClearSpeedScale(this);
                }
            }
        }

        if (keyboard.tKey.wasPressedThisFrame && (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed))
        {
            _slow = !_slow;
            Time.timeScale = _slow ? _slowScale : 1f;
        }

#if UNITY_EDITOR
        // UI 확인 키는 숫자 키에 차례로 단다 (이 씬에서 숫자 키는 비어 있다). 1 탈출 카운트다운, 2 남은 10초 직전으로, 3 습격 배너 다음 단계, 4 전체 지도, 5 [F] 상호작용 안내, 6 결과 화면(게임 오버), 7 결과 화면(탈출 성공), 8 브루트 더미(적 체력 바), 9 습격 적 한 마리 처치(진행 막대)
        if (keyboard.digit3Key.wasPressedThisFrame)
        {
            StepTestRaid();
        }

        if (keyboard.digit1Key.wasPressedThisFrame)
        {
            StartTestHoldout();
        }

        if (keyboard.digit2Key.wasPressedThisFrame && _testHoldout != null && _testHoldout.IsHolding)
        {
            SetTestHoldoutRemaining(TestHoldoutLastSeconds);
        }

        if (keyboard.digit4Key.wasPressedThisFrame)
        {
            OpenTestFullMap();
        }

        if (keyboard.digit5Key.wasPressedThisFrame)
        {
            StepTestInteraction();
        }

        if (keyboard.digit6Key.wasPressedThisFrame)
        {
            ToggleTestResult(false);
        }

        if (keyboard.digit7Key.wasPressedThisFrame)
        {
            ToggleTestResult(true);
        }

        if (keyboard.digit8Key.wasPressedThisFrame)
        {
            ToggleTestDummy();
        }

        if (keyboard.digit9Key.wasPressedThisFrame)
        {
            KillTestRaidEnemy();
        }

        ReviveTestDummy();
#endif
    }

    private void Hit(GameObject target)
    {
        if (target == null || !target.TryGetComponent(out Health health))
        {
            return;
        }

        var info = new DamageInfo(_hitDamage, null, Team.Enemy, target.transform.position, DamageKind.Basic,
                                  SkillSlot.None, AttackIds.Next(), AttackIds.Next());
        health.TakeDamage(info);
    }

    private IEnumerator HitBurst(GameObject target)
    {
        for (int i = 0; i < 3; i++)
        {
            Hit(target);
            yield return new WaitForSeconds(0.15f);
        }
    }

    // Brute 돌진에 맞은 것과 같은 조건으로 시험한다: 조종 캐릭터에 넘어짐(2초)을 걸고 앞으로 민다 (넘어진 채 밀릴 때만 아군이 같이 밀린다).
    // sideways가 false면 동료를 앞에 일직선으로 세워 부딪힘(연쇄)을, true면 좌우 곁에 세워 주변 밀림(바깥쪽으로)을 본다.
    // 화면 아래 "밀림 이동거리" 줄이 캐릭터마다 시작 위치에서 얼마나 움직였는지 보여 준다 (0.8초 뒤 그 값으로 고정된다)
    private void PushDemo(GameObject player, bool sideways)
    {
        if (player == null || !player.TryGetComponent(out PlayerMovement movement))
        {
            return;
        }

        Vector3 forward = player.transform.forward;
        forward.y = 0f;
        forward.Normalize();
        var right = Vector3.Cross(Vector3.up, forward);

        int index = 0;
        foreach (PartyMember member in Party.Members)
        {
            if (member.IsPlayer || member.Object == null)
            {
                continue;
            }

            Vector3 position = sideways
                ? player.transform.position + right * (index % 2 == 0 ? PushSideGap : -PushSideGap)
                : player.transform.position + forward * (PushFirstGap + PushGap * index);
            if (member.Object.TryGetComponent(out Rigidbody body))
            {
                body.position = position;
                body.linearVelocity = Vector3.zero;
            }

            member.Object.transform.position = position;
            // 밀림이 측정되는 동안 AI 동료가 걸어서 거리가 섞이지 않게 걷기만 막는다 (밀림은 입력과 무관하게 움직인다)
            if (member.Object.TryGetComponent(out PlayerMovement allyMovement))
            {
                allyMovement.SetSpeedScale(this, 0f);
            }

            index++;
        }

        _pushStart.Clear();
        foreach (PartyMember member in Party.Members)
        {
            if (member.Object != null)
            {
                _pushStart[member.Object] = member.Object.transform.position;
            }
        }

        // 돌진은 넘어짐을 건 직후 같은 프레임에 민다
        if (player.TryGetComponent(out IStatusReceiver victimStatus))
        {
            victimStatus.Apply(new StatusEffect(StatusType.Knockdown, PushKnockdownSeconds, 0f, null));
        }

        _pushText = null;
        _pushCaptureAt = Time.time + PushCaptureSeconds;
        ((IDisplaceable)movement).Displace(forward, PushDistance, PushSeconds);
    }

    // 진짜 Brute를 소환한다. EnemyPool이 적을 꺼낼 때와 같게 프리팹을 만들고 OnSpawned를 부른다(풀이 없으면 죽을 때 그냥 꺼진다).
    // 조종 캐릭터에서 BruteSpawnDistance만큼 떨어진 길 위(NavMesh), 시야가 트인 방향을 골라 둔다. 이미 있으면 지운다.
    // 넘어짐이 걸리면 그 순간의 파티 위치를 적어 두고 0.8초 뒤 얼마나 밀렸는지 "Brute 돌진" 줄에 보여 준다
    private void ToggleBrute(GameObject player, bool inLine)
    {
#if UNITY_EDITOR
        if (_brutes.Count > 0)
        {
            foreach (GameObject brute in _brutes)
            {
                if (brute != null)
                {
                    Destroy(brute);
                }
            }

            _brutes.Clear();
            SetPartyWalking(true);
            return;
        }

        GameObject prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/03.Prefabs/Enemy/Brute.prefab");
        if (prefab == null || player == null || !FindBruteSpawn(player.transform.position, out Vector3 spawn))
        {
            _bruteText = "소환할 수 있는 자리를 못 찾음 (NavMesh 확인)";
            return;
        }

        // inLine이면 동료를 Brute와 조종 캐릭터 사이 일직선에 세운다(맨 앞 동료가 맞고 뒤 동료·조종 캐릭터가 연쇄로 부딪힌다).
        // 아니면 조종 캐릭터 양옆에 세운다(조종 캐릭터가 맞고 곁의 동료는 주변 규칙으로 같이 쓰러진다).
        // Brute가 오는 동안 AI 동료가 걸어서 자리를 벗어나지 않게 걷기를 막아 둔다 (끄기/맞은 뒤에 푼다)
        Vector3 toSpawn = Vector3.ProjectOnPlane(spawn - player.transform.position, Vector3.up).normalized;
        var sideways = Vector3.Cross(Vector3.up, toSpawn);
        int index = 0;
        foreach (PartyMember member in Party.Members)
        {
            if (member.IsPlayer || member.Object == null)
            {
                continue;
            }

            Vector3 position = inLine
                ? player.transform.position + toSpawn * (BruteLineFirstGap + PushGap * index)
                : player.transform.position + sideways * (index % 2 == 0 ? BruteSideGap : -BruteSideGap);
            if (member.Object.TryGetComponent(out Rigidbody body))
            {
                body.position = position;
                body.linearVelocity = Vector3.zero;
            }

            member.Object.transform.position = position;
            index++;
        }

        SetPartyWalking(false);

        var look = Quaternion.LookRotation(Vector3.ProjectOnPlane(player.transform.position - spawn, Vector3.up));
        GameObject instance = Instantiate(prefab, spawn, look);
        if (instance.TryGetComponent(out BoneBreaker.Enemy.EnemyController enemy))
        {
            enemy.OnSpawned(spawn, 1f);
        }

        _brutes.Add(instance);
        WatchKnockdowns();
        _bruteText = inLine ? "소환됨 (동료를 일직선에 세움): 돌진이 맞으면 밀림이 여기에 나온다" : "소환됨 (동료를 양옆에 세움): 돌진이 맞으면 밀림이 여기에 나온다";
#endif
    }

    // 파티원의 걷기를 막거나 푼다 (밀림·넘어짐은 걷기와 무관하게 움직인다)
    private void SetPartyWalking(bool walking)
    {
        foreach (PartyMember member in Party.Members)
        {
            if (member.Object == null || !member.Object.TryGetComponent(out PlayerMovement movement))
            {
                continue;
            }

            if (walking)
            {
                movement.ClearSpeedScale(this);
            }
            else if (!member.IsPlayer)
            {
                movement.SetSpeedScale(this, 0f);
            }
        }
    }

    private static bool FindBruteSpawn(Vector3 center, out Vector3 spawn)
    {
        for (int i = 0; i < 16; i++)
        {
            Vector3 candidate = center + Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward * BruteSpawnDistance;
            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 2f, NavMesh.AllAreas)
                && !Physics.Linecast(center + Vector3.up, hit.position + Vector3.up, GameLayers.TerrainMask, QueryTriggerInteraction.Ignore))
            {
                spawn = hit.position;
                return true;
            }
        }

        spawn = default;
        return false;
    }

    // 파티원이 넘어짐에 걸리는 순간(Brute 돌진을 맞은 순간)을 본다. 한 번만 구독한다
    private void WatchKnockdowns()
    {
        foreach (PartyMember member in Party.Members)
        {
            if (member.Status != null && _watched.Add(member.Status))
            {
                member.Status.StatusChanged += OnPartyStatusChanged;
            }
        }
    }

    private void OnDestroy()
    {
        foreach (IStatusReceiver status in _watched)
        {
            status.StatusChanged -= OnPartyStatusChanged;
        }
    }

    private void OnPartyStatusChanged(StatusType type, bool isOn)
    {
        if (type != StatusType.Knockdown || !isOn || _bruteCaptureAt > 0f)
        {
            return;
        }

        // 맞은 순간의 파티 위치. 이 시험 동안만 AI 동료의 걷기를 막아 밀린 거리만 보이게 한다 (밀림은 걷기와 무관하게 움직인다)
        _bruteStart.Clear();
        foreach (PartyMember member in Party.Members)
        {
            if (member.Object == null)
            {
                continue;
            }

            _bruteStart[member.Object] = member.Object.transform.position;
            if (member.Object.TryGetComponent(out PlayerMovement movement))
            {
                movement.SetSpeedScale(this, 0f);
            }
        }

        _bruteCaptureAt = Time.time + PushCaptureSeconds;
    }

    private void CaptureBrute()
    {
        var text = new System.Text.StringBuilder();
        foreach (KeyValuePair<GameObject, Vector3> start in _bruteStart)
        {
            if (start.Key == null)
            {
                continue;
            }

            text.Append($"{start.Key.name} {Vector3.Distance(start.Key.transform.position, start.Value):F2}m  ");
            if (start.Key.TryGetComponent(out PlayerMovement movement))
            {
                movement.ClearSpeedScale(this);
            }
        }

        _bruteText = "맞은 뒤 0.8초 이동거리: " + text;
        _bruteCaptureAt = -1f;
    }

    private string PushText()
    {
        if (_pushText != null)
        {
            return _pushText;
        }

        if (_pushStart.Count == 0)
        {
            return "없음 (P: 동료를 앞에 세우고 밀기, O: 동료를 양옆에 세우고 밀기 — 조종 캐릭터는 넘어진 채 밀린다)";
        }

        var text = new System.Text.StringBuilder();
        foreach (KeyValuePair<GameObject, Vector3> start in _pushStart)
        {
            if (start.Key != null)
            {
                text.Append($"{start.Key.name} {Vector3.Distance(start.Key.transform.position, start.Value):F2}m  ");
            }
        }

        return text.ToString();
    }

    // 동료(조종 중이 아닌 파티원)를 붙잡힘으로 만들고, 진짜 Rogue가 붙잡을 때와 같이 구출 지점(RescuePoint)을 만든다.
    // 조종 중인 캐릭터가 가까이 가서 F를 누르면 발차기 구출이 된다. 한 번 더 누르면 모두 푼다
    private static void ToggleCompanionGrab()
    {
        foreach (PartyMember member in Party.Members)
        {
            if (member.IsPlayer || member.Object == null || member.Status == null)
            {
                continue;
            }

            if (member.Status.Has(StatusType.Grabbed))
            {
                member.Status.Remove(StatusType.Grabbed);
                continue;
            }

            member.Status.Apply(new StatusEffect(StatusType.Grabbed, 0f, 0f, null));
            AnimationClip kickClip = null;
            float kickImpact = 0f;
#if UNITY_EDITOR
            // 구출 발차기 클립은 Rogue 프리팹의 RogueBehaviour에 연결되어 있다 (이 도구는 에디터 테스트 전용이다)
            GameObject rogue = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/03.Prefabs/Enemy/Rogue.prefab");
            if (rogue != null && rogue.TryGetComponent(out BoneBreaker.Enemy.RogueBehaviour behaviour))
            {
                kickClip = behaviour.RescueKickClip;
                kickImpact = behaviour.RescueKickImpact;
            }
#endif
            BoneBreaker.Enemy.RescuePoint.Watch(member, kickClip, kickImpact);
        }
    }

    // 지속시간 0 = 풀 때까지 유지. 건 쪽(Source)이 없어서 자동으로 풀리지 않는다
    private static void ToggleStatus(GameObject target, StatusType type)
    {
        if (target == null || !target.TryGetComponent(out IStatusReceiver status))
        {
            return;
        }

        if (status.Has(type))
        {
            status.Remove(type);
        }
        else
        {
            status.Apply(new StatusEffect(type, 0f, 0f, null));
        }
    }

    private static void Kill(GameObject target)
    {
        if (target != null && target.TryGetComponent(out Health health))
        {
            health.Kill();
        }
    }

    private static void ReviveAll()
    {
        foreach (CharacterControl character in CharacterControl.All)
        {
            if (character.TryGetComponent(out Health health) && !health.IsAlive)
            {
                health.Revive(1f);
            }
        }
    }

    private void OnGUI()
    {
        if ((_characterBook != null && _characterBook.IsOpen) || UI_LevelUpReward.IsVisible)
        {
            return;
        }

        GUI.skin.label.fontSize = 18;
        GUI.skin.label.fontStyle = FontStyle.Bold;

        GameObject controlled = PartyControl.Controlled;
        GUI.Label(new Rect(10, 150, 1400, 26),
            $"모션 확인 — 대상: {(controlled != null ? controlled.name : "없음")}   (T 캐릭터 전환 / H 피격 / J 연속 피격 / K 사망 / L 부활 / N 넘어짐 / B 붙잡힘(Space 연타로 풀기) / V 동료 붙잡기(가까이 가서 F로 구출) / P 돌진 맞고 밀림(동료 앞에: 연쇄) / O 돌진 맞고 밀림(동료 양옆: 주변) / X 진짜 Brute 소환(동료 양옆) / Z 진짜 Brute 소환(동료 일직선) / Shift+T 슬로모션{(_slow ? " ON" : "")})");

        float y = 178f;
        foreach (CharacterControl character in CharacterControl.All)
        {
            string hp = "-";
            if (character.TryGetComponent(out Health health))
            {
                hp = $"{health.Current:F0}/{health.Max:F0}{(health.IsAlive ? string.Empty : " (쓰러짐)")}";
            }

            GUI.Label(new Rect(10, y, 1400, 26),
                $"{character.name,-12} {(character.Mode == ControlMode.Player ? "PLAYER" : "AI    ")}  체력 {hp}  FullBody: {CurrentState(character)}{MashText(character)}");
            y += 26f;
        }

        // UI 담당이 읽는 연결점 값을 그대로 보여 준다 (구출 대상 목록, 상호작용 대상)
        GUI.Label(new Rect(10, y, 1400, 26), $"구출 대상 {RescueTargets.All.Count}: {RescueText()}");
        GUI.Label(new Rect(10, y + 26f, 1400, 26), $"상호작용: {InteractText(controlled)}");
        GUI.Label(new Rect(10, y + 52f, 1400, 26), $"밀림 이동거리: {PushText()}");
        GUI.Label(new Rect(10, y + 78f, 1400, 26), $"Brute 돌진: {_bruteText}");
        DrawSkillHudTest(controlled, y + 108f);
#if UNITY_EDITOR
        if (Party.HasPlayer && Party.Player.Leveling is PlayerLeveling leveling)
        {
            float row = y + 164f;
            GUI.Label(new Rect(10f, row, 265f, 26f), $"Lv. {leveling.Level}  ·  경험치 {leveling.Exp}/{leveling.ExpToNext}  ·  특성 {leveling.TraitPoints}P");
            if (GUI.Button(new Rect(280f, row, 100f, 26f), $"경험치 +{TestExpStep}"))
            {
                leveling.AddExp(TestExpStep);
            }

            if (GUI.Button(new Rect(388f, row, 100f, 26f), "레벨 업"))
            {
                leveling.AddExpToNextLevel();
            }
        }

        // 경험치 줄 오른쪽 빈자리 (아래쪽은 다른 테스트 오버레이 글자와 겹친다)
        DrawEscapeCountdownTest(y + 164f);
#endif
        if (_characterBook != null && controlled != null
            && GUI.Button(new Rect(782f, y + 108f, 156f, 26f), "캐릭터 책 (Tab)"))
        {
            _characterBook.RequestOpen();
        }

        // 체력 회복 연출(구슬 % 글자, 링 금빛) 확인용: 실제 Heal로 최대 체력의 20%를 채운다
        const float testHealRatio = 0.2f;
        if (controlled != null && controlled.TryGetComponent(out Health healTarget)
            && GUI.Button(new Rect(946f, y + 108f, 110f, 26f), "체력 +20%"))
        {
            healTarget.Heal(healTarget.Max * testHealRatio);
        }
    }

#if UNITY_EDITOR
    // 탈출 카운트다운 UI(EscapeHoldout) 확인용. 실제 카운트다운은 레버를 처음 당길 때 한 번만 시작하므로, 누를 때마다 새 확인용 오브젝트로 다시 띄운다
    private EscapeHoldout _testHoldout;
    private const float TestHoldoutLastSeconds = 11.5f;  // "남은 10초 직전으로": 마지막 10초에 가운데로 돌아오는 연출부터 열림까지 본다

    private void DrawEscapeCountdownTest(float row)
    {
        if (GUI.Button(new Rect(800f, row, 170f, 26f), "1 탈출 카운트다운"))
        {
            StartTestHoldout();
        }

        if (_testHoldout != null && _testHoldout.IsHolding && GUI.Button(new Rect(978f, row, 150f, 26f), "2 남은 10초 직전"))
        {
            SetTestHoldoutRemaining(TestHoldoutLastSeconds);
        }

        string raidLabel = _testRaidWave < TestRaidWaves ? $"3 습격 배너 ({_testRaidWave + 1}/{TestRaidWaves})" : "3 습격 끝 (막대 숨김)";
        if (GUI.Button(new Rect(1136f, row, 170f, 26f), raidLabel))
        {
            StepTestRaid();
        }

        if (GUI.Button(new Rect(1314f, row, 150f, 26f), "4 전체 지도 (M)"))
        {
            OpenTestFullMap();
        }

        string interactLabel = _testInteract == null ? "5 [F] 안내 (누르기)" : _testInteractHold ? "5 [F] 안내 끄기" : "5 [F] 안내 (길게)";
        if (GUI.Button(new Rect(1472f, row, 170f, 26f), interactLabel))
        {
            StepTestInteraction();
        }

        if (GUI.Button(new Rect(1650f, row, 120f, 26f), _testResult != null ? "6·7 결과 닫기" : "6 게임 오버"))
        {
            ToggleTestResult(false);
        }

        if (_testResult == null && GUI.Button(new Rect(1778f, row, 120f, 26f), "7 탈출 성공"))
        {
            ToggleTestResult(true);
        }

        string killLabel = _testRaidWave == 0 ? "9 습격 시작 (처치로 채우기)" : $"9 습격 적 처치 ({_testRaidKills}/{TestRaidKillsPerWave})";
        if (GUI.Button(new Rect(1136f, row + 32f, 220f, 26f), killLabel))
        {
            KillTestRaidEnemy();
        }

        if (GUI.Button(new Rect(1650f, row + 32f, 248f, 26f), _testDummy != null ? "8 브루트 더미 치우기" : "8 브루트 더미 (적 체력 바)"))
        {
            ToggleTestDummy();
        }
    }

    // 적 체력 바(UI_TargetBar) 확인용 브루트 더미: 진짜 Brute 프리팹을 조종 캐릭터 앞에 세우고 AI·이동을 꺼서 가만히 맞게 한다.
    // 쓰러지면 잠시 뒤 다시 살아나 피해 잔상·처치 조각 연출을 계속 볼 수 있다. 다시 누르면 치운다
    private const float TestDummyDistance = 3.5f;
    private const float TestDummyReviveSeconds = 1.4f;
    private GameObject _testDummy;
    private Health _testDummyHealth;
    private float _testDummyDeadAt = -1f;

    private void ToggleTestDummy()
    {
        if (_testDummy != null)
        {
            Destroy(_testDummy);
            _testDummy = null;
            _testDummyHealth = null;
            return;
        }

        GameObject player = PartyControl.Controlled;
        GameObject prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/03.Prefabs/Enemy/Brute.prefab");
        if (player == null || prefab == null)
        {
            return;
        }

        Vector3 forward = Vector3.ProjectOnPlane(player.transform.forward, Vector3.up).normalized;
        Vector3 spawn = player.transform.position + forward * TestDummyDistance;
        if (NavMesh.SamplePosition(spawn, out NavMeshHit hit, 2f, NavMesh.AllAreas))
        {
            spawn = hit.position;
        }

        _testDummy = Instantiate(prefab, spawn, Quaternion.LookRotation(-forward));
        _testDummy.name = "BruteDummy (테스트)";
        if (_testDummy.TryGetComponent(out BoneBreaker.Enemy.EnemyController enemy))
        {
            enemy.OnSpawned(spawn, 1f);
            enemy.enabled = false;   // 생각·공격·이동을 멈춘다 (체력 바는 EnemyController의 종류만 읽는다)
        }

        if (_testDummy.TryGetComponent(out NavMeshAgent agent))
        {
            agent.enabled = false;
        }

        _testDummyHealth = _testDummy.GetComponentInChildren<Health>();
        _testDummyDeadAt = -1f;
        // shortcut: 등장(SpawnState) 동안은 피해를 0으로 막는데, AI를 꺼서 등장이 끝나지 않으므로 그 수정자만 뺀다 (에디터 시험 도구라 private 목록을 리플렉션으로 읽는다)
        if (_testDummyHealth != null
            && typeof(Health).GetField("_modifiers", PrivateField)?.GetValue(_testDummyHealth) is System.Collections.Generic.List<IDamageModifier> modifiers)
        {
            foreach (IDamageModifier modifier in modifiers.ToArray())
            {
                if (modifier is BoneBreaker.Enemy.SpawnState)
                {
                    _testDummyHealth.RemoveModifier(modifier);
                }
            }
        }
    }

    private void ReviveTestDummy()
    {
        if (_testDummy == null || _testDummyHealth == null)
        {
            return;
        }

        if (_testDummyHealth.IsAlive)
        {
            _testDummyDeadAt = -1f;
            return;
        }

        if (_testDummyDeadAt < 0f)
        {
            _testDummyDeadAt = Time.unscaledTime;
            return;
        }

        if (Time.unscaledTime - _testDummyDeadAt >= TestDummyReviveSeconds)
        {
            _testDummy.SetActive(true);   // 죽을 때 꺼졌어도 다시 세운다
            _testDummyHealth.Revive(1f);
            _testDummyDeadAt = -1f;
        }
    }

    // 결과 화면(ResultPanel) HUD 확인용: 판을 끝내지 않고 게임 오버·탈출 성공 판을 띄운다. 같은 키를 다시 누르거나 버튼을 누르면 닫는다.
    // 기록 줄은 그럴듯한 시험 값으로 채운다 (실제 판 기록이 아니다)
    private const int TestResultSortingOrder = 100;   // 결과 화면과 같은 정렬 (ResultScreen 프리팹)
    private GameObject _testResult;

    private void ToggleTestResult(bool cleared)
    {
        bool wasOpen = _testResult != null;
        CloseTestResult();
        if (wasOpen)
        {
            return;
        }

        Canvas canvas = UIKit.CreateCanvas("TestResultCanvas", null, TestResultSortingOrder, out CanvasGroup _);
        _testResult = canvas.gameObject;
        var panel = ResultPanel.Create(canvas.transform, CloseTestResult, CloseTestResult);
        var summary = new RunSummary
        {
            Kills = 42,
            PlayTime = "12:34",
            Level = Party.HasPlayer && Party.Player.Leveling != null ? Party.Player.Leveling.Level : 5,
            CompanionScore = 76,
            CompanionRescues = 2,
            CompanionDowns = 1,
        };
        panel.Show(cleared ? ResultScreen.ClearedTitle : ResultScreen.GameOverTitle, summary, cleared);
        UIKit.EnsureEventSystem();
    }

    private void CloseTestResult()
    {
        if (_testResult != null)
        {
            Destroy(_testResult);
            _testResult = null;
        }
    }

    // [F] 상호작용 안내(UI_InteractionPrompt) 확인용: 조종 캐릭터 앞에 상호작용 대상을 둔다.
    // 누를 때마다 한 번 누르기 → 길게 누르기(링 게이지) → 치우기 순서로 바뀐다
    private const float TestInteractDistance = 1.2f;
    private const float TestInteractHoldSeconds = 1.5f;
    private InteractionTestTarget _testInteract;
    private bool _testInteractHold;

    private void StepTestInteraction()
    {
        if (_testInteract != null && _testInteractHold)
        {
            Destroy(_testInteract.gameObject);
            _testInteract = null;
            _testInteractHold = false;
            return;
        }

        if (_testInteract != null)
        {
            _testInteractHold = true;
            _testInteract.Setup("길게 눌러 열기", TestInteractHoldSeconds);
            return;
        }

        GameObject controlled = PartyControl.Controlled;
        if (controlled == null)
        {
            return;
        }

        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "InteractionTestTarget (테스트)";
        go.layer = GameLayers.Interactable;   // 상호작용 탐색은 Interactable 레이어만 본다
        go.transform.localScale = new Vector3(0.6f, 1f, 0.6f);
        Vector3 forward = controlled.transform.forward;
        go.transform.position = controlled.transform.position + forward * TestInteractDistance + Vector3.up * 0.5f;
        _testInteract = go.AddComponent<InteractionTestTarget>();
        _testInteract.Setup("테스트 상호작용", 0f);
    }

    // 전체 지도(MinimapView) 확인용. 시험 씬에는 생성 맵이 없으니 ProceduralDungeon 프리팹의 규칙으로 맵 계획(타일 격자)만 만들어
    // 지형은 짓지 않고 HUD 미니맵에 넘긴다. 시작 칸이 조종 캐릭터 발밑에 오게 놓고, 시작 쪽 일부를 다녀온 곳처럼 밝힌 뒤 연다. 이후 M으로도 열고 닫는다
    private BoneBreaker.Generation.DungeonGenerator _testMapGenerator;

    // shortcut: MinimapView·DungeonGenerator의 private 멤버를 리플렉션으로 채운다. 에디터 확인용이라 공개 API를 늘리지 않는다
    private void OpenTestFullMap()
    {
        MinimapView minimap = FindFirstObjectByType<MinimapView>();
        if (minimap == null || !Party.HasPlayer)
        {
            Debug.LogWarning("[ReactionTestOverlay] HUD 미니맵(MinimapView)이나 조종 캐릭터가 없어 전체 지도를 띄울 수 없습니다.", this);
            return;
        }

        if (_testMapGenerator == null && !BuildTestMap(minimap))
        {
            return;
        }

        typeof(MinimapView).GetMethod("OpenFullMap", PrivateMethod)?.Invoke(minimap, null);
    }

    private const float TestVisitedRatio = 0.4f;  // 4번 지도 확인: 다녀온 것으로 칠 바닥 칸 비율 (테스트 도구 값)
    private const System.Reflection.BindingFlags PrivateMethod = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;

    private bool BuildTestMap(MinimapView minimap)
    {
        DungeonGenerator prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<BoneBreaker.Generation.DungeonGenerator>("Assets/03.Prefabs/Dungeon/ProceduralDungeon.prefab");
        if (prefab == null)
        {
            Debug.LogWarning("[ReactionTestOverlay] ProceduralDungeon 프리팹을 찾지 못했습니다.", this);
            return false;
        }

        System.Type type = typeof(BoneBreaker.Generation.DungeonGenerator);
        // 꺼 둔 채로 둔다: Awake(자동 생성)가 돌지 않고, 지도는 계획과 Transform만 읽는다
        var go = new GameObject("DungeonPlan (지도 테스트)");
        go.SetActive(false);
        go.AddComponent<DungeonLayout>();
        DungeonGenerator generator = go.AddComponent<BoneBreaker.Generation.DungeonGenerator>();
        type.GetField("_rules", PrivateField).SetValue(generator, type.GetField("_rules", PrivateField).GetValue(prefab));
        type.GetField("_templates", PrivateField).SetValue(generator, type.GetField("_templates", PrivateField).GetValue(prefab));
        BoneBreaker.Generation.MapPlan plan = generator.CreatePlan(Random.Range(1, 100000), out _, out _);
        if (plan == null)
        {
            Destroy(go);
            Debug.LogWarning("[ReactionTestOverlay] 맵 계획을 만들지 못했습니다.", this);
            return false;
        }

        type.GetProperty("Plan").SetValue(generator, plan);

        // 시작 칸(없으면 첫 바닥 칸) 가운데가 조종 캐릭터 위치가 되게 생성기를 놓는다
        var start = new Vector2Int(-1, -1);
        for (int x = 0; x < plan.TilesX; x++)
        {
            for (int y = 0; y < plan.TilesY; y++)
            {
                BoneBreaker.Generation.Tile t = plan.Tiles[x, y];
                if (t.Prop == BoneBreaker.Generation.Prop.Start || (start.x < 0 && t.Walkable))
                {
                    start = new Vector2Int(x, y);
                }
            }
        }

        float tile = generator.Rules.TileSize;
        go.transform.position = Party.Player.Object.transform.position - new Vector3((start.x + 0.5f) * tile, 0f, (start.y + 0.5f) * tile);

        System.Type view = typeof(MinimapView);
        view.GetField("_generator", PrivateField).SetValue(minimap, generator);
        view.GetMethod("Build", PrivateMethod).Invoke(minimap, null);

        // 이전에 다녀온 곳처럼 보이게, 시작 칸에서 걸어서 이어진 바닥 칸을 가까운 순서로 TestVisitedRatio만큼 밝힌다.
        // 그 밖은 실제 게임처럼 카메라 화면에 들어오고 벽에 가리지 않은 곳만 밝혀진다
        bool[,] revealed = (bool[,])view.GetField("_revealed", PrivateField).GetValue(minimap);
        System.Reflection.MethodInfo drawTile = view.GetMethod("DrawTile", PrivateMethod);
        int walkable = 0;
        foreach (BoneBreaker.Generation.Tile t in plan.Tiles)
        {
            walkable += t.Walkable ? 1 : 0;
        }

        var queue = new Queue<Vector2Int>();
        queue.Enqueue(start);
        revealed[start.x, start.y] = true;
        for (int left = Mathf.RoundToInt(walkable * TestVisitedRatio); queue.Count > 0 && left > 0; left--)
        {
            Vector2Int cell = queue.Dequeue();
            drawTile.Invoke(minimap, new object[] { cell.x, cell.y });
            foreach (BoneBreaker.Generation.Dir dir in BoneBreaker.Generation.Dirs.All)
            {
                Vector2Int next = cell + BoneBreaker.Generation.Dirs.Offset(dir);
                if (plan.CanWalk(cell, dir) && plan.InTiles(next) && !revealed[next.x, next.y])
                {
                    revealed[next.x, next.y] = true;
                    queue.Enqueue(next);
                }
            }
        }

        // 큐에 남은(아직 그리지 않은) 칸은 다시 숨겨 둔다
        foreach (Vector2Int cell in queue)
        {
            revealed[cell.x, cell.y] = false;
        }

        ((Texture2D)view.GetField("_texture", PrivateField).GetValue(minimap)).Apply(false);
        _testMapGenerator = generator;
        return true;
    }

    // 습격 배너 UI(RaidWaveBanner)만 띄운다 (적·방 없이). 누를 때마다 무리 1 → 2 → 마지막 습격 → 막대 다 차고 사라짐 → 처음부터
    private const int TestRaidWaves = 3;
    private int _testRaidWave;

    private void StepTestRaid()
    {
        if (_testRaidWave < TestRaidWaves)
        {
            _testRaidWave++;
            RaidWaveBanner.SetStatus(_testRaidWave - 1, TestRaidWaves);
            RaidWaveBanner.Show(_testRaidWave, TestRaidWaves);
            return;
        }

        RaidWaveBanner.SetStatus(TestRaidWaves, TestRaidWaves);
        RaidWaveBanner.Hide();
        _testRaidWave = 0;
    }

    // 습격 진행 막대 확인용: 누를 때마다 지금 무리의 적을 한 마리 잡은 것처럼 막대를 조금씩 채운다 (RaidRoom이 적을 셀 때와 같은 호출).
    // 무리 하나를 다 잡으면 칸이 넘어가며 막대가 가운데로 불려 왔다 돌아가고, 다음 무리 알림이 뜬다. 마지막 무리까지 잡으면 끝
    private const int TestRaidKillsPerWave = 5;
    private int _testRaidKills;

    private void KillTestRaidEnemy()
    {
        if (_testRaidWave == 0)
        {
            _testRaidKills = 0;
            StepTestRaid();   // 무리 1 시작
            return;
        }

        _testRaidKills++;
        RaidWaveBanner.SetWaveProgress(_testRaidWave - 1, (float)_testRaidKills / TestRaidKillsPerWave, TestRaidWaves);
        if (_testRaidKills < TestRaidKillsPerWave)
        {
            return;
        }

        _testRaidKills = 0;
        RaidWaveBanner.SetStatus(_testRaidWave, TestRaidWaves);   // 무리를 막았다
        if (_testRaidWave < TestRaidWaves)
        {
            _testRaidWave++;
            RaidWaveBanner.Show(_testRaidWave, TestRaidWaves);
            return;
        }

        RaidWaveBanner.Hide();
        _testRaidWave = 0;
    }

    // shortcut: EscapeHoldout의 private 필드(_rules, _remaining)를 리플렉션으로 채운다. 에디터 확인용이라 공개 API를 늘리지 않는다
    private const System.Reflection.BindingFlags PrivateField = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;

    private void StartTestHoldout()
    {
        if (_testHoldout != null)
        {
            Destroy(_testHoldout.gameObject);
        }

        string[] found = UnityEditor.AssetDatabase.FindAssets("t:CombatRulesData");
        CombatRulesData rules = found.Length > 0
            ? UnityEditor.AssetDatabase.LoadAssetAtPath<CombatRulesData>(UnityEditor.AssetDatabase.GUIDToAssetPath(found[0]))
            : null;
        // Awake가 규칙 없음 오류를 내지 않게 꺼 둔 채로 규칙을 넣고 켠다
        var go = new GameObject("EscapeHoldout (테스트)");
        go.SetActive(false);
        _testHoldout = go.AddComponent<EscapeHoldout>();
        typeof(EscapeHoldout).GetField("_rules", PrivateField)?.SetValue(_testHoldout, rules);
        go.SetActive(true);
        _testHoldout.Begin();
    }

    private void SetTestHoldoutRemaining(float seconds)
    {
        typeof(EscapeHoldout).GetField("_remaining", PrivateField)?.SetValue(_testHoldout, seconds);
    }
#endif

    private static void DrawSkillHudTest(GameObject controlled, float y)
    {
        if (controlled == null || !controlled.TryGetComponent(out SkillCooldowns cooldowns))
        {
            return;
        }

        bool hasMana = controlled.TryGetComponent(out MageOrbMana mage);
        bool hasClassResource = controlled.TryGetComponent(out ClassResource resource);
        GUI.Label(new Rect(10f, y, 190f, 26f), "스킬 HUD 확인");
        if ((hasMana || hasClassResource) && GUI.Button(new Rect(200f, y, 125f, 26f), (hasMana ? "마나" : resource.DisplayName) + " 비우기"))
        {
            if (hasMana)
            {
                SetMageResources(controlled, mage, orbTarget: mage.Max, remainingManaRatio: 0f);
            }
            else
            {
                resource.TrySpend(resource.Current);
            }
        }

        if (hasMana && GUI.Button(new Rect(333f, y, 125f, 26f), "비전 구체 비우기"))
        {
            SetMageResources(controlled, mage, orbTarget: 0, remainingManaRatio: 1f);
        }

        if (hasMana && GUI.Button(new Rect(466f, y, 145f, 26f), "비전 구체 1개 남기기"))
        {
            SetMageResources(controlled, mage, orbTarget: 1, remainingManaRatio: 1f);
        }

        if (!hasMana && GUI.Button(new Rect(333f, y, 125f, 26f), "R 쿨타임 시작"))
        {
            cooldowns.ResetCooldown(SkillSlot.R);
            cooldowns.StartCooldown(SkillSlot.R);
        }

        const float lowResourceRatio = 0.2f;
        if ((hasMana || hasClassResource) && GUI.Button(new Rect(619f, y, 155f, 26f), "자원 20%까지 소모"))
        {
            if (hasMana && mage.ManaRatio > lowResourceRatio)
            {
                SpendMageResources(controlled, mage, 0, Mathf.FloorToInt(mage.MaxMana * (mage.ManaRatio - lowResourceRatio)));
            }
            else if (!hasMana)
            {
                resource.TrySpend(Mathf.Max(0f, resource.Current - resource.Max * lowResourceRatio));
            }
        }

        if (hasMana)
        {
            GUI.Label(new Rect(10f, y + 28f, 550f, 26f),
                $"마나 {mage.ManaRatio * mage.MaxMana:F1}/{mage.MaxMana:F1} ({mage.ManaRatio:P0})   비전 구체 {mage.Count}/{mage.Max}");
        }
        else if (hasClassResource)
        {
            GUI.Label(new Rect(10f, y + 28f, 550f, 26f),
                $"{resource.DisplayName} {resource.Current:F1}/{resource.Max:F1} ({resource.Ratio:P0})");
        }
    }

    private static void SetMageResources(GameObject controlled, MageOrbMana mage, int orbTarget, float remainingManaRatio)
    {
        SpendMageResources(controlled, mage, Mathf.Max(0, mage.Max - orbTarget),
            Mathf.FloorToInt(mage.MaxMana * (1f - remainingManaRatio)), refill: true);
    }

    private static void SpendMageResources(GameObject controlled, MageOrbMana mage, int orbCost, int manaCost, bool refill = false)
    {
        foreach (SkillBehaviour skill in controlled.GetComponents<SkillBehaviour>())
        {
            if (skill.IsCasting)
            {
                return;
            }
        }

        if (refill)
        {
            mage.Refill();
        }

        mage.Spend(orbCost, manaCost);
        mage.ConsumeReserved();
    }

    private static string RescueText()
    {
        var text = new System.Text.StringBuilder();
        foreach (RescueTarget target in RescueTargets.All)
        {
            text.Append($"[{target.Kind} {(target.Member != null ? target.Member.name : target.Anchor != null ? target.Anchor.name : "-")}] ");
        }

        return text.Length > 0 ? text.ToString() : "없음 (동료를 B로 붙잡으면 생긴다)";
    }

    private static string InteractText(GameObject controlled)
    {
        if (controlled == null || !controlled.TryGetComponent(out PlayerInteraction interaction) || interaction.CurrentTarget == null)
        {
            return "대상 없음";
        }

        return $"\"{interaction.Prompt}\"  위치 {(interaction.TargetTransform != null ? interaction.TargetTransform.name : "-")}  길게 누르기 {interaction.HoldSeconds:F1}초 ({interaction.HoldProgress:P0})";
    }

    // 붙잡힘(B)을 걸면 조종 중인 캐릭터는 Space를 연타해 풀 수 있다. 눌린 횟수를 보여 준다
    private static string MashText(CharacterControl character)
    {
        if (!character.TryGetComponent(out PlayerGrabEscape escape) || !character.TryGetComponent(out IStatusReceiver status)
            || !status.Has(StatusType.Grabbed))
        {
            return string.Empty;
        }

        return character.Mode == ControlMode.Player
            ? $"  붙잡힘: Space 연타 {escape.Count}/{escape.RequiredCount}"
            : "  붙잡힘 (AI 조종이라 연타 불가)";
    }

    private static string CurrentState(CharacterControl character)
    {
        Animator animator = character.GetComponentInChildren<Animator>();
        if (animator == null)
        {
            return "-";
        }

        int layer = animator.GetLayerIndex("FullBody");
        if (layer < 0)
        {
            return "(레이어 없음)";
        }

        AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(layer);
        string current = StateByHash.TryGetValue(info.fullPathHash, out string name) ? name : "기타(회피 등)";
        if (animator.IsInTransition(layer))
        {
            AnimatorStateInfo next = animator.GetNextAnimatorStateInfo(layer);
            current += " → " + (StateByHash.TryGetValue(next.fullPathHash, out string nextName) ? nextName : "기타");
        }

        return current;
    }
}
