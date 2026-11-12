using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 탈출 지점 (JH09-2). 플레이어가 트리거에 들어오면 GameEvents.Escaped를 한 번 올린다. 동료가 먼저 들어와도 반응하지 않는다.
    /// 알파에서 탈출구 버티기(JH28)·엔딩 컷(JU38)이 붙으면 Escaped를 바로 올리지 않고 그쪽을 시작하게 바뀐다.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class EscapeZone : MonoBehaviour
    {
        private bool _isDone;

        private void Reset()
        {
            GetComponent<Collider>().isTrigger = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (_isDone || !Party.HasPlayer)
            {
                return;
            }

            GameObject player = Party.Player.Object;
            if (player == null || !other.transform.IsChildOf(player.transform))
            {
                return;
            }

            _isDone = true;
            GameEvents.RaiseEscaped();
        }
    }
}
