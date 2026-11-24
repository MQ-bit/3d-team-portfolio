using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 광전사 R 광폭화 동안 맨몸에 새겨지는 문신 (BloodSigilDecal 셰이더의 투영 데칼을 몸 부위마다 하나씩).
/// 부위(_parts)마다 단위 큐브를 그 뼈에 붙여, 뼈 둘레의 몸 표면에 문신 무늬를 투영한다. 뼈를 따라 움직이므로 몸이 움직여도 무늬가 미끄러지지 않는다.
/// 투영 상자의 위쪽(투영 축)을 마주 보는 앞뒤 면에 그려지므로, 팔은 서로 수직인 두 축으로 하나씩 붙여 둘레를 덮는다.
/// Play로 몸통부터 팔 끝으로 차례로 디졸브되며 나타나고, Hide로 다시 디졸브되며 서서히 사라진 뒤 스스로 지운다.
/// 판정은 하지 않는다 (BerserkSkill이 Attach·Play·Hide를 부른다).
/// </summary>
public class BerserkTattooVfx : MonoBehaviour
{
    private static readonly int DissolveId = Shader.PropertyToID("_Dissolve");
    private static readonly int AgeId = Shader.PropertyToID("_Age");
    private static readonly int OpacityId = Shader.PropertyToID("_Opacity");

    private enum Projection
    {
        // 뼈 길이 방향에 수직인 뼈의 옆(X)·앞(Z) 축으로 투영한다 (팔·다리)
        BoneRight,
        BoneForward,
        // 캐릭터 정면 방향으로 투영한다 (몸통: 가슴과 등을 한 번에)
        CharacterForward,
        // 어깨 바깥 위쪽(옆 + 위)으로 투영한다 (어깨 문양). 무늬의 위쪽이 캐릭터 정면을 향한다
        ShoulderOut
    }

    [Serializable]
    private struct Part
    {
        [Tooltip("붙일 뼈 이름 (몸 메시의 bones에서 찾는다)")]
        public string Bone;
        [Tooltip("문신 무늬 머티리얼 (BloodSigilDecal 셰이더, Ground Only 끔)")]
        public Material Material;
        [Tooltip("투영 방향")]
        public Projection Axis;
        [Tooltip("상자 크기(m): x = 무늬 가로, y = 투영 깊이, z = 무늬 세로(뼈 길이 방향)")]
        public Vector3 Size;
        [Tooltip("뼈에서 자식 뼈까지 중 상자 가운데 위치 (0 = 뼈, 1 = 자식 뼈)")]
        [Range(0f, 1f)] public float Along;
        [Tooltip("나타나기·사라지기를 이만큼 늦춘다(초). 몸통부터 팔 끝으로 번지게 한다")]
        [Min(0f)] public float Delay;
    }

    [SerializeField] private Part[] _parts;
    [Tooltip("부위 하나가 디졸브로 나타나는 시간(초)")]
    [SerializeField, Min(0.01f)] private float _appearSeconds = 1.2f;
    [Tooltip("부위 하나가 디졸브로 사라지는 시간(초)")]
    [SerializeField, Min(0.01f)] private float _vanishSeconds = 1.5f;

    private readonly List<Renderer> _decals = new();
    private readonly List<float> _delays = new();
    private MaterialPropertyBlock _block;
    private float _startTime;
    private float _hideTime = -1f;

    /// <summary>body(지금 보이는 몸)의 뼈마다 문신 상자를 붙인다. character는 몸통 투영 방향(정면)을 정한다.</summary>
    public void Attach(SkinnedMeshRenderer body, Transform character)
    {
        Mesh cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        foreach (Part part in _parts)
        {
            Transform bone = FindBone(body, part.Bone);
            if (bone == null || part.Material == null)
            {
                continue;
            }

            // 뼈 길이 방향: 자식 뼈 쪽 (없으면 뼈의 위쪽)
            Transform child = bone.childCount > 0 ? bone.GetChild(0) : null;
            Vector3 along = child != null ? child.position - bone.position : bone.up;
            float length = along.magnitude;
            along = length > 0.0001f ? along / length : bone.up;

            Vector3 center = bone.position + along * (length * part.Along);
            Quaternion rotation;
            if (part.Axis == Projection.ShoulderOut)
            {
                // 어깨가 캐릭터의 어느 쪽인지 보고, 그쪽 옆과 위 사이로 투영한다. 무늬 위쪽은 캐릭터 정면
                float side = Mathf.Sign(Vector3.Dot(bone.position - character.position, character.right));
                Vector3 outward = (character.right * side + Vector3.up * 0.9f).normalized;
                rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(character.forward, outward), outward);
            }
            else
            {
                Vector3 axis = part.Axis switch
                {
                    Projection.BoneRight => bone.right,
                    Projection.BoneForward => bone.forward,
                    _ => character.forward
                };
                axis = Vector3.ProjectOnPlane(axis, along);
                if (axis.sqrMagnitude < 0.0001f)
                {
                    axis = Vector3.ProjectOnPlane(character.forward, along);
                }

                // 상자: 위쪽(y) = 투영 축, 앞쪽(z) = 뼈 길이 방향
                rotation = Quaternion.LookRotation(along, axis.normalized);
            }

            var holder = new GameObject($"Tattoo_{part.Bone}_{part.Axis}");
            holder.transform.SetPositionAndRotation(center, rotation);
            holder.transform.SetParent(bone, true);
            Vector3 boneScale = bone.lossyScale;
            holder.transform.localScale = new Vector3(part.Size.x / boneScale.x, part.Size.y / boneScale.y, part.Size.z / boneScale.z);
            holder.AddComponent<MeshFilter>().sharedMesh = cube;
            MeshRenderer decal = holder.AddComponent<MeshRenderer>();
            decal.sharedMaterial = part.Material;
            decal.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            decal.receiveShadows = false;
            _decals.Add(decal);
            _delays.Add(part.Delay);
        }
    }

    /// <summary>디졸브로 나타나기 시작한다.</summary>
    public void Play()
    {
        _block ??= new MaterialPropertyBlock();
        _startTime = Time.time;
        _hideTime = -1f;
        Apply();
    }

    /// <summary>디졸브로 서서히 사라진 뒤 스스로 지운다.</summary>
    public void Hide()
    {
        if (_hideTime < 0f)
        {
            _hideTime = Time.time;
        }
    }

    private void Update()
    {
        if (_block == null)
        {
            return;
        }

        if (!Apply() && _hideTime >= 0f)
        {
            Destroy(gameObject);
        }
    }

    // 부위마다 지금 디졸브 값을 넣는다. 아직 보이는 부위가 있으면 true
    private bool Apply()
    {
        bool anyVisible = false;
        float now = Time.time;
        for (int i = 0; i < _decals.Count; i++)
        {
            Renderer decal = _decals[i];
            if (decal == null)
            {
                continue;
            }

            float shown = Mathf.Clamp01((now - _startTime - _delays[i]) / _appearSeconds);
            if (_hideTime >= 0f)
            {
                // 나타난 만큼에서 시작해 서서히 사라진다 (몸통부터 먼저 사라진다)
                float vanish = Mathf.Clamp01((now - _hideTime - _delays[i] * 0.5f) / _vanishSeconds);
                shown = Mathf.Min(shown, 1f - vanish);
            }

            anyVisible |= shown > 0f || _hideTime < 0f;
            decal.GetPropertyBlock(_block);
            _block.SetFloat(DissolveId, shown);
            _block.SetFloat(AgeId, 0f);
            _block.SetFloat(OpacityId, 1f);
            decal.SetPropertyBlock(_block);
        }

        return anyVisible;
    }

    private void OnDestroy()
    {
        foreach (Renderer decal in _decals)
        {
            if (decal != null)
            {
                Destroy(decal.gameObject);
            }
        }

        _decals.Clear();
    }

    private static Transform FindBone(SkinnedMeshRenderer body, string boneName)
    {
        foreach (Transform bone in body.bones)
        {
            if (bone != null && bone.name == boneName)
            {
                return bone;
            }
        }

        return null;
    }
}
