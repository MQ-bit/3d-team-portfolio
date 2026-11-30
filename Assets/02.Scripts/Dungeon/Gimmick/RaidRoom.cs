using System.Collections;
using System.Collections.Generic;
using BoneBreaker.Enemy;
using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker
{
    /// <summary>
    /// 습격 방 (11/26). 플레이어가 넓은 방 안쪽에 들어서고 살아 있는 동료도 모두 방 안에 들어오면, 방에서 나가는 모든 길을
    /// 철창 벽(RaidGate)이 바닥에서 솟아 막고(닫히는 소리), 경고음과 함께 방 곳곳 바닥에 붉은 원이 뜨고,
    /// 잠시 뒤 그 자리들에서 적 무리가 땅을 뚫고 솟아난다. 무리는 GimmickData.RaidWaveCount번 오고,
    /// 한 무리는 방 안 2~3곳(서로 멀리 떨어진 자리)으로 나뉘어 나온다. 마지막 무리에는 해금된 특수 몬스터가 하나 섞인다.
    /// 마지막 무리까지 다 잡으면 철창이 내려가 길이 열리고(열리는 소리), 방 가운데에 보상 뼈가 떨어지고,
    /// 평소 스폰은 쉬는 구간부터 다시 시작한다.
    ///
    /// 평소 스폰과의 연결 (SpawnDirector): 습격 동안 평소 스폰·템포 시계를 멈추고(BeginRaid), 무리 크기는 지금 진행 구간의
    /// 잡몹 동시 수를 기준으로, 체력 배율·특수 몬스터 해금·동시 최대도 평소 규칙을 그대로 쓴다. 다 막으면 EndRaid(true)로
    /// 몰려오기를 끝낸 것과 같이 쉬는 구간을 준다. 방을 멀리 벗어나면 습격은 흐지부지 끝나고(보상 없음) 남은 적은 평소 적이 된다.
    /// 쓰러져 부활을 기다리는 동료는 기다리지 않는다 (부활하면 플레이어 곁, 곧 방 안에서 일어난다).
    ///
    /// DungeonBuilder가 넓은 방 가운데에 놓고 Init으로 방 모양(들어섰다고 볼 칸·방 칸)·적 등장 자리·출구 철창을 넘긴다.
    /// 플레이어 위치는 Party에서 읽고, 같은 판에 습격은 한 번에 하나만 돈다. 수치는 GimmickData, 아래 연출 값만 여기 둔다.
    /// </summary>
    public sealed class RaidRoom : MonoBehaviour
    {
        // 판정 여유값
        private const float CheckInterval = 0.25f;
        private const float NavSampleRadius = 2f;
        private const int SpreadAttempts = 8;
        // 연출 값
        private const int RingSegments = 40;
        private const float RingRadius = 1.8f;
        private const float RingStartRadius = 0.4f;
        private const float RingHeight = 0.08f;
        private const float RingWidth = 0.14f;
        private const float RingPulseSpeed = 10f;
        private const float BetweenWavesSeconds = 0.6f;
        // 철창이 다 올라온 뒤 경고음을 내기까지 (닫히는 소리와 겹치지 않게)
        private const float AfterCloseSeconds = 0.5f;
        // 동료가 철창 자리에서 이만큼 떨어져 있어야 방 안에 들어온 것으로 본다 (판정 여유값, 철창에 끼지 않게)
        private const float GateClearance = 1.2f;

        private static RaidRoom _running;

        [Tooltip("습격 수치 (06.ScriptableObjects/Dungeon/GimmickData)")]
        [SerializeField] private GimmickData _data;
        [Tooltip("바닥 경고 원 재질 (회복 제단 원과 같은 재질)")]
        [SerializeField] private Material _ringMaterial;
        [SerializeField] private Color _ringColor = new Color(1f, 0.15f, 0.1f, 1f);

        private enum Phase
        {
            Idle,
            Running,
            Done
        }

        // DungeonBuilder가 넘기는 방 모양 (이 오브젝트 기준 위치)
        private Vector3 _gridOrigin;
        private float _tileSize;
        private int _width;
        private int _height;
        private bool[] _core;
        private bool[] _inside;
        private readonly List<RaidGate> _gates = new List<RaidGate>();
        private readonly List<Vector3> _points = new List<Vector3>();

        private readonly List<EnemyController> _spawned = new List<EnemyController>();
        private readonly List<Vector3> _groupPoints = new List<Vector3>();
        private readonly List<int> _candidates = new List<int>();
        private readonly List<LineRenderer> _rings = new List<LineRenderer>();
        private SpawnDirector _director;
        private Phase _phase = Phase.Idle;
        private float _checkTimer;

        /// <summary>어느 방이든 습격이 진행 중인지 (길잡이가 습격 동안 길 안내를 쉰다).</summary>
        public static bool AnyRunning => _running != null;

        /// <summary>습격이 진행 중인지.</summary>
        public bool IsRunning => _phase == Phase.Running;

        /// <summary>이미 습격이 끝난 방인지 (다 막았거나 벗어나서 흐지부지 끝남).</summary>
        public bool IsUsed => _phase == Phase.Done;

        /// <summary>디버그: 끝난 방을 다시 쓸 수 있게 되돌린다 (DebugCheats Shift+F9). 진행 중이면 그대로 둔다.</summary>
        public void ResetForDebug()
        {
            if (_phase == Phase.Done)
            {
                _phase = Phase.Idle;
                _checkTimer = 0f;
            }
        }

        /// <param name="gridOrigin">방을 감싸는 격자의 (최소 x, 최소 z) 모서리. 이 오브젝트 기준</param>
        /// <param name="core">width × height 칸. true인 칸에 플레이어가 들어서면 습격이 시작된다 (index = x + y × width)</param>
        /// <param name="inside">width × height 칸. 방에 속한 칸 (동료가 방 안에 들어왔는지 본다)</param>
        /// <param name="points">적 등장 자리 (이 오브젝트 기준)</param>
        /// <param name="gates">방에서 나가는 길을 막는 철창 벽들</param>
        public void Init(Vector3 gridOrigin, float tileSize, int width, int height, bool[] core, bool[] inside,
            List<Vector3> points, List<RaidGate> gates)
        {
            _inside = inside;
            _gates.Clear();
            _gates.AddRange(gates);
            _gridOrigin = gridOrigin;
            _tileSize = tileSize;
            _width = width;
            _height = height;
            _core = core;
            _points.Clear();
            _points.AddRange(points);
        }

        private void Awake()
        {
            if (_data == null)
            {
                Debug.LogError($"[RaidRoom] {name}: GimmickData가 비어 있어 습격 방을 쓸 수 없습니다.", this);
                enabled = false;
            }
        }

        private void Start()
        {
            // 씬에 하나뿐인 스포너를 시작할 때 한 번만 찾는다
            _director = FindFirstObjectByType<SpawnDirector>();
            if (_director == null)
            {
                // 스포너가 없는 테스트 씬에서는 습격도 없다
                enabled = false;
            }
        }

        private void OnDisable()
        {
            // 맵을 다시 만들거나 씬이 끝나 도중에 사라지면 평소 스폰을 돌려준다
            if (_phase == Phase.Running)
            {
                Finish(false);
            }
        }

        private void Update()
        {
            if (_phase != Phase.Idle || _core == null || !Party.HasPlayer)
            {
                return;
            }

            _checkTimer -= Time.deltaTime;
            if (_checkTimer > 0f)
            {
                return;
            }

            _checkTimer = CheckInterval;
            if (_running == null && IsInGrid(_core, Party.Player.Object.transform.position) && CompanionsInside())
            {
                StartCoroutine(Run());
            }
        }

        private bool IsInGrid(bool[] grid, Vector3 world)
        {
            Vector3 local = transform.InverseTransformPoint(world) - _gridOrigin;
            int x = Mathf.FloorToInt(local.x / _tileSize);
            int y = Mathf.FloorToInt(local.z / _tileSize);
            return grid != null && x >= 0 && y >= 0 && x < _width && y < _height && grid[x + y * _width];
        }

        // 살아 있는 동료가 모두 방 칸 안에 있고 철창 자리에 걸쳐 있지 않은지 (쓰러진 동료는 파티에서 빠지거나 체력 0이라 세지 않는다)
        private bool CompanionsInside()
        {
            IReadOnlyList<PartyMember> members = Party.Members;
            for (int i = 0; i < members.Count; i++)
            {
                PartyMember member = members[i];
                if (member.IsPlayer || member.Object == null || !member.Object.activeInHierarchy
                    || (member.Health != null && !member.Health.IsAlive))
                {
                    continue;
                }

                Vector3 position = member.Object.transform.position;
                if (!IsInGrid(_inside, position) || IsOnGate(position))
                {
                    return false;
                }
            }

            return true;
        }

        private bool IsOnGate(Vector3 position)
        {
            foreach (RaidGate gate in _gates)
            {
                // 철창은 칸 가장자리에 폭 TileSize로 선다 (로컬 x = 폭, z = 두께)
                Vector3 local = gate.transform.InverseTransformPoint(position);
                if (Mathf.Abs(local.z) < GateClearance && Mathf.Abs(local.x) < _tileSize * 0.5f + GateClearance)
                {
                    return true;
                }
            }

            return false;
        }

        private void SetGates(bool closed)
        {
            if (_gates.Count == 0)
            {
                return;
            }

            foreach (RaidGate gate in _gates)
            {
                if (gate == null)
                {
                    continue;
                }

                if (closed)
                {
                    gate.Close();
                }
                else if (gate.IsClosed)
                {
                    gate.Open();
                }
            }

            SoundManager.Play(closed ? SoundId.Gimmick_RaidGateClose : SoundId.Gimmick_RaidGateOpen, transform.position);
        }

        private IEnumerator Run()
        {
            _phase = Phase.Running;
            _running = this;
            _spawned.Clear();
            _director.BeginRaid();
            SetGates(true);
            KillStrays();
            if (_gates.Count > 0)
            {
                yield return new WaitForSeconds(AfterCloseSeconds);
            }

            SoundManager.Play(SoundId.Gimmick_HoldoutStart);

            int waves = _data.RaidWaveCount;
            for (int wave = 0; wave < waves; wave++)
            {
                bool last = wave == waves - 1;
                PickGroupPoints();
                if (_groupPoints.Count == 0)
                {
                    break;
                }

                // 11/26: 무리마다 화면 위에 "습격! n / 총"을 띄우고 경고음을 낸다 (첫 무리는 위에서 이미 냄)
                RaidWaveBanner.Show(wave + 1, waves);
                if (wave > 0)
                {
                    SoundManager.Play(SoundId.Gimmick_HoldoutStart);
                }

                // 경고: 붉은 원이 퍼지며 깜빡인 뒤 그 자리에서 솟아난다
                float t = 0f;
                float telegraph = _data.RaidTelegraphSeconds;
                while (t < telegraph)
                {
                    if (HasLeft())
                    {
                        Finish(false);
                        yield break;
                    }

                    RaidWaveBanner.SetStatus(wave, waves);
                    KillStrays();
                    DrawRings(telegraph > 0f ? t / telegraph : 1f);
                    t += Time.deltaTime;
                    yield return null;
                }

                HideRings();
                SpawnWave(last);
                int spawned = Mathf.Max(1, CountAlive());   // 진행 막대를 잡은 만큼 조금씩 채우는 기준 (UI)

                // 이번 무리가 거의 다 잡히거나(마지막 무리는 전부) 시간이 다 되면 다음 무리
                float waited = 0f;
                int leave = last ? 0 : _data.RaidNextWaveAlive;
                while (CountAlive() > leave && (last || waited < _data.RaidWaveMaxSeconds))
                {
                    if (HasLeft())
                    {
                        Finish(false);
                        yield break;
                    }

                    KillStrays();
                    // 이번 무리에서 잡은 만큼 진행 막대를 조금씩 채운다 (다음 무리로 넘어가는 수까지 잡으면 거의 한 칸)
                    float caught = spawned > leave ? (float)(spawned - CountAlive()) / (spawned - leave) : 1f;
                    RaidWaveBanner.SetWaveProgress(wave, caught, waves);
                    waited += Time.deltaTime;
                    yield return null;
                }

                // 이번 무리를 넘겼으니 진행 막대를 한 칸 채운다
                RaidWaveBanner.SetStatus(wave + 1, waves);
                if (!last)
                {
                    yield return new WaitForSeconds(BetweenWavesSeconds);
                }
            }

            if (_data.RaidRewardBones > 0)
            {
                Vector3 center = transform.position;
                if (NavMesh.SamplePosition(center, out NavMeshHit hit, NavSampleRadius * 2f, NavMesh.AllAreas))
                {
                    center = hit.position;
                }

                ExperienceDrops.DropAmount(_data.RaidRewardBones, center);
            }

            Finish(true);
        }

        private void Finish(bool cleared)
        {
            HideRings();
            RaidWaveBanner.Hide();
            if (isActiveAndEnabled || cleared)
            {
                SetGates(false);
            }

            _phase = Phase.Done;
            if (_running == this)
            {
                _running = null;
            }

            _spawned.Clear();
            if (_director != null)
            {
                _director.EndRaid(cleared);
            }
        }

        private bool HasLeft()
        {
            if (!Party.HasPlayer)
            {
                return false;
            }

            Vector3 offset = Party.Player.Object.transform.position - transform.position;
            offset.y = 0f;
            return offset.sqrMagnitude > _data.RaidLeaveDistance * _data.RaidLeaveDistance;
        }

        // 플레이어에게서 떨어진 자리 중 2~3곳을 서로 멀리 고른다 (첫 곳은 무작위라 매번 다른 구석에서 시작)
        private void PickGroupPoints()
        {
            _groupPoints.Clear();
            _candidates.Clear();
            Vector3 player = Party.HasPlayer ? Party.Player.Object.transform.position : transform.position;
            float minSqr = _data.RaidSpawnMinDistance * _data.RaidSpawnMinDistance;
            for (int i = 0; i < _points.Count; i++)
            {
                Vector3 offset = transform.TransformPoint(_points[i]) - player;
                offset.y = 0f;
                if (offset.sqrMagnitude >= minSqr)
                {
                    _candidates.Add(i);
                }
            }

            // 방이 좁아 다 가까우면 가장 먼 자리라도 쓴다
            if (_candidates.Count == 0)
            {
                for (int i = 0; i < _points.Count; i++)
                {
                    _candidates.Add(i);
                }
            }

            Vector2Int range = _data.RaidGroupsPerWave;
            int groups = Mathf.Min(Random.Range(range.x, Mathf.Max(range.x, range.y) + 1), _candidates.Count);
            if (groups <= 0)
            {
                return;
            }

            _groupPoints.Add(transform.TransformPoint(_points[_candidates[Random.Range(0, _candidates.Count)]]));
            while (_groupPoints.Count < groups)
            {
                int best = -1;
                float bestSqr = -1f;
                foreach (int index in _candidates)
                {
                    Vector3 point = transform.TransformPoint(_points[index]);
                    float nearest = float.MaxValue;
                    foreach (Vector3 chosen in _groupPoints)
                    {
                        nearest = Mathf.Min(nearest, (point - chosen).sqrMagnitude);
                    }

                    if (nearest > bestSqr)
                    {
                        bestSqr = nearest;
                        best = index;
                    }
                }

                if (best < 0 || bestSqr <= 0f)
                {
                    break;
                }

                _groupPoints.Add(transform.TransformPoint(_points[best]));
            }
        }

        // 잡몹을 자리마다 고르게 나누고, 마지막 무리면 특수 몬스터 하나를 가장 먼 자리에 섞는다
        private void SpawnWave(bool last)
        {
            int minions = Mathf.Max(_groupPoints.Count, Mathf.RoundToInt(_director.SegmentMinionCount * _data.RaidMinionRatio));
            for (int i = 0; i < minions; i++)
            {
                SpawnNear(EnemyType.Minion, _groupPoints[i % _groupPoints.Count]);
            }

            if (last && _data.RaidSpecialOnLastWave && _director.TryPickRaidSpecial(out EnemyType special))
            {
                SpawnNear(special, FarthestGroupPoint());
            }
        }

        // 11/27: 퍼뜨린 자리가 방 칸 밖(벽 너머 복도·옆 방)이면 다시 고른다. 방 밖에서 나온 적은 닫힌 철창 때문에 들어오지 못해
        // 마지막 무리가 끝나지 않았다. 다 실패하면 등장 자리(방 안 빈 바닥 칸 가운데) 그대로 낸다
        private void SpawnNear(EnemyType type, Vector3 center)
        {
            Vector3 spawnAt = center;
            bool found = false;
            for (int attempt = 0; attempt < SpreadAttempts && !found; attempt++)
            {
                Vector2 jitter = Random.insideUnitCircle * _data.RaidGroupSpread;
                Vector3 point = center + new Vector3(jitter.x, 0f, jitter.y);
                if (NavMesh.SamplePosition(point, out NavMeshHit hit, NavSampleRadius, NavMesh.AllAreas)
                    && IsInGrid(_inside, hit.position))
                {
                    spawnAt = hit.position;
                    found = true;
                }
            }

            if (!found)
            {
                if (!NavMesh.SamplePosition(center, out NavMeshHit hit, NavSampleRadius, NavMesh.AllAreas)
                    || !IsInGrid(_inside, hit.position))
                {
                    return;
                }

                spawnAt = hit.position;
            }

            EnemyController enemy = _director.SpawnRaidEnemy(type, spawnAt);
            if (enemy != null)
            {
                _spawned.Add(enemy);
            }
        }

        private Vector3 FarthestGroupPoint()
        {
            Vector3 player = Party.HasPlayer ? Party.Player.Object.transform.position : transform.position;
            Vector3 best = _groupPoints[0];
            foreach (Vector3 point in _groupPoints)
            {
                if ((point - player).sqrMagnitude > (best - player).sqrMagnitude)
                {
                    best = point;
                }
            }

            return best;
        }

        // 11/27: 습격 중 방 밖의 적은 전부 처치한다. 출구가 막혀 들어오지 못하고 맴돌기만 하기 때문 (평소 스폰 적도 포함)
        private void KillStrays()
        {
            _director.KillEnemiesOutside(IsInRoom);
        }

        private bool IsInRoom(Vector3 world) => IsInGrid(_inside, world);

        // 이번 습격에서 낸 적 중 아직 살아 있는 수. 죽었거나 풀로 돌아간 적은 목록에서 뺀다
        // (풀은 습격 동안 평소 스폰이 멈춰 있어서, 돌아간 적이 그새 다른 적으로 다시 나오지 않는다).
        // 11/27: 방 칸 밖에 있는 적도 뺀다 (닫힌 철창 너머라 잡을 수 없어 습격이 끝나지 않는다. 그 적은 평소 적이 된다)
        private int CountAlive()
        {
            for (int i = _spawned.Count - 1; i >= 0; i--)
            {
                EnemyController enemy = _spawned[i];
                if (enemy == null || !enemy.isActiveAndEnabled || !enemy.Health.IsAlive
                    || !IsInGrid(_inside, enemy.transform.position))
                {
                    _spawned.RemoveAt(i);
                }
            }

            return _spawned.Count;
        }

        private void DrawRings(float progress)
        {
            while (_rings.Count < _groupPoints.Count)
            {
                _rings.Add(CreateRing());
            }

            float radius = Mathf.Lerp(RingStartRadius, RingRadius, Mathf.SmoothStep(0f, 1f, progress));
            float pulse = 0.55f + 0.45f * Mathf.Sin(Time.time * RingPulseSpeed);
            Color color = _ringColor;
            color.a = Mathf.Clamp01(progress * 2f) * pulse;
            for (int i = 0; i < _rings.Count; i++)
            {
                LineRenderer ring = _rings[i];
                bool on = i < _groupPoints.Count;
                ring.enabled = on;
                if (!on)
                {
                    continue;
                }

                Vector3 center = _groupPoints[i];
                if (NavMesh.SamplePosition(center, out NavMeshHit hit, NavSampleRadius, NavMesh.AllAreas))
                {
                    center = hit.position;
                }

                for (int s = 0; s < RingSegments; s++)
                {
                    float angle = s * Mathf.PI * 2f / RingSegments;
                    ring.SetPosition(s, center + new Vector3(Mathf.Cos(angle) * radius, RingHeight, Mathf.Sin(angle) * radius));
                }

                ring.startColor = color;
                ring.endColor = color;
            }
        }

        private void HideRings()
        {
            foreach (LineRenderer ring in _rings)
            {
                if (ring != null)
                {
                    ring.enabled = false;
                }
            }
        }

        private LineRenderer CreateRing()
        {
            var go = new GameObject("RaidWarningRing");
            go.transform.SetParent(transform, false);
            LineRenderer ring = go.AddComponent<LineRenderer>();
            ring.useWorldSpace = true;
            ring.loop = true;
            ring.positionCount = RingSegments;
            ring.widthMultiplier = RingWidth;
            ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ring.receiveShadows = false;
            ring.sharedMaterial = _ringMaterial;
            ring.enabled = false;
            return ring;
        }
    }
}
