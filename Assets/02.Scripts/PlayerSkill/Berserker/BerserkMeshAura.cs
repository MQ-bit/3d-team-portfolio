using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 광전사 R 광폭화 오라: 캐릭터 몸 표면에서 붉은 기운 입자를 뿜어 몸 윤곽을 따라 반투명하게 감싼다.
/// 입자 모양(Shape)은 몸 메시를 쓴다. 몸 메시는 읽기 전용이라 그대로 쓸 수 없어,
/// 지금 자세를 읽을 수 있는 메시로 BakeInterval마다 구워(BakeMesh) 자식 파티클 시스템들의 Shape(Mesh)에 넣는다.
/// 어깨 등 지정한 뼈(_ventBones)에는 붉은 증기를 띄엄띄엄 뿜는 분출구(_ventTemplate 복제)를 붙인다.
/// Bind로 몸(SkinnedMeshRenderer)에 붙이고, Stop으로 방출을 멈춰 남은 입자가 사라진 뒤 스스로 지운다.
/// </summary>
public class BerserkMeshAura : MonoBehaviour
{
    // 몸 자세를 다시 굽는 간격(초). 입자는 수명이 짧아 이 간격이면 윤곽이 자세를 따라간다 (연출 파라미터)
    private const float BakeInterval = 0.1f;

    [Tooltip("남은 입자가 사라질 때까지 기다린 뒤 지우는 시간(초)")]
    [SerializeField, Min(0f)] private float _fadeSeconds = 0.8f;
    [Tooltip("뼈에 붙여 붉은 증기를 뿜는 분출구 원본 (꺼 둔 자식 파티클 시스템). 몸 메시 모양을 쓰지 않는다")]
    [SerializeField] private ParticleSystem _ventTemplate;
    [Tooltip("분출구를 붙일 뼈 이름 (몸 메시의 bones에서 찾는다)")]
    [SerializeField] private string[] _ventBones = { "upperarm.l", "upperarm.r", "chest" };
    [Tooltip("분출구를 뼈에서 이만큼 띄운다 (뼈 로컬, m)")]
    [SerializeField] private Vector3 _ventOffset = new(0f, 0.15f, 0f);

    private readonly List<ParticleSystem> _systems = new();
    private readonly List<ParticleSystem> _vents = new();
    private SkinnedMeshRenderer _body;
    private Mesh _baked;
    private float _nextBake;

    /// <summary>body 표면에서 입자를 뿜기 시작한다.</summary>
    public void Bind(SkinnedMeshRenderer body)
    {
        _body = body;
        _baked ??= new Mesh { name = "BerserkMeshAura" };
        GetComponentsInChildren(_systems);

        // 몸과 같은 공간에 두어 구운 메시(몸 로컬 좌표)가 몸 위치에 맞게 놓이게 한다
        transform.SetParent(body.transform, false);
        transform.localPosition = Vector3.zero;
        transform.localRotation = Quaternion.identity;
        transform.localScale = Vector3.one;

        Bake();
        foreach (ParticleSystem system in _systems)
        {
            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Mesh;
            shape.mesh = _baked;
            system.Play();
        }

        AttachVents(body);
    }

    /// <summary>방출을 멈추고, 남은 입자가 사라진 뒤 지운다.</summary>
    public void Stop()
    {
        _body = null;
        transform.SetParent(null, true);
        foreach (ParticleSystem system in _systems)
        {
            system.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }

        foreach (ParticleSystem vent in _vents)
        {
            if (vent != null)
            {
                vent.transform.SetParent(transform, true);
                vent.Stop(false, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        _vents.Clear();
        // 증기는 오라 입자보다 오래 남으므로 증기가 다 사라질 때까지 기다린다
        float wait = _fadeSeconds;
        if (_ventTemplate != null)
        {
            wait = Mathf.Max(wait, _ventTemplate.main.startLifetime.constantMax);
        }

        Destroy(gameObject, wait);
    }

    private void LateUpdate()
    {
        // 분출구는 뼈를 따라 움직이되 증기는 늘 위로 솟게 한다
        foreach (ParticleSystem vent in _vents)
        {
            if (vent != null)
            {
                vent.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
            }
        }

        if (_body == null || Time.time < _nextBake)
        {
            return;
        }

        Bake();
    }

    // 지정한 뼈마다 분출구를 하나씩 붙인다. 뼈마다 뿜는 박자가 겹치지 않게 시작을 조금씩 늦춘다
    private void AttachVents(SkinnedMeshRenderer body)
    {
        if (_ventTemplate == null || _ventBones == null)
        {
            return;
        }

        for (int i = 0; i < _ventBones.Length; i++)
        {
            Transform bone = FindBone(body, _ventBones[i]);
            if (bone == null)
            {
                continue;
            }

            ParticleSystem vent = Instantiate(_ventTemplate, bone);
            vent.gameObject.SetActive(true);
            vent.transform.localPosition = _ventOffset;
            vent.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
            ParticleSystem.MainModule main = vent.main;
            main.startDelay = Random.Range(0f, 0.5f);
            vent.Play();
            _vents.Add(vent);
        }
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

    private void Bake()
    {
        _nextBake = Time.time + BakeInterval;
        if (_body != null && _body.enabled)
        {
            // 크기를 빼고 구워 몸 오브젝트의 크기(광폭화로 커진 모델)는 Shape가 따라가게 한다 (파티클 Scaling Mode = Shape)
            _body.BakeMesh(_baked, false);
        }
    }

    private void OnDestroy()
    {
        if (_baked != null)
        {
            Destroy(_baked);
        }
    }
}
