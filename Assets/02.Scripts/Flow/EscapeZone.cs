using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker
{
    /// <summary>
    /// 탈출 지점 (JH09-2). 플레이어가 탈출하면 GameEvents.Escaped를 한 번 올린다. 동료가 먼저 들어와도 반응하지 않는다.
    /// 같은 오브젝트에 EscapeHoldout(JH28)이 있으면 이 트리거에 처음 들어올 때 버티기를 시작한다.
    /// 단, 자식에 레버(EscapeLever)가 있으면 버티기는 레버로만 시작한다.
    /// 같은 오브젝트에 EscapeDoor가 있으면 문 앞(이 트리거)은 버티기 시작만 하고, 문이 끝까지 열린 뒤
    /// 문 건너편의 EscapeExit 트리거에 들어가야 탈출한다.
    /// EscapeDoor가 없으면 예전처럼 이 트리거 안에서 탈출한다 (EscapeHoldout도 없으면 들어오는 순간).
    /// 엔딩 컷(JU38)이 붙으면 Escaped 앞에 그쪽을 넣는다.
    /// 문 밖 칸은 플레이어만 간다 (11/26): 동료가 밀려 나가면 문 안쪽으로 되돌린다.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class EscapeZone : MonoBehaviour
    {
        private EscapeHoldout _holdout;
        private EscapeDoor _door;
        private bool _hasLever;
        private bool _isDone;

        private bool IsOpen => _holdout == null || _holdout.IsOpen;

        private void Reset()
        {
            GetComponent<Collider>().isTrigger = true;
        }

        private void Awake()
        {
            TryGetComponent(out _holdout);
            TryGetComponent(out _door);
            _hasLever = GetComponentInChildren<EscapeLever>(true) != null;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!IsPlayer(other))
            {
                return;
            }

            if (!IsOpen)
            {
                if (!_hasLever)
                {
                    _holdout.Begin();
                }

                return;
            }

            if (_door == null)
            {
                Escape();
            }
        }

        // 버티는 동안 지점 안에 서 있다가 열리는 경우: 다시 들어오지 않아도 탈출한다 (문이 없을 때만)
        private void OnTriggerStay(Collider other)
        {
            if (_door == null && _holdout != null && _holdout.IsOpen && IsPlayer(other))
            {
                Escape();
            }
        }

        /// <summary>문 건너편 트리거(EscapeExit)가 부른다. 버티기가 끝나고 문이 다 열렸을 때만 탈출한다.</summary>
        public void TryExit(Collider other)
        {
            if (IsOpen && (_door == null || _door.IsFullyOpen) && IsPlayer(other))
            {
                Escape();
            }
        }

        private void Escape()
        {
            if (_isDone)
            {
                return;
            }

            _isDone = true;
            GameEvents.RaiseEscaped();
        }

        // ---------------------------------------------------------------- 문 밖은 플레이어만 (11/26)
        // 문 밖 한 칸은 NavMesh에서 빼서(DungeonBuilder) 적·동료가 길을 잡지 않는다.
        // 그래도 밀치기·넉백으로 동료가 밀려 나가면 NavMesh 밖에 갇히므로, 문 안쪽으로 되돌린다.
        // 적은 NavMeshAgent라 NavMesh 밖으로 나가지 못한다. 동료는 Party 목록을 직접 돈다 (물리 쿼리 없음).

        // 판정 여유값: 문 평면(로컬 z = 0)에서 이만큼 바깥이면 밖으로 나간 것, 되돌릴 자리는 문 안쪽 이만큼
        private const float OutsideMargin = 0.3f;
        private const float OutsideHalfWidth = 2.5f;
        private const float OutsideDepth = 5f;
        private const float ReturnDepth = 2f;
        private const float ReturnSampleRadius = 3f;
        private const float KeepOutInterval = 0.25f;

        private float _nextKeepOut;

        private void Update()
        {
            // 11/27: 문이 열리는 중(충돌체는 이미 꺼짐)에 탈출 트리거를 지나쳐 버리면 다시 판정되지 않아 엔딩으로 가지 않았다.
            // 다 열린 뒤 플레이어가 문 평면 바깥에 있으면 어디에 있든 탈출시킨다
            if (!_isDone && _door != null && IsOpen && _door.IsFullyOpen && PlayerPastDoor())
            {
                Escape();
            }

            if (Time.time < _nextKeepOut)
            {
                return;
            }

            _nextKeepOut = Time.time + KeepOutInterval;
            IReadOnlyList<PartyMember> members = Party.Members;
            for (int i = 0; i < members.Count; i++)
            {
                PartyMember member = members[i];
                if (member.IsPlayer || member.Object == null || !IsOutside(member.Object.transform.position))
                {
                    continue;
                }

                ReturnInside(member.Object);
            }
        }

        private bool IsOutside(Vector3 world)
        {
            Vector3 local = transform.InverseTransformPoint(world);
            return local.z > OutsideMargin && local.z < OutsideDepth && Mathf.Abs(local.x) < OutsideHalfWidth && Mathf.Abs(local.y) < OutsideDepth;
        }

        // 플레이어가 문 밖 칸(문 평면 바깥 한 칸)에 있는지. 문 밖 칸은 보이지 않는 벽으로 막혀 있다 (DungeonBuilder)
        private bool PlayerPastDoor() =>
            Party.HasPlayer && Party.Player.Object != null && IsOutside(Party.Player.Object.transform.position);

        private void ReturnInside(GameObject member)
        {
            Vector3 inside = transform.TransformPoint(new Vector3(0f, 0f, -ReturnDepth));
            if (!NavMesh.SamplePosition(inside, out NavMeshHit hit, ReturnSampleRadius, NavMesh.AllAreas))
            {
                return;
            }

            if (member.TryGetComponent(out NavMeshAgent agent) && agent.enabled)
            {
                agent.Warp(hit.position);
            }

            if (member.TryGetComponent(out Rigidbody body))
            {
                body.position = hit.position;
                body.linearVelocity = Vector3.zero;
            }

            member.transform.position = hit.position;
        }

        private bool IsPlayer(Collider other)
        {
            if (_isDone || !Party.HasPlayer)
            {
                return false;
            }

            GameObject player = Party.Player.Object;
            return player != null && other.transform.IsChildOf(player.transform);
        }
    }
}
