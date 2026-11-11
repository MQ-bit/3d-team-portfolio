using UnityEngine;

namespace BoneBreaker.Prototype
{
    /// <summary>핑 대상 '기믹'(감옥·막힌 벽·탈출구) 자리 표시용.</summary>
    public class ProtoGimmick : MonoBehaviour, IPingTarget
    {
        [SerializeField] private string _displayName = "문";

        public PingTargetKind PingKind => PingTargetKind.Gimmick;
        public string PingName => _displayName;
        public bool IsPingAlive => true;
        public Transform PingTransform => transform;
    }
}
