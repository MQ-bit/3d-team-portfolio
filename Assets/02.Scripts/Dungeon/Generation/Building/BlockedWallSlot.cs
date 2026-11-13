using UnityEngine;

namespace BoneBreaker.Generation
{
    /// <summary>
    /// 막힌 벽 기믹(JH27)이 들어갈 자리. 생성기가 메인 길의 막힌 벽 경계(열린 면) 가운데에 놓는다.
    /// +Z(forward)가 메인 길 진행 방향(벽 너머)이다. 지금은 길이 열려 있고 표시만 한다.
    /// 기믹을 붙일 때: DungeonKit.GimmickWall에 프리팹을 넣으면 이 자리에 생성된다.
    /// 벽이 길을 막게 되면 NavMesh도 막아야 하므로, 프리팹에 NavMeshObstacle(carve)을 달고 열릴 때 끈다.
    /// </summary>
    public class BlockedWallSlot : MonoBehaviour
    {
        public Dir Forward { get; private set; }
        public int WidthTiles { get; private set; }
        /// <summary>막아야 할 폭 (m).</summary>
        public float Width { get; private set; }

        public void Init(Dir forward, int widthTiles, float tileSize)
        {
            Forward = forward;
            WidthTiles = widthTiles;
            Width = widthTiles * tileSize;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.25f, 0.2f, 0.8f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(Vector3.up * 2f, new Vector3(Width, 4f, 0.6f));
            Gizmos.DrawLine(Vector3.up * 0.2f, Vector3.up * 0.2f + Vector3.forward * 2f);
        }
    }
}
