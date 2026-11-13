using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 광전사 E 소용돌이: Duration 동안 TickInterval마다 주변 Radius 안의 적에게 틱 피해를 주며 이동할 수 있다 (MoveSpeedMul).
/// 준 피해의 LifestealRate만큼 회복하고, 시전 한 번의 회복량은 최대 체력 × LifestealCap까지다.
/// 연출: 캐릭터에 붙는 회오리 이펙트, 몸(Model)을 빠르게 회전, 몸을 반투명 머티리얼로 바꾸고 무기는 불투명하게 붉게 빛나게 함,
/// 피해를 준 적마다 피가 캐릭터에게 빨려 오는 흡혈 이펙트와 회오리 속 핏방울을 더한다.
/// </summary>
public class WhirlwindSkill : ChannelSkillBehaviour
{
    // 끝난 회오리가 남은 입자를 흩뿌리며 사라질 시간
    private const float TornadoFadeSeconds = 1f;
    private const string BloodSwirlName = "BloodSwirl";

    [Tooltip("시전 내내 캐릭터 발밑에 붙어 재생하는 회오리 이펙트")]
    [SerializeField] private GameObject _tornadoPrefab;
    [Tooltip("피해를 준 적에게서 피가 캐릭터로 빨려 오는 이펙트 (BloodDrainVfx)")]
    [SerializeField] private GameObject _drainPrefab;
    [Tooltip("시전 중 몸에 씌우는 반투명 머티리얼")]
    [SerializeField] private Material _ghostMaterial;
    [Tooltip("반투명으로 바꾸지 않고 불투명하게 남길 무기 렌더러")]
    [SerializeField] private Renderer[] _weapons;
    [Tooltip("시전 중 무기에 씌우는 발광 머티리얼 (비우면 무기는 원래 머티리얼)")]
    [SerializeField] private Material _weaponGlowMaterial;
    [Tooltip("몸이 도는 속도(도/초)")]
    [SerializeField] private float _spinDegreesPerSecond = 1080f;
    [Tooltip("적 하나를 벨 때마다 회오리에 더하는 핏방울 수")]
    [SerializeField] private int _bloodPerHit = 6;
    [Tooltip("돌릴 모델 (비우면 Animator가 붙은 자식)")]
    [SerializeField] private Transform _model;

    private readonly List<IDamageable> _targets = new();
    private readonly List<Renderer> _bodyRenderers = new();
    private readonly List<Material[]> _bodyMaterials = new();
    private float _healedThisCast;
    private GameObject _tornado;
    private ParticleSystem _bloodSwirl;
    private Quaternion _modelRotation;
    private bool _spinning;

    protected override void Awake()
    {
        base.Awake();
        if (_model == null)
        {
            Animator animator = GetComponentInChildren<Animator>();
            _model = animator != null && animator.transform != transform ? animator.transform : null;
        }
    }

    protected override void Update()
    {
        base.Update();
        if (_spinning && _model != null)
        {
            _model.Rotate(0f, _spinDegreesPerSecond * Time.deltaTime, 0f, Space.Self);
        }
    }

    protected override void OnChannelStarted(in SkillCastContext context)
    {
        _healedThisCast = 0f;
        StartTornado();
        ApplyGhost();
        if (_model != null)
        {
            _modelRotation = _model.localRotation;
            _spinning = true;
        }
    }

    protected override void OnTick(in SkillCastContext context, int tickIndex)
    {
        float tickDamage = context.Value(SkillKeys.TickDamage);
        float appliedTotal = 0f;

        SkillTargeting.FindEnemies(gameObject, transform.position, context.Value(SkillKeys.Radius), _targets);
        foreach (IDamageable target in _targets)
        {
            DamageResult result = SkillDamage.Deal(context, target, tickDamage, DamageKind.SkillTick);
            appliedTotal += result.AppliedAmount;
            if (result.AppliedAmount > 0f && target is Component hit)
            {
                PlayDrain(hit);
            }
        }

        Lifesteal(context, appliedTotal);
    }

    protected override void OnFinished()
    {
        _spinning = false;
        if (_model != null)
        {
            _model.localRotation = _modelRotation;
        }

        RestoreGhost();
        StopTornado();
    }

    private void Lifesteal(in SkillCastContext context, float appliedDamage)
    {
        if (Health == null || appliedDamage <= 0f)
        {
            return;
        }

        float cap = Health.Max * context.Value(SkillKeys.LifestealCap);
        float amount = Mathf.Min(appliedDamage * context.Value(SkillKeys.LifestealRate), cap - _healedThisCast);
        if (amount > 0f)
        {
            _healedThisCast += Health.Heal(amount);
        }
    }

    private void StartTornado()
    {
        if (_tornadoPrefab == null)
        {
            return;
        }

        _tornado = Instantiate(_tornadoPrefab, transform);
        _tornado.transform.localPosition = Vector3.zero;
        _tornado.transform.localRotation = Quaternion.identity;
        _bloodSwirl = null;
        foreach (ParticleSystem system in _tornado.GetComponentsInChildren<ParticleSystem>())
        {
            if (system.name == BloodSwirlName)
            {
                _bloodSwirl = system;
            }
        }
    }

    // 바로 지우지 않고 방출만 멈춰, 남은 입자가 흩어지며 사라지게 한다
    private void StopTornado()
    {
        if (_tornado == null)
        {
            return;
        }

        _tornado.transform.SetParent(null, true);
        foreach (ParticleSystem system in _tornado.GetComponentsInChildren<ParticleSystem>())
        {
            system.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }

        foreach (TornadoMeshVfx layer in _tornado.GetComponentsInChildren<TornadoMeshVfx>())
        {
            layer.FadeOut(TornadoFadeSeconds * 0.6f);
        }

        Destroy(_tornado, TornadoFadeSeconds);
        _tornado = null;
        _bloodSwirl = null;
    }

    private void PlayDrain(Component target)
    {
        if (_bloodSwirl != null)
        {
            _bloodSwirl.Emit(_bloodPerHit);
        }

        if (_drainPrefab == null)
        {
            return;
        }

        GameObject drain = Instantiate(_drainPrefab, BodyCenter(target), Quaternion.identity);
        if (drain.TryGetComponent(out BloodDrainVfx vfx))
        {
            vfx.Play(transform);
        }
    }

    private static Vector3 BodyCenter(Component target)
    {
        Collider body = target.GetComponentInChildren<Collider>();
        return body != null ? body.bounds.center : target.transform.position + Vector3.up;
    }

    // 몸 메시는 반투명, 무기는 불투명 발광으로 바꾼다 (회피 궤적 같은 다른 렌더러는 그대로)
    private void ApplyGhost()
    {
        if (_bodyRenderers.Count > 0)
        {
            return;
        }

        Transform root = _model != null ? _model : transform;
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>())
        {
            if (renderer is not (MeshRenderer or SkinnedMeshRenderer))
            {
                continue;
            }

            Material swap = IsWeapon(renderer) ? _weaponGlowMaterial : _ghostMaterial;
            if (swap == null)
            {
                continue;
            }

            Material[] originals = renderer.sharedMaterials;
            var swapped = new Material[originals.Length];
            for (int i = 0; i < swapped.Length; i++)
            {
                swapped[i] = swap;
            }

            _bodyRenderers.Add(renderer);
            _bodyMaterials.Add(originals);
            renderer.sharedMaterials = swapped;
        }
    }

    private bool IsWeapon(Renderer renderer)
    {
        if (_weapons == null)
        {
            return false;
        }

        foreach (Renderer weapon in _weapons)
        {
            if (weapon == renderer)
            {
                return true;
            }
        }

        return false;
    }

    private void RestoreGhost()
    {
        for (int i = 0; i < _bodyRenderers.Count; i++)
        {
            if (_bodyRenderers[i] != null)
            {
                _bodyRenderers[i].sharedMaterials = _bodyMaterials[i];
            }
        }

        _bodyRenderers.Clear();
        _bodyMaterials.Clear();
    }
}
