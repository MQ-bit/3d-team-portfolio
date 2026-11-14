using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 탈출 지점 (JH09-2). 플레이어가 트리거에 들어오면 GameEvents.Escaped를 한 번 올린다. 동료가 먼저 들어와도 반응하지 않는다.
    /// 같은 오브젝트에 EscapeHoldout(JH28)이 있으면 처음 들어올 때 버티기를 시작하고, 열린 뒤 플레이어가 지점 안에 있을 때 탈출한다.
    /// EscapeHoldout이 없으면(고정 맵 등) 들어오는 순간 바로 탈출한다. 엔딩 컷(JU38)이 붙으면 Escaped 앞에 그쪽을 넣는다.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class EscapeZone : MonoBehaviour
    {
        private EscapeHoldout _holdout;
        private bool _isDone;

        private void Reset()
        {
            GetComponent<Collider>().isTrigger = true;
        }

        private void Awake()
        {
            TryGetComponent(out _holdout);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!IsPlayer(other))
            {
                return;
            }

            if (_holdout != null && !_holdout.IsOpen)
            {
                _holdout.Begin();
                return;
            }

            Escape();
        }

        // 버티는 동안 지점 안에 서 있다가 열리는 경우: 다시 들어오지 않아도 탈출한다
        private void OnTriggerStay(Collider other)
        {
            if (_holdout != null && _holdout.IsOpen && IsPlayer(other))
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
