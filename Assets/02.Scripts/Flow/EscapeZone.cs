using UnityEngine;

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
