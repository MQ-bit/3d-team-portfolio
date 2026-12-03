using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 순간이동·도약 자리에 남는 잔상. 캐릭터의 몸 메시를 그 자세 그대로 복사해 단색 발광으로 보여 주고 서서히 흐려져서 사라진다.
    /// 쌍석궁 도약은 0.03초마다 잔상을 남기므로, 다 사라진 잔상은 지우지 않고 모아 두었다가 오브젝트·재질·메시를 다시 쓴다.
    /// </summary>
    public class Afterimage : MonoBehaviour
    {
        private sealed class Part
        {
            public GameObject Object;
            public MeshFilter Filter;
            public Mesh Baked;   // 스킨 메시를 구울 때만 만든다. 다시 쓸 때 같은 메시에 덮어 굽는다
        }

        // 씬이 바뀌면 모아 둔 잔상도 함께 파괴된다. 꺼낼 때 살아 있는지 확인한다
        private static readonly Stack<Afterimage> Pool = new();
        private static readonly List<Renderer> Renderers = new();

        private readonly List<Part> _parts = new();
        private Material _material;
        private Material _source;
        private Color _color;
        private float _duration;
        private float _startTime;

        /// <summary>character의 지금 모습을 offset만큼 옮긴 자리에 잔상으로 남긴다. source는 입자용 가산 발광 재질이다.</summary>
        public static void Spawn(Transform character, Vector3 offset, Material source, Color color, float duration)
        {
            if (source == null)
                return;

            Afterimage ghost = Take();
            ghost.SetMaterial(source);
            ghost._color = color;
            ghost._duration = Mathf.Max(duration, 0.05f);
            ghost._startTime = Time.time;
            ghost.transform.position = offset;
            ghost._material.SetColor("_BaseColor", color);

            int used = 0;
            character.GetComponentsInChildren(Renderers);
            foreach (Renderer r in Renderers)
            {
                if (!r.enabled)
                    continue;

                var skinned = r as SkinnedMeshRenderer;
                Mesh shared = null;
                if (skinned == null && !(r is MeshRenderer && r.TryGetComponent(out MeshFilter filter) && (shared = filter.sharedMesh) != null))
                    continue;

                Part part = ghost.PartAt(used++);
                Vector3 scale = Vector3.one;
                if (skinned != null)
                {
                    part.Baked ??= new Mesh();
                    skinned.BakeMesh(part.Baked, true);   // 스케일을 메시에 굽는다
                    shared = part.Baked;
                }
                else
                {
                    scale = r.transform.lossyScale;
                }

                part.Filter.sharedMesh = shared;
                part.Object.transform.SetPositionAndRotation(r.transform.position + offset, r.transform.rotation);
                part.Object.transform.localScale = scale;
                part.Object.SetActive(true);
            }

            Renderers.Clear();
            for (int i = used; i < ghost._parts.Count; i++)
                ghost._parts[i].Object.SetActive(false);

            ghost.gameObject.SetActive(true);
        }

        private static Afterimage Take()
        {
            while (Pool.Count > 0)
            {
                Afterimage pooled = Pool.Pop();
                if (pooled != null)
                    return pooled;
            }

            var created = new GameObject("Afterimage");
            created.SetActive(false);
            return created.AddComponent<Afterimage>();
        }

        // 잔상마다 재질 하나를 갖는다(색이 따로 흐려져야 한다). 다른 원본 재질로 다시 쓰일 때만 새로 만든다
        private void SetMaterial(Material source)
        {
            if (_source == source && _material != null)
                return;

            if (_material != null)
                Destroy(_material);

            _source = source;
            _material = new Material(source);
            _material.SetTexture("_BaseMap", null);
            foreach (Part part in _parts)
                part.Object.GetComponent<MeshRenderer>().sharedMaterial = _material;
        }

        private Part PartAt(int index)
        {
            if (index < _parts.Count)
                return _parts[index];

            var part = new Part { Object = new GameObject("part") };
            part.Object.transform.SetParent(transform, false);
            part.Filter = part.Object.AddComponent<MeshFilter>();
            MeshRenderer meshRenderer = part.Object.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = _material;
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            _parts.Add(part);
            return part;
        }

        private void Update()
        {
            float t = (Time.time - _startTime) / _duration;
            if (t >= 1f)
            {
                gameObject.SetActive(false);
                Pool.Push(this);
                return;
            }

            float fade = (1f - t) * (1f - t);
            Color c = _color;
            c.a *= fade;
            _material.SetColor("_BaseColor", c);
        }

        private void OnDestroy()
        {
            foreach (Part part in _parts)
            {
                if (part.Baked != null)
                    Destroy(part.Baked);
            }

            if (_material != null)
                Destroy(_material);
        }
    }
}
