using System;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker.Generation
{
    /// <summary>
    /// 절차적 던전 생성기. 씬에 ProceduralDungeon 프리팹 하나를 놓으면 플레이할 때 맵·NavMesh를 만들고
    /// 결과 위치(시작·감옥·탈출·막힌 벽)를 같은 오브젝트의 DungeonLayout에 채운다.
    ///
    /// 생성 순서 (노션 "절차적 던전 생성 규칙" 2장):
    ///   1. LayoutPlanner  큰 격자에 메인 길·역할·잔가지·높이·열린 면을 정한다 (데이터)
    ///   2. TilePlanner    구역마다 템플릿·덩어리로 4m 타일 격자를 채운다 (데이터)
    ///   3. MapValidator   시작에서 감옥·탈출까지 걸어서 갈 수 있는지 검사한다. 실패하면 시드+1로 처음부터
    ///   4. DungeonBuilder 타일을 보고 KayKit 에셋·충돌체를 놓는다 (씬)
    ///   5. NavMesh를 굽고 DungeonLayout을 채운 뒤 Generated 이벤트를 알린다
    ///
    /// 같은 시드는 항상 같은 맵을 만든다. 수치는 MapRules, 에셋은 DungeonKit, 모양은 ZoneTemplates.txt에서 바꾼다.
    /// </summary>
    [RequireComponent(typeof(NavMeshSurface), typeof(DungeonLayout))]
    public class DungeonGenerator : MonoBehaviour
    {
        private const string GeneratedName = "Generated";
        // 표시 위치에서 NavMesh를 찾는 반경 (판정 여유값)
        private const float NavSampleRadius = 2f;

        [Header("규칙과 재료")]
        [SerializeField] private MapRules _rules;
        [SerializeField] private DungeonKit _kit;
        [Tooltip("구역 템플릿과 덩어리 (형식은 ZoneTemplateSet 참고)")]
        [SerializeField] private TextAsset _templates;

        [Header("시드")]
        [SerializeField] private int _seed = 1;
        [Tooltip("플레이할 때마다 무작위 시드로 만든다. 끄면 위 시드로 항상 같은 맵")]
        [SerializeField] private bool _randomSeedOnPlay;
        [SerializeField] private bool _generateOnPlay = true;

        [Header("임시 연결")]
        [Tooltip("생성 후 시작 위치로 옮길 오브젝트 (지금의 PlayerSpawner 시작 위치). 게임 흐름이 DungeonLayout을 읽게 되면 비운다")]
        [SerializeField] private Transform _playerStart;

        private DungeonLayout _layout;

        /// <summary>새 맵을 만들 때마다 (NavMesh까지 끝난 뒤) 알린다.</summary>
        public event Action<DungeonGenerator> Generated;

        public DungeonLayout Layout => _layout != null ? _layout : _layout = GetComponent<DungeonLayout>();
        public MapPlan Plan { get; private set; }
        public MapValidator.Report LastReport { get; private set; }
        /// <summary>실제로 맵을 만든 시드 (요청한 시드에서 실패하면 +1, +2 …).</summary>
        public int UsedSeed { get; private set; }
        public int Seed => _seed;
        public MapRules Rules => _rules;

        // 다른 오브젝트의 Start(PlayerSpawner 등)보다 먼저 맵과 NavMesh가 있어야 하므로 Awake에서 만든다
        private void Awake()
        {
            if (_generateOnPlay)
            {
                Generate(_randomSeedOnPlay ? UnityEngine.Random.Range(1, 100000) : _seed);
            }
        }

        /// <summary>
        /// 시드로 맵을 만든다. 규칙에 맞는 맵을 못 만들면 false (이전 맵은 그대로).
        /// 데이터 검사(MapValidator)는 소품의 실제 크기·충돌체를 모르므로, 지은 뒤 NavMesh로 시작 → 감옥 → 탈출 길을 한 번 더 본다.
        /// 끊겼으면 다음 시드로 다시 만든다 (데이터 시도와 합쳐 MapRules.MaxAttempts번까지).
        /// </summary>
        public bool Generate(int seed)
        {
            int nextSeed = seed;
            for (int build = 0; build < _rules.MaxAttempts; build++)
            {
                MapPlan plan = CreatePlan(nextSeed, out int usedSeed, out MapValidator.Report report);
                LastReport = report;
                if (plan == null)
                {
                    Debug.LogError($"[DungeonGenerator] 시드 {nextSeed}: {report.Reason}", this);
                    return false;
                }

                Plan = plan;
                UsedSeed = usedSeed;

                var builder = new DungeonBuilder(plan, _rules, _kit, ResetRoot());
                builder.Build();
                BakeNavMesh();

                Layout.Set(builder.StartPoint, builder.Jails, builder.Escape, builder.BlockedWalls.ConvertAll(slot => slot.transform));
                string navMesh = CheckNavMesh(out bool navMeshOk);
                string summary = $"[DungeonGenerator] 시드 {usedSeed} (요청 {seed}): 메인 길 {plan.MainPath.Count}구역, 잔가지 {plan.Branches.Count}개, 넓은 방 {plan.Halls.Count}개, " +
                                 $"높이 변화 {report.LevelChanges}번, 걸을 수 있는 칸 {report.Walkable}, NavMesh {navMesh}";
                if (!navMeshOk)
                {
                    // 지은 맵에서 길이 끊겼다. 시드를 남기고 다음 시드로 다시 짓는다
                    Debug.LogWarning($"{summary} → 다시 생성", this);
                    nextSeed = usedSeed + 1;
                    continue;
                }

                if (_playerStart != null && Layout.StartPoint != null)
                {
                    _playerStart.SetPositionAndRotation(Layout.StartPoint.position, Layout.StartPoint.rotation);
                }

                Debug.Log(summary, this);
                Generated?.Invoke(this);
                return true;
            }

            Debug.LogError($"[DungeonGenerator] 시드 {seed}: {_rules.MaxAttempts}번 지어도 NavMesh 길이 이어진 맵을 못 만듦", this);
            return false;
        }

        /// <summary>
        /// 데이터만 만든다 (메시·NavMesh 없음). 규칙 확인·대량 테스트용.
        /// 시드에서 실패하면 시드+1, +2 …로 MapRules.MaxAttempts번까지 다시 시도한다.
        /// </summary>
        public MapPlan CreatePlan(int seed, out int usedSeed, out MapValidator.Report report)
        {
            var set = ZoneTemplateSet.Parse(_templates.text);
            for (int attempt = 0; attempt < _rules.MaxAttempts; attempt++)
            {
                usedSeed = seed + attempt;
                var rng = new System.Random(usedSeed);
                MapPlan plan = LayoutPlanner.Plan(_rules, usedSeed, rng);
                if (plan == null || !TilePlanner.Fill(plan, _rules, set, rng))
                {
                    continue;
                }

                report = MapValidator.Check(plan);
                if (report.Ok)
                {
                    return plan;
                }
            }

            usedSeed = -1;
            report = default;
            report.Reason = $"{_rules.MaxAttempts}번 시도해도 규칙에 맞는 맵을 못 만듦";
            return null;
        }

        /// <summary>만든 맵과 NavMesh를 지운다.</summary>
        public void Clear()
        {
            DestroyRoot();
            GetComponent<NavMeshSurface>().RemoveData();
            Layout.Clear();
            Plan = null;
        }

        /// <summary>시드를 바꾼다 (에디터 버튼용). 다음 Generate부터 쓴다.</summary>
        public void SetSeed(int seed) => _seed = seed;

        private void BakeNavMesh()
        {
            NavMeshSurface surface = GetComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.BuildNavMesh();
        }

        // NavMesh 위에서 시작 → 감옥 → 탈출까지 실제 경로가 이어지는지.
        // 막힌 벽 기믹(JH27)은 메인 길을 일부러 막는다 (NavMeshObstacle carve, 열면 끈다). 그래서 시작에서 바로 가는 길만 보면
        // 벽 너머 감옥·탈출이 늘 "경로 없음"으로 나온다. 벽을 열었다고 보고 검사한다:
        // 출발점에서 벽 앞(slot -forward 한 칸)에 닿으면 벽 너머(+forward 한 칸)도 출발점으로 더한다.
        private string CheckNavMesh(out bool ok)
        {
            ok = false;
            DungeonLayout layout = Layout;
            if (layout.StartPoint == null || layout.EscapePoint == null)
            {
                return "표시 없음";
            }

            var path = new NavMeshPath();
            var origins = new System.Collections.Generic.List<Vector3>();
            if (!NavMesh.SamplePosition(layout.StartPoint.position, out NavMeshHit start, NavSampleRadius, NavMesh.AllAreas))
            {
                return "시작 위치가 NavMesh 밖";
            }

            origins.Add(start.position);
            AddOpenedWallSides(layout, origins, path);

            // 감옥은 닫힌 칸이라 문 앞 한 칸(감옥 표시의 +X, 문 방향)까지 갈 수 있는지 본다
            var targets = new System.Collections.Generic.List<(string name, Vector3 position)>();
            foreach (Transform jail in layout.JailPoints)
            {
                targets.Add((jail.name, jail.position + jail.right * _rules.TileSize));
            }

            targets.Add((layout.EscapePoint.name, layout.EscapePoint.position));
            foreach ((string name, Vector3 position) in targets)
            {
                if (!ReachableFromAny(origins, position, path))
                {
                    return $"{name}까지 경로 없음";
                }
            }

            ok = true;
            return layout.BlockedWallPoints.Count > 0
                ? $"시작→감옥·탈출 경로 확인 (막힌 벽 {layout.BlockedWallPoints.Count}개를 연 것으로 보고)"
                : "시작→감옥·탈출 경로 확인";
        }

        // 벽 앞에 닿는 벽부터 하나씩 연다. 벽 너머에서 다음 벽 앞에 닿을 수 있으므로 더 열 벽이 없을 때까지 돈다
        private void AddOpenedWallSides(DungeonLayout layout, System.Collections.Generic.List<Vector3> origins, NavMeshPath path)
        {
            bool[] opened = new bool[layout.BlockedWallPoints.Count];
            bool openedAny = true;
            while (openedAny)
            {
                openedAny = false;
                for (int i = 0; i < opened.Length; i++)
                {
                    Transform wall = layout.BlockedWallPoints[i];
                    if (opened[i] || wall == null || !ReachableFromAny(origins, wall.position - wall.forward * _rules.TileSize, path))
                    {
                        continue;
                    }

                    if (NavMesh.SamplePosition(wall.position + wall.forward * _rules.TileSize, out NavMeshHit beyond, NavSampleRadius, NavMesh.AllAreas))
                    {
                        origins.Add(beyond.position);
                    }

                    opened[i] = true;
                    openedAny = true;
                }
            }
        }

        private static bool ReachableFromAny(System.Collections.Generic.List<Vector3> origins, Vector3 target, NavMeshPath path)
        {
            if (!NavMesh.SamplePosition(target, out NavMeshHit to, NavSampleRadius, NavMesh.AllAreas))
            {
                return false;
            }

            foreach (Vector3 origin in origins)
            {
                if (NavMesh.CalculatePath(origin, to.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete)
                {
                    return true;
                }
            }

            return false;
        }

        private Transform ResetRoot()
        {
            DestroyRoot();
            Transform root = new GameObject(GeneratedName).transform;
            root.SetParent(transform, false);
            if (!Application.isPlaying)
            {
                // 에디터에서 만들어 본 결과는 씬 파일에 저장하지 않는다 (플레이하면 다시 만든다)
                root.gameObject.hideFlags = HideFlags.DontSave;
            }

            return root;
        }

        private void DestroyRoot()
        {
            Transform old = transform.Find(GeneratedName);
            if (old == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                // Destroy는 프레임 끝에 지운다. 그 전에 새 맵을 굽거나 다시 찾지 않도록 먼저 끄고 떼어 낸다
                // (꺼진 충돌체·NavMeshObstacle은 굽기·깎기에 들어가지 않는다)
                old.gameObject.SetActive(false);
                old.SetParent(null, false);
                Destroy(old.gameObject);
            }
            else
            {
                DestroyImmediate(old.gameObject);
            }
        }

        private void OnDrawGizmos()
        {
            if (Plan == null || _rules == null)
            {
                return;
            }

            float size = _rules.ZoneTiles * _rules.TileSize;
            foreach (Zone zone in Plan.Zones)
            {
                if (!zone.Used)
                {
                    continue;
                }

                Gizmos.color = RoleColor(zone.Role);
                Gizmos.DrawWireCube(ZoneCenter(zone, size, 0.2f), new Vector3(size - 0.5f, 0.1f, size - 0.5f));
            }

            Gizmos.color = Color.cyan;
            for (int i = 0; i + 1 < Plan.MainPath.Count; i++)
            {
                Gizmos.DrawLine(ZoneCenter(Plan.MainPath[i], size, 1f), ZoneCenter(Plan.MainPath[i + 1], size, 1f));
            }
        }

        private Vector3 ZoneCenter(Zone zone, float size, float lift) =>
            transform.TransformPoint(new Vector3((zone.Cell.x + 0.5f) * size, zone.Level * _rules.LevelHeight + lift, (zone.Cell.y + 0.5f) * size));

        public static Color RoleColor(ZoneRole role)
        {
            switch (role)
            {
                case ZoneRole.Start: return Color.green;
                case ZoneRole.Jail: return new Color(0.3f, 0.5f, 1f);
                case ZoneRole.BlockedWall: return Color.red;
                case ZoneRole.Arena: return new Color(1f, 0.5f, 0.1f);
                case ZoneRole.Escape: return Color.magenta;
                case ZoneRole.Branch: return new Color(0.6f, 0.3f, 0.9f);
                default: return Color.white;
            }
        }
    }
}
