using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 적이 죽을 때 검게 타들어 가며 사라지는 연출. 몸이 아래에서 위로(노이즈를 섞어) 디졸브되고, 경계는 검게 그을리며
/// 끝에 어두운 불씨가 빛나고, 몸에서 검은 재와 불씨 입자가 날린다.
///
/// 사용법 (적 코드는 고칠 필요 없다):
///   1) 프리팹 VFX_DeathDissolve를 죽는 적의 자식으로 만든다:  Instantiate(prefab, enemy.transform);
///      켜지는 순간 부모(적)의 렌더러를 찾아 _duration초 동안 태워 없앤다. 적이 꺼질 때(풀 반환·파괴) 함께 정리된다.
///   2) 또는 코드 한 줄:  DeathDissolveVfx.Play(prefab, enemy.gameObject);  (duration을 넘기면 시간을 바꾼다)
///
/// 원래 재질은 건드리지 않는다: 렌더러마다 디졸브 재질 사본을 잠깐 끼웠다가, 끝나거나 적이 꺼질 때(풀 반환) 원래대로 돌려놓는다.
/// 그래서 풀링되는 적에 써도 다시 나올 때 멀쩡하다. 연출 도중에 새로 켜지는 렌더러(뼈 조각 BoneScatter 등)도 매 프레임 찾아 같이 태운다.
/// 파티클 시스템(재·불씨)은 이 오브젝트의 자식이고, 몸에서 무작위 지점을 골라 직접 방출한다.
/// </summary>
public class DeathDissolveVfx : MonoBehaviour
{
    private static readonly int DissolveId = Shader.PropertyToID("_Dissolve");
    private static readonly int HeightMinId = Shader.PropertyToID("_HeightMin");
    private static readonly int HeightMaxId = Shader.PropertyToID("_HeightMax");
    private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    [Tooltip("디졸브 재질 (VFX_DissolveBurn). 원래 재질의 색 텍스처를 옮겨 담은 사본을 만들어 쓴다")]
    [SerializeField] private Material _dissolveMaterial;
    [Tooltip("다 타서 사라지는 데 걸리는 시간(초). 적의 사망 연출 시간보다 조금 짧게 둔다")]
    [SerializeField, Min(0.05f)] private float _duration = 0.9f;
    [Tooltip("타기 시작하기 전 잠깐 기다리는 시간(초). 쓰러지는 모습을 먼저 보여 줄 때")]
    [SerializeField, Min(0f)] private float _delay;
    [Tooltip("진행(0~1)에 따른 디졸브 곡선")]
    [SerializeField] private AnimationCurve _curve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    [Tooltip("검은 재 (World 공간, 방출 0)")]
    [SerializeField] private ParticleSystem _ash;
    [Tooltip("어두운 불씨 (World 공간, 방출 0)")]
    [SerializeField] private ParticleSystem _embers;
    [SerializeField] private float _ashPerSecond = 90f;
    [SerializeField] private float _embersPerSecond = 60f;
    [Tooltip("이 이름이 들어간 렌더러는 태우지 않는다 (예: 눈 발광). 비우면 모두 태운다")]
    [SerializeField] private string[] _skipNames = { "Eyes" };

    private readonly Dictionary<Renderer, Material[]> _originals = new();
    private readonly Dictionary<Material, Material> _copies = new();
    private readonly List<Renderer> _scan = new();
    private Transform _target;
    private float _elapsed;
    private float _ashBudget;
    private float _emberBudget;
    private bool _finished;

    /// <summary>prefab을 target의 자식으로 만들어 target을 태워 없앤다. duration이 0보다 크면 시간을 바꾼다.</summary>
    public static DeathDissolveVfx Play(DeathDissolveVfx prefab, GameObject target, float duration = 0f)
    {
        if (prefab == null || target == null)
        {
            return null;
        }

        DeathDissolveVfx vfx = Instantiate(prefab, target.transform.position, Quaternion.identity, target.transform);
        if (duration > 0f)
        {
            vfx._duration = duration;
        }

        return vfx;
    }

    private void OnEnable()
    {
        _target = transform.parent;
        _elapsed = 0f;
        _finished = false;
        _ashBudget = 0f;
        _emberBudget = 0f;
        DetachParticles();
    }

    // 적이 사라지며 꺼져도 날리던 재·불씨가 끊기지 않게, 입자 시스템을 월드의 임시 오브젝트로 옮겨 두고 시간이 지나면 지운다
    private void DetachParticles()
    {
        if (_ash == null && _embers == null)
        {
            return;
        }

        Transform holder = new GameObject(name + " Particles").transform;
        holder.SetPositionAndRotation(transform.position, Quaternion.identity);
        if (_ash != null)
        {
            _ash.transform.SetParent(holder, true);
        }

        if (_embers != null)
        {
            _embers.transform.SetParent(holder, true);
        }

        Destroy(holder.gameObject, _delay + _duration + 2.5f);
    }

    // 적이 풀로 돌아가며 꺼지면 원래 재질을 돌려놓고 사라진다
    private void OnDisable()
    {
        Restore();
        Destroy(gameObject);
    }

    private void OnDestroy()
    {
        Restore();
        foreach (Material copy in _copies.Values)
        {
            Destroy(copy);
        }

        _copies.Clear();
    }

    private void Update()
    {
        if (_target == null || _finished)
        {
            return;
        }

        _elapsed += Time.deltaTime;
        float t = Mathf.Clamp01((_elapsed - _delay) / _duration);
        Capture();
        Bounds bounds = Apply(_curve.Evaluate(t));
        if (_elapsed >= _delay && t < 1f)
        {
            EmitFromBody(bounds, t);
        }

        if (t >= 1f)
        {
            // 몸은 다 사라졌다. 적이 풀로 돌아가며 꺼질 때(OnDisable) 원래 재질을 돌려놓고 스스로 지운다
            _finished = true;
            HideAll();
        }
    }

    // 새로 켜진 렌더러에 디졸브 사본을 끼운다
    private void Capture()
    {
        _target.GetComponentsInChildren(false, _scan);
        foreach (Renderer renderer in _scan)
        {
            if (_originals.ContainsKey(renderer) || renderer is ParticleSystemRenderer || renderer.transform.IsChildOf(transform) ||
                ShouldSkip(renderer))
            {
                continue;
            }

            Material[] originals = renderer.sharedMaterials;
            var swapped = new Material[originals.Length];
            for (int i = 0; i < originals.Length; i++)
            {
                swapped[i] = CopyFor(originals[i]);
            }

            _originals[renderer] = originals;
            renderer.sharedMaterials = swapped;
        }
    }

    private bool ShouldSkip(Renderer renderer)
    {
        foreach (string skip in _skipNames)
        {
            if (!string.IsNullOrEmpty(skip) && renderer.name.Contains(skip))
            {
                return true;
            }
        }

        return false;
    }

    // 원래 재질 하나당 디졸브 사본 하나 (색 텍스처와 색을 옮겨 담는다)
    private Material CopyFor(Material original)
    {
        if (original == null)
        {
            return null;
        }

        if (_copies.TryGetValue(original, out Material copy))
        {
            return copy;
        }

        copy = new Material(_dissolveMaterial) { name = original.name + " (Dissolve)" };
        Texture texture = original.HasProperty(BaseMapId) ? original.GetTexture(BaseMapId)
            : original.HasProperty(MainTexId) ? original.GetTexture(MainTexId) : null;
        Color color = original.HasProperty(BaseColorId) ? original.GetColor(BaseColorId)
            : original.HasProperty(ColorId) ? original.GetColor(ColorId) : Color.white;
        copy.SetTexture(BaseMapId, texture);
        copy.SetColor(BaseColorId, color);
        _copies[original] = copy;
        return copy;
    }

    // 사본들의 진행도와 높이 범위를 맞추고, 지금 보이는 몸의 경계 상자를 돌려준다
    private Bounds Apply(float dissolve)
    {
        var bounds = new Bounds(_target.position, Vector3.zero);
        bool first = true;
        foreach (KeyValuePair<Renderer, Material[]> pair in _originals)
        {
            if (pair.Key == null || !pair.Key.enabled || !pair.Key.gameObject.activeInHierarchy)
            {
                continue;
            }

            if (first)
            {
                bounds = pair.Key.bounds;
                first = false;
            }
            else
            {
                bounds.Encapsulate(pair.Key.bounds);
            }
        }

        foreach (Material copy in _copies.Values)
        {
            copy.SetFloat(DissolveId, dissolve);
            copy.SetFloat(HeightMinId, bounds.min.y);
            copy.SetFloat(HeightMaxId, bounds.max.y);
        }

        return bounds;
    }

    // 타오르는 높이 근처의 몸 경계 상자 안에서 재와 불씨를 띄운다
    private void EmitFromBody(Bounds bounds, float progress)
    {
        float burnY = Mathf.Lerp(bounds.min.y, bounds.max.y, progress);
        _ashBudget += _ashPerSecond * Time.deltaTime;
        _emberBudget += _embersPerSecond * Time.deltaTime;
        Emit(_ash, ref _ashBudget, bounds, burnY, 0.6f, 1.6f);
        Emit(_embers, ref _emberBudget, bounds, burnY, 1.2f, 2.8f);
    }

    private static void Emit(ParticleSystem system, ref float budget, Bounds bounds, float burnY, float minRise, float maxRise)
    {
        if (system == null)
        {
            budget = 0f;
            return;
        }

        var emit = new ParticleSystem.EmitParams();
        while (budget >= 1f)
        {
            budget -= 1f;
            Vector3 point = new(Random.Range(bounds.min.x, bounds.max.x),
                                Mathf.Clamp(burnY + Random.Range(-0.35f, 0.35f), bounds.min.y, bounds.max.y),
                                Random.Range(bounds.min.z, bounds.max.z));
            Vector3 outward = point - bounds.center;
            outward.y = 0f;
            emit.position = point;
            emit.velocity = outward.normalized * Random.Range(0.2f, 0.8f) + Vector3.up * Random.Range(minRise, maxRise);
            system.Emit(emit, 1);
        }
    }

    private void HideAll()
    {
        foreach (Renderer renderer in _originals.Keys)
        {
            if (renderer != null)
            {
                renderer.enabled = false;
            }
        }
    }

    // 원래 재질로 되돌린다. 연출 중에 다른 컴포넌트가 디졸브 사본을 복사해 간 렌더러(뼈 조각 등)도 찾아 되돌린다
    private void Restore()
    {
        foreach (KeyValuePair<Renderer, Material[]> pair in _originals)
        {
            if (pair.Key == null)
            {
                continue;
            }

            pair.Key.sharedMaterials = pair.Value;
            pair.Key.enabled = true;
        }

        _originals.Clear();
        if (_target == null || _copies.Count == 0)
        {
            return;
        }

        var reverse = new Dictionary<Material, Material>();
        foreach (KeyValuePair<Material, Material> pair in _copies)
        {
            reverse[pair.Value] = pair.Key;
        }

        _target.GetComponentsInChildren(true, _scan);
        foreach (Renderer renderer in _scan)
        {
            Material[] materials = renderer.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < materials.Length; i++)
            {
                if (materials[i] != null && reverse.TryGetValue(materials[i], out Material original))
                {
                    materials[i] = original;
                    changed = true;
                }
            }

            if (changed)
            {
                renderer.sharedMaterials = materials;
            }
        }
    }
}
