using UnityEngine;

namespace BoneBreaker
{
    /// <summary>플레이어 자신에게 찍는 핑의 대상. 플레이어 코드를 건드리지 않도록 필요할 때 붙인다.</summary>
    [DisallowMultipleComponent]
    public class PlayerPingTarget : MonoBehaviour, IPingTarget
    {
        public PingTargetKind PingKind => PingTargetKind.Self;
        public string PingName => "나";
        public bool IsPingAlive => true;
        public Transform PingTransform => transform;

        public static IPingTarget For(GameObject player)
        {
            return player.TryGetComponent(out PlayerPingTarget existing) ? existing : player.AddComponent<PlayerPingTarget>();
        }
    }
}
