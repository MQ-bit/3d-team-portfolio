using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 창살 위를 감싸는 벽 띠 (11/26 송재현). 습격 방 출구 철창(RaidGate)과 막힌 벽(GimmickWall)의 창살 위쪽(3~4m)에
    /// 주변 벽과 같은 벽 메시를 얇게 둬서, 감옥 문처럼 창살이 벽 구멍 안에 있는 것으로 보이게 한다.
    /// 창살 판은 바닥부터 벽 꼭대기(4m)까지라 올라갈 때 이 띠 속으로 들어가 사라지는 것처럼 보인다 (창살 코드는 그대로).
    /// 충돌체가 없어 길·NavMesh에 영향이 없다 (3m 위). 폭이 여러 칸이면 Fit(폭)으로 칸마다 이어 붙인 메시로 바꾼다.
    /// 이 오브젝트의 MeshFilter에 벽 한 칸(4m) 메시를 넣어 둔다. 높이·두께는 Transform(위치 y, 크기 y)으로 정한다 (연출 값).
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class GateLintel : MonoBehaviour
    {
        /// <summary>열린 면 폭(m)에 맞춰 벽 한 칸 메시를 칸마다 이어 붙인다.</summary>
        public void Fit(float width)
        {
            MeshFilter filter = GetComponent<MeshFilter>();
            Mesh cell = filter.sharedMesh;
            if (cell == null || width <= 0f)
            {
                return;
            }

            float cellWidth = Mathf.Max(0.01f, cell.bounds.size.x);
            int count = Mathf.Max(1, Mathf.RoundToInt(width / cellWidth));
            if (count == 1)
            {
                return;
            }

            var parts = new CombineInstance[count];
            for (int i = 0; i < count; i++)
            {
                float x = (i + 0.5f - count * 0.5f) * cellWidth - cell.bounds.center.x;
                parts[i] = new CombineInstance { mesh = cell, transform = Matrix4x4.Translate(new Vector3(x, 0f, 0f)) };
            }

            var combined = new Mesh { name = cell.name + "_x" + count };
            combined.CombineMeshes(parts, true, true);
            filter.sharedMesh = combined;
        }
    }
}
