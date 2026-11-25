using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 충돌체 없는 기본 도형(큐브·원기둥 등) 조각을 만든다. 연출용 모양(감옥 자물쇠·창살)에 쓴다.
    /// GameObject.CreatePrimitive는 충돌체를 붙이고, Destroy로 지워도 프레임 끝까지 남는다.
    /// 던전은 감옥을 만든 같은 프레임에 충돌체로 길찾기 지도를 굽기 때문에 그 사이 충돌체가 길을 막았다 (11/24 감옥 갇힘 문제).
    /// 그래서 처음부터 메시와 렌더러만 붙인다.
    /// </summary>
    public static class VisualPrimitive
    {
        private static readonly Dictionary<PrimitiveType, Mesh> Meshes = new Dictionary<PrimitiveType, Mesh>();

        public static MeshRenderer Create(PrimitiveType type, Transform parent, Vector3 localPosition, Quaternion localRotation, Vector3 localScale, Material material)
        {
            var part = new GameObject(type.ToString());
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPosition;
            part.transform.localRotation = localRotation;
            part.transform.localScale = localScale;
            part.AddComponent<MeshFilter>().sharedMesh = GetMesh(type);
            MeshRenderer renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return renderer;
        }

        // 도형 메시는 한 번만 꺼내 둔다 (임시 도형은 바로 지워 충돌체가 남지 않게 한다)
        private static Mesh GetMesh(PrimitiveType type)
        {
            if (Meshes.TryGetValue(type, out Mesh mesh) && mesh != null)
            {
                return mesh;
            }

            var temp = GameObject.CreatePrimitive(type);
            mesh = temp.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(temp);
            Meshes[type] = mesh;
            return mesh;
        }
    }
}
