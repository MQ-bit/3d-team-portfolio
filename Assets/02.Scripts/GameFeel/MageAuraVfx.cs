using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 캐릭터 몸에 일렁이는 마법 오라. Show로 켜고 Hide로 끈다 (마법 준비 중에만 켠다).
/// 캐릭터의 메시를 오라 셰이더(AuraShell)로 한 번 더 그리는 껍질을 처음에 만들어 둔다.
/// 스킨 메시는 같은 뼈를 쓰는 SkinnedMeshRenderer를, 손에 든 무기 같은 일반 메시는 MeshRenderer를 같은 자리에 붙인다.
/// 원래 렌더러의 머티리얼은 건드리지 않는다 (피격 번쩍임 HitFlash가 머티리얼을 바꿔 끼우므로 겹치지 않게).
/// 켜질 때는 서서히 진해지고, 꺼질 때는 불씨를 한 번 터뜨리며 흩어진다.
/// </summary>
public class MageAuraVfx : MonoBehaviour
{
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");

    [SerializeField] private Material _auraMaterial;
    [Tooltip("몸 주위로 피어오르는 불씨 (Looping, 켜고 끈다)")]
    [SerializeField] private ParticleSystem _embers;
    [SerializeField] private float _fadeInSeconds = 0.15f;
    [SerializeField] private float _fadeOutSeconds = 0.2f;
    [SerializeField] private int _scatterCount = 24;

    private readonly List<Renderer> _shells = new();
    // 껍질마다의 원본. 원본이 꺼져 있으면(예: 다 쓴 마법 구슬) 껍질도 그리지 않는다
    private readonly List<Renderer> _sources = new();
    private Material _material;
    private float _intensity;
    private float _target;

    private void Start()
    {
        _material = new Material(_auraMaterial);
        _material.SetFloat(IntensityId, 0f);

        // 껍질을 만들기 전에 원본 목록을 먼저 뽑아 둔다 (만든 껍질이 다시 잡히지 않게)
        var sources = new List<Renderer>();
        foreach (Renderer source in GetComponentsInChildren<Renderer>(true))
        {
            if (source is SkinnedMeshRenderer || source is MeshRenderer)
            {
                sources.Add(source);
            }
        }

        foreach (Renderer source in sources)
        {
            Renderer shell = CreateShell(source);
            if (shell != null)
            {
                shell.enabled = false;
                _shells.Add(shell);
                _sources.Add(source);
            }
        }
    }

    private void OnDisable()
    {
        _intensity = 0f;
        _target = 0f;
        Apply();
        if (_embers != null)
        {
            _embers.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }

    private void OnDestroy()
    {
        Destroy(_material);
    }

    public void Show()
    {
        _target = 1f;
        if (_embers != null)
        {
            _embers.Play(true);
        }
    }

    /// <summary>오라를 거둔다. aborted면 더 빨리 꺼진다.</summary>
    public void Hide(bool aborted)
    {
        if (_target <= 0f)
        {
            return;
        }

        _target = 0f;
        if (_embers != null)
        {
            _embers.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            _embers.Emit(aborted ? _scatterCount / 2 : _scatterCount);
        }
    }

    private void Update()
    {
        float seconds = _target > _intensity ? _fadeInSeconds : _fadeOutSeconds;
        _intensity = Mathf.MoveTowards(_intensity, _target, Time.deltaTime / Mathf.Max(0.01f, seconds));
        Apply();
    }

    private void Apply()
    {
        if (_material == null)
        {
            return;
        }

        _material.SetFloat(IntensityId, _intensity);
        bool visible = _intensity > 0.001f;
        for (int i = 0; i < _shells.Count; i++)
        {
            Renderer shell = _shells[i];
            Renderer source = _sources[i];
            bool show = visible && source != null && source.enabled;
            if (shell != null && shell.enabled != show)
            {
                shell.enabled = show;
            }
        }
    }

    private Renderer CreateShell(Renderer source)
    {
        var go = new GameObject(source.name + "_Aura");
        go.transform.SetParent(source.transform, false);

        if (source is SkinnedMeshRenderer skinned)
        {
            if (skinned.sharedMesh == null)
            {
                Destroy(go);
                return null;
            }

            SkinnedMeshRenderer shell = go.AddComponent<SkinnedMeshRenderer>();
            shell.sharedMesh = skinned.sharedMesh;
            shell.bones = skinned.bones;
            shell.rootBone = skinned.rootBone;
            shell.localBounds = skinned.localBounds;
            shell.sharedMaterials = Fill(skinned.sharedMesh.subMeshCount);
            shell.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            shell.receiveShadows = false;
            return shell;
        }

        if (!source.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null)
        {
            Destroy(go);
            return null;
        }

        go.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
        MeshRenderer meshShell = go.AddComponent<MeshRenderer>();
        meshShell.sharedMaterials = Fill(filter.sharedMesh.subMeshCount);
        meshShell.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        meshShell.receiveShadows = false;
        return meshShell;
    }

    private Material[] Fill(int count)
    {
        var materials = new Material[Mathf.Max(1, count)];
        for (int i = 0; i < materials.Length; i++)
        {
            materials[i] = _material;
        }

        return materials;
    }
}
