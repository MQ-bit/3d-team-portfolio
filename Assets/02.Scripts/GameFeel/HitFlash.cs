using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 적 피격 깜빡임. HitFeedbackHub.Hit을 받아 맞은 적의 메시 렌더러를 HitFlashSeconds(GameFeelData) 동안 흰색 머티리얼로 바꿨다가 되돌린다.
/// 적 프리팹·머티리얼 에셋은 건드리지 않고 렌더러의 머티리얼 배열만 잠깐 바꾼다. 연달아 맞으면 시간만 늘린다.
/// 끝나거나, 적이 꺼지거나(풀 반환), 이 컴포넌트가 꺼지면 반드시 원래 머티리얼로 돌려 놓는다.
/// </summary>
public class HitFlash : MonoBehaviour
{
    private const float DefaultSeconds = 0.1f;

    [Tooltip("HitFlashSeconds를 읽는다. 비어 있으면 0.1초")]
    [SerializeField] private GameConfig _config;
    [Tooltip("피격 순간 덮어씌울 머티리얼 (흰색 Unlit)")]
    [SerializeField] private Material _flashMaterial;

    private sealed class Flashing
    {
        public Renderer[] Renderers;
        public Material[][] Originals;
        public float EndTime;
    }

    private readonly Dictionary<GameObject, Flashing> _flashing = new();
    private readonly List<GameObject> _finished = new();
    private readonly List<Renderer> _renderers = new();
    private float _seconds;

    private void Awake()
    {
        _seconds = _config != null && _config.GameFeel != null ? _config.GameFeel.HitFlashSeconds : DefaultSeconds;
    }

    private void OnEnable()
    {
        HitFeedbackHub.Hit += OnHit;
    }

    private void OnDisable()
    {
        HitFeedbackHub.Hit -= OnHit;
        foreach (Flashing flashing in _flashing.Values)
        {
            Restore(flashing);
        }

        _flashing.Clear();
    }

    private void LateUpdate()
    {
        _finished.Clear();
        foreach (KeyValuePair<GameObject, Flashing> pair in _flashing)
        {
            if (pair.Key == null || !pair.Key.activeInHierarchy || Time.time >= pair.Value.EndTime)
            {
                _finished.Add(pair.Key);
            }
        }

        foreach (GameObject target in _finished)
        {
            Restore(_flashing[target]);
            _flashing.Remove(target);
        }
    }

    private void OnHit(HitReport report)
    {
        if (_flashMaterial == null || report.Result.FinalAmount <= 0f || report.Target is not Component target)
        {
            return;
        }

        GameObject root = target.gameObject;
        if (_flashing.TryGetValue(root, out Flashing flashing))
        {
            flashing.EndTime = Time.time + _seconds;
            return;
        }

        _flashing.Add(root, Begin(root));
    }

    private Flashing Begin(GameObject root)
    {
        _renderers.Clear();
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>())
        {
            // 몸 메시만 깜빡인다 (파티클·선·궤적 렌더러는 그대로)
            if (renderer is MeshRenderer or SkinnedMeshRenderer)
            {
                _renderers.Add(renderer);
            }
        }

        var flashing = new Flashing
        {
            Renderers = _renderers.ToArray(),
            Originals = new Material[_renderers.Count][],
            EndTime = Time.time + _seconds,
        };

        for (int i = 0; i < flashing.Renderers.Length; i++)
        {
            Material[] originals = flashing.Renderers[i].sharedMaterials;
            flashing.Originals[i] = originals;

            var flashes = new Material[originals.Length];
            for (int m = 0; m < flashes.Length; m++)
            {
                flashes[m] = _flashMaterial;
            }

            flashing.Renderers[i].sharedMaterials = flashes;
        }

        return flashing;
    }

    private static void Restore(Flashing flashing)
    {
        for (int i = 0; i < flashing.Renderers.Length; i++)
        {
            if (flashing.Renderers[i] != null)
            {
                flashing.Renderers[i].sharedMaterials = flashing.Originals[i];
            }
        }
    }
}
