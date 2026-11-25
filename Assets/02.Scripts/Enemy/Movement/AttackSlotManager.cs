using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 대상(플레이어·동료)마다 공격 자리(슬롯)를 나눠 준다 (HJ07). 슬롯을 받은 적만 대상에게 붙어 때리고,
    /// 나머지는 바깥 원에서 기다린다. 그래서 Minion이 한쪽에 뭉치거나 대상을 밀어내지 않는다.
    /// 다른 사람 프리팹을 고치지 않도록 대상에 컴포넌트를 붙이지 않고 여기서 Dictionary로 관리한다.
    /// 슬롯 위치는 대상 둘레 반지름 SpawnTableData.AttackSlotRadius 원 위, 월드 기준 같은 간격(5개면 72°). 대상이 돌아도 슬롯은 돌지 않는다.
    /// 슬롯 수·반지름은 SpawnDirector가 시작할 때 SpawnTableData에서 넣는다(Configure). 넣기 전에는 슬롯을 나눠 주지 않는다.
    /// 11/25 자리와 공격 권한 나누기: 슬롯은 '서는 자리'만 정하고, 때릴 권한은 공격 토큰으로 따로 센다.
    /// 대상마다 동시에 기본 공격 중인 적은 슬롯 수(AttackSlotsPerTarget)까지. 공격 거리 안이면 슬롯이 없는 적(대기자)도 토큰을 받아 때린다.
    /// 토큰은 공격을 시작할 때 받고 AttackState가 끝날 때(Exit) 돌려준다. 그래서 포위를 뚫고 대기자 옆을 지나가면 그 대기자가 때린다.
    /// </summary>
    public static class AttackSlotManager
    {
        // 슬롯 자리가 이 거리 안에 NavMesh가 없으면(벽·낭떠러지 너머) 나눠 주지 않는다
        private const float NavMeshCheckRadius = 0.3f;

        // 대상 → 슬롯별 주인 (null = 빈 슬롯). 대상이 처음 노려질 때 만든다
        private static readonly Dictionary<GameObject, EnemyController[]> Rings = new Dictionary<GameObject, EnemyController[]>();
        // 대상 → 지금 기본 공격 중(토큰을 가진) 적 수
        private static readonly Dictionary<GameObject, int> AttackTokens = new Dictionary<GameObject, int>();
        // 0 = 아직 SpawnTableData에서 받지 않음
        private static int _slotsPerTarget;
        private static float _slotRadius;
        private static bool _warnedNotConfigured;

        public static int SlotsPerTarget => _slotsPerTarget;
        /// <summary>대상 둘레 슬롯 원의 반지름(m). SpawnTableData.AttackSlotRadius.</summary>
        public static float SlotRadius => _slotRadius;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Rings.Clear();
            AttackTokens.Clear();
            _slotsPerTarget = 0;
            _slotRadius = 0f;
            _warnedNotConfigured = false;
        }

        /// <summary>SpawnDirector가 시작할 때 부른다. 슬롯 수와 반지름을 SpawnTableData에서 넣는다.</summary>
        public static void Configure(SpawnTableData table)
        {
            _slotRadius = table.AttackSlotRadius;
            SetSlotsPerTarget(table.AttackSlotsPerTarget);
        }

        /// <summary>
        /// SpawnDirector가 시작할 때 SpawnTableData.AttackSlotsPerTarget을 넣는다.
        /// 이미 나눠 준 슬롯이 있으면 개수를 바꾸지 않는다 (나눠 준 번호가 어긋나지 않게).
        /// </summary>
        public static void SetSlotsPerTarget(int count)
        {
            if (count < 1)
            {
                Debug.LogWarning($"[AttackSlotManager] 슬롯 수 {count}는 쓸 수 없어 {_slotsPerTarget}개를 유지합니다.");
                return;
            }

            if (count == _slotsPerTarget)
                return;

            foreach (EnemyController[] ring in Rings.Values)
            {
                if (CountOwners(ring) > 0)
                {
                    Debug.LogWarning("[AttackSlotManager] 이미 쓰는 슬롯이 있어 슬롯 수를 바꾸지 않습니다.");
                    return;
                }
            }

            Rings.Clear();
            _slotsPerTarget = count;
        }

        /// <summary>
        /// target의 빈 슬롯 중 enemy에게 가장 가까운 것을 준다. 이미 가진 슬롯이 있으면 그 번호를 돌려준다.
        /// 걸어갈 수 없는 자리(NavMesh 밖)는 건너뛴다. 줄 슬롯이 없으면 false.
        /// </summary>
        public static bool TryAcquire(EnemyController enemy, GameObject target, out int slotIndex)
        {
            slotIndex = -1;
            if (enemy == null || target == null)
                return false;
            if (_slotsPerTarget < 1)
            {
                if (!_warnedNotConfigured)
                {
                    _warnedNotConfigured = true;
                    Debug.LogWarning("[AttackSlotManager] 슬롯 수가 정해지지 않아(SpawnDirector의 SpawnTable 없음) 슬롯을 나눠 주지 않습니다.");
                }

                return false;
            }

            EnemyController[] ring = GetOrCreateRing(target);
            Vector3 center = target.transform.position;
            Vector3 self = enemy.transform.position;
            float bestSqr = float.MaxValue;

            for (int i = 0; i < ring.Length; i++)
            {
                if (ring[i] == enemy)
                {
                    slotIndex = i;
                    return true;
                }

                if (ring[i] != null)
                    continue;

                Vector3 slotPosition = GetSlotPosition(center, i, ring.Length);
                Vector3 offset = slotPosition - self;
                offset.y = 0f;
                float sqr = offset.sqrMagnitude;
                if (sqr < bestSqr && NavMesh.SamplePosition(slotPosition, out _, NavMeshCheckRadius, NavMesh.AllAreas))
                {
                    bestSqr = sqr;
                    slotIndex = i;
                }
            }

            if (slotIndex < 0)
                return false;

            ring[slotIndex] = enemy;
            return true;
        }

        /// <summary>
        /// target을 지금 때리는 적이 슬롯 수보다 적으면 토큰 하나를 준다. counted가 true면 돌려줄 때 ReturnAttackToken을 불러야 한다.
        /// 슬롯 수가 정해지지 않았으면(SpawnTable 없음) 막지 않고 세지도 않는다 (counted false).
        /// </summary>
        public static bool TryTakeAttackToken(GameObject target, out bool counted)
        {
            counted = false;
            if (target == null)
                return false;
            if (_slotsPerTarget < 1)
                return true;

            AttackTokens.TryGetValue(target, out int used);
            if (used >= _slotsPerTarget)
                return false;

            AttackTokens[target] = used + 1;
            counted = true;
            return true;
        }

        /// <summary>TryTakeAttackToken으로 받은(counted) 토큰을 돌려준다.</summary>
        public static void ReturnAttackToken(GameObject target)
        {
            // target이 파괴됐어도 키는 남아 있을 수 있어 ReferenceEquals로 본다
            if (ReferenceEquals(target, null) || !AttackTokens.TryGetValue(target, out int used))
                return;

            if (used <= 1)
                AttackTokens.Remove(target);
            else
                AttackTokens[target] = used - 1;
        }

        /// <summary>enemy가 가진 슬롯이 맞을 때만 비운다. 이미 비었거나 다른 적의 것이면 아무것도 안 한다.</summary>
        public static void Release(EnemyController enemy, GameObject target, int slotIndex)
        {
            // target이 파괴됐으면 ring을 찾을 수 없다. Unity의 == null은 파괴된 키도 걸러낸다
            if (enemy == null || ReferenceEquals(target, null))
                return;
            if (!Rings.TryGetValue(target, out EnemyController[] ring))
                return;
            if (slotIndex < 0 || slotIndex >= ring.Length || ring[slotIndex] != enemy)
                return;

            ring[slotIndex] = null;
        }

        /// <summary>슬롯의 월드 위치 (높이는 대상과 같다).</summary>
        public static Vector3 GetSlotPosition(GameObject target, int slotIndex)
        {
            int count = Rings.TryGetValue(target, out EnemyController[] ring) ? ring.Length : _slotsPerTarget;
            return GetSlotPosition(target.transform.position, slotIndex, count);
        }

        /// <summary>디버그·테스트용: target의 슬롯 중 주인이 있는 수.</summary>
        public static int CountUsed(GameObject target)
        {
            return target != null && Rings.TryGetValue(target, out EnemyController[] ring) ? CountOwners(ring) : 0;
        }

        /// <summary>EnemyPool의 OnDrawGizmos가 부른다. 초록 = 빈 슬롯, 빨강 = 사용 중, 노랑 = 대기 원.</summary>
        public static void DrawGizmos(float waitRadiusMin, float waitRadiusMax)
        {
            foreach (KeyValuePair<GameObject, EnemyController[]> pair in Rings)
            {
                if (pair.Key == null)
                    continue;

                Vector3 center = pair.Key.transform.position;
                EnemyController[] ring = pair.Value;
                for (int i = 0; i < ring.Length; i++)
                {
                    Gizmos.color = ring[i] != null ? Color.red : Color.green;
                    Gizmos.DrawWireSphere(GetSlotPosition(center, i, ring.Length), 0.25f);
                }

                Gizmos.color = Color.yellow;
                DrawCircle(center, waitRadiusMin);
                DrawCircle(center, waitRadiusMax);
            }
        }

        private static EnemyController[] GetOrCreateRing(GameObject target)
        {
            if (!Rings.TryGetValue(target, out EnemyController[] ring))
            {
                ring = new EnemyController[_slotsPerTarget];
                Rings.Add(target, ring);
            }

            // 풀로 돌아가며 Release를 못 한 주인이 있으면(예외 등) 자리를 비운다
            for (int i = 0; i < ring.Length; i++)
            {
                if (ring[i] != null && !ring[i].isActiveAndEnabled)
                    ring[i] = null;
            }

            return ring;
        }

        private static Vector3 GetSlotPosition(Vector3 center, int slotIndex, int count)
        {
            float angle = slotIndex * (2f * Mathf.PI / count);
            return center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * _slotRadius;
        }

        private static int CountOwners(EnemyController[] ring)
        {
            int count = 0;
            for (int i = 0; i < ring.Length; i++)
            {
                if (ring[i] != null)
                    count++;
            }

            return count;
        }

        private static void DrawCircle(Vector3 center, float radius)
        {
            const int segments = 32;
            Vector3 previous = center + new Vector3(radius, 0f, 0f);
            for (int i = 1; i <= segments; i++)
            {
                float angle = i * (2f * Mathf.PI / segments);
                Vector3 next = center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                Gizmos.DrawLine(previous, next);
                previous = next;
            }
        }
    }
}
