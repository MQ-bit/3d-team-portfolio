using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 순간이동 출발 지점에 남는 잔상. 캐릭터의 몸 메시를 그 자세 그대로 복사해 단색 발광으로 보여 주고 서서히 흐려져서 사라진다.
    /// shortcut: 순간이동 한 번에 한 번 복사한다 (쿨타임 1.5초). 연속으로 자주 쓰는 스킬이 되면 풀링한다.
    /// </summary>
    public class Afterimage : MonoBehaviour
    {
        private readonly List<Mesh> _bakedMeshes = new();
        private Material _material;
        private Color _color;
        private float _duration;
        private float _startTime;

        /// <summary>character의 지금 모습을 offset만큼 옮긴 자리에 잔상으로 남긴다. source는 입자용 가산 발광 재질이다.</summary>
        public static void Spawn(Transform character, Vector3 offset, Material source, Color color, float duration)
        {
            if (source == null)
                return;

            Afterimage ghost = new GameObject("Afterimage").AddComponent<Afterimage>();
            ghost._material = new Material(source);
            ghost._material.SetTexture("_BaseMap", null);
            ghost._color = color;
            ghost._duration = Mathf.Max(duration, 0.05f);
            ghost._startTime = Time.time;
            ghost.transform.position = offset;

            foreach (Renderer r in character.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled)
                    continue;

                Mesh mesh;
                Vector3 scale = Vector3.one;
                if (r is SkinnedMeshRenderer skinned)
                {
                    mesh = new Mesh();
                    skinned.BakeMesh(mesh, true);   // 스케일을 메시에 굽는다
                    ghost._bakedMeshes.Add(mesh);
                }
                else if (r is MeshRenderer && r.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null)
                {
                    mesh = filter.sharedMesh;
                    scale = r.transform.lossyScale;
                }
                else
                {
                    continue;
                }

                var part = new GameObject("part");
                part.transform.SetParent(ghost.transform, false);
                part.transform.SetPositionAndRotation(r.transform.position + offset, r.transform.rotation);
                part.transform.localScale = scale;
                part.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer meshRenderer = part.AddComponent<MeshRenderer>();
                meshRenderer.sharedMaterial = ghost._material;
                meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                meshRenderer.receiveShadows = false;
            }
        }

        private void Update()
        {
            float t = (Time.time - _startTime) / _duration;
            if (t >= 1f)
            {
                Destroy(gameObject);
                return;
            }

            float fade = (1f - t) * (1f - t);
            Color c = _color;
            c.a *= fade;
            _material.SetColor("_BaseColor", c);
        }

        private void OnDestroy()
        {
            foreach (Mesh mesh in _bakedMeshes)
                Destroy(mesh);
            if (_material != null)
                Destroy(_material);
        }
    }
}
