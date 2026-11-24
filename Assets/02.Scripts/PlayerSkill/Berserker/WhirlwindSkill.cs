using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 광전사 E 소용돌이: Duration 동안 TickInterval마다 주변 Radius 안의 적에게 틱 피해를 주며 이동할 수 있다 (MoveSpeedMul).
/// 준 피해의 LifestealRate만큼 회복하고, 시전 한 번의 회복량은 최대 체력 × LifestealCap까지다.
/// 연출: 캐릭터 발밑에 붙는 이펙트(먼지 분진·핏방울), 몸(Model)을 빠르게 회전, 도끼 궤적(WhirlwindAxeTrail),
/// 무기는 _weaponScale배로 커지고(끝나면 원래 크기로), 원래 색 위에 붉은빛을 더하는 발광 머티리얼을 덧씌우고 붉은 조명을 켠다.
/// 몸은 바꾸지 않는다 (캐릭터가 그대로 보이게).
/// 피해를 준 적마다 피가 튀고(BloodSpray·BloodMist) 캐릭터에게 빨려 오는 흡혈 이펙트와 도는 핏방울(BloodSwirl)을 더한다.
/// </summary>
public class WhirlwindSkill : ChannelSkillBehaviour
{
    // 끝난 회오리가 남은 입자를 흩뿌리며 사라질 시간
    private const float TornadoFadeSeconds = 1f;
    private const string BloodSwirlName = "BloodSwirl";
    private const string BloodSprayName = "BloodSpray";
    private const string BloodMistName = "BloodMist";
    // 벤 적에게서 튀는 피: 도는 방향(접선)·바깥·위로 나가는 속도 (연출 파라미터)
    private const float SprayTangentSpeed = 6f;
    private const float SprayOutwardSpeed = 2.5f;
    private const float SprayUpSpeed = 2f;
    private const int SprayPerHit = 10;
    // 한 틱에 만드는 흡혈 이펙트 수 상한 (연출 파라미터)
    private const int MaxDrainsPerTick = 4;

    [Tooltip("시전 내내 캐릭터 발밑에 붙어 재생하는 이펙트 (먼지·핏방울)")]
    [SerializeField] private GameObject _tornadoPrefab;
    [Tooltip("피해를 준 적에게서 피가 캐릭터로 빨려 오는 이펙트 (BloodDrainVfx)")]
    [SerializeField] private GameObject _drainPrefab;
    [Tooltip("시전 중 키우고 빛나게 할 무기 렌더러")]
    [SerializeField] private Renderer[] _weapons;
    [Tooltip("시전 중 무기 원래 머티리얼 위에 덧씌우는 발광 머티리얼 (가산: 원래 색에 붉은빛을 더한다. 비우면 빛나지 않는다)")]
    [SerializeField] private Material _weaponGlowMaterial;
    [Tooltip("시전 중 무기 크기 배율 (끝나면 원래 크기)")]
    [SerializeField, Min(0.01f)] private float _weaponScale = 1.5f;
    [Tooltip("무기가 커지고 작아지는 데 걸리는 시간(초)")]
    [SerializeField, Min(0f)] private float _weaponScaleSeconds = 0.12f;
    [Tooltip("시전 중 무기에서 나는 붉은 조명 (강도 0이면 켜지 않는다)")]
    [SerializeField] private Color _weaponLightColor = new(0.85f, 0.12f, 0.3f, 1f);
    [SerializeField, Min(0f)] private float _weaponLightIntensity = 4f;
    [SerializeField, Min(0f)] private float _weaponLightRange = 3.5f;
    [Tooltip("몸이 도는 속도(도/초)")]
    [SerializeField] private float _spinDegreesPerSecond = 1080f;
    [Tooltip("적 하나를 벨 때마다 회오리에 더하는 핏방울 수")]
    [SerializeField] private int _bloodPerHit = 6;
    [Tooltip("돌릴 모델 (비우면 Animator가 붙은 자식)")]
    [SerializeField] private Transform _model;
    [Tooltip("동료가 쓸 때 회오리 진하기 배율 (0~1). 플레이어 회오리를 가리지 않게 옅게 한다")]
    [SerializeField, Range(0f, 1f)] private float _companionTornadoOpacity = 0.35f;

    private readonly List<IDamageable> _targets = new();
    // 발광 머티리얼을 덧씌운 무기와 원래 머티리얼, 원래 크기
    private readonly List<Renderer> _glowingWeapons = new();
    private readonly List<Material[]> _weaponMaterials = new();
    private Vector3[] _weaponScales;
    // 무기 크기 진행 (0 = 원래 크기, 1 = _weaponScale배)
    private float _weaponGrow;
    // true면 무기 크기를 서서히가 아니라 바로 바꾼다
    private bool _snapWeaponScale;
    private Light _weaponLight;
    private float _healedThisCast;
    private GameObject _tornado;
    private ParticleSystem _bloodSwirl;
    private ParticleSystem _bloodSpray;
    private ParticleSystem _bloodMist;
    private WhirlwindAxeTrail _axeTrail;
    private Quaternion _modelRotation;
    private bool _spinning;

    protected override void Awake()
    {
        base.Awake();
        _axeTrail = GetComponent<WhirlwindAxeTrail>();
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

        UpdateWeaponScale();
    }

    protected override void OnChannelStarted(in SkillCastContext context)
    {
        _healedThisCast = 0f;
        StartTornado();
        ApplyWeaponGlow();
        if (_axeTrail != null)
        {
            _axeTrail.Begin(IsCompanion() ? _companionTornadoOpacity : 1f);
        }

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
        int drains = 0;
        foreach (IDamageable target in _targets)
        {
            DamageResult result = SkillDamage.Deal(context, target, tickDamage, DamageKind.SkillTick);
            appliedTotal += result.AppliedAmount;
            // 적이 몰려 있어도 흡혈 이펙트는 한 틱에 MaxDrainsPerTick개까지만 만든다 (피해·흡혈은 모두에게 들어간다)
            if (result.AppliedAmount > 0f && drains < MaxDrainsPerTick)
            {
                drains++;
                PlayDrain(target);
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

        RestoreWeaponGlow();
        // 꺼진 채로 끝나면(사망 등) Update가 돌지 않으므로 무기 크기를 바로 되돌린다
        if (!isActiveAndEnabled)
        {
            _snapWeaponScale = true;
            UpdateWeaponScale();
            _snapWeaponScale = false;
        }
        StopTornado();
        if (_axeTrail != null)
        {
            _axeTrail.End();
        }
    }

    private bool IsCompanion()
    {
        return TryGetComponent(out PlayerSkill caster) && !caster.IsControlled;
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
        _bloodSpray = null;
        _bloodMist = null;
        foreach (ParticleSystem system in _tornado.GetComponentsInChildren<ParticleSystem>())
        {
            switch (system.name)
            {
                case BloodSwirlName:
                    _bloodSwirl = system;
                    break;
                case BloodSprayName:
                    _bloodSpray = system;
                    break;
                case BloodMistName:
                    _bloodMist = system;
                    break;
            }
        }

        // 동료가 쓴 회오리는 반투명하게 (시전 순간에 정하고, 도중에 조작을 바꿔도 그대로 둔다)
        if (IsCompanion() && _companionTornadoOpacity < 1f)
        {
            SetTornadoOpacity(_tornado, _companionTornadoOpacity);
        }
    }

    // 메시 층은 _Fade에 배율을 곱하고, 입자는 시작 색의 알파에 곱한다 (생성한 복제본만 바꾼다)
    private static void SetTornadoOpacity(GameObject tornado, float opacity)
    {
        foreach (TornadoMeshVfx layer in tornado.GetComponentsInChildren<TornadoMeshVfx>())
        {
            layer.SetOpacity(opacity);
        }

        foreach (ParticleSystem system in tornado.GetComponentsInChildren<ParticleSystem>())
        {
            ParticleSystem.MainModule main = system.main;
            main.startColor = ScaleAlpha(main.startColor, opacity);
        }
    }

    private static ParticleSystem.MinMaxGradient ScaleAlpha(ParticleSystem.MinMaxGradient color, float opacity)
    {
        switch (color.mode)
        {
            case ParticleSystemGradientMode.Color:
                return new ParticleSystem.MinMaxGradient(ScaleAlpha(color.color, opacity));
            case ParticleSystemGradientMode.TwoColors:
                return new ParticleSystem.MinMaxGradient(ScaleAlpha(color.colorMin, opacity), ScaleAlpha(color.colorMax, opacity));
            case ParticleSystemGradientMode.Gradient:
                return new ParticleSystem.MinMaxGradient(ScaleAlpha(color.gradient, opacity));
            case ParticleSystemGradientMode.TwoGradients:
                return new ParticleSystem.MinMaxGradient(ScaleAlpha(color.gradientMin, opacity), ScaleAlpha(color.gradientMax, opacity));
            case ParticleSystemGradientMode.RandomColor:
                var random = new ParticleSystem.MinMaxGradient(ScaleAlpha(color.gradient, opacity));
                random.mode = ParticleSystemGradientMode.RandomColor;
                return random;
            default:
                return color;
        }
    }

    private static Color ScaleAlpha(Color color, float opacity)
    {
        color.a *= opacity;
        return color;
    }

    private static Gradient ScaleAlpha(Gradient gradient, float opacity)
    {
        GradientAlphaKey[] alphas = gradient.alphaKeys;
        for (int i = 0; i < alphas.Length; i++)
        {
            alphas[i].alpha *= opacity;
        }

        var scaled = new Gradient { mode = gradient.mode };
        scaled.SetKeys(gradient.colorKeys, alphas);
        return scaled;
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
        _bloodSpray = null;
        _bloodMist = null;
    }

    private void PlayDrain(IDamageable target)
    {
        if (_bloodSwirl != null)
        {
            _bloodSwirl.Emit(_bloodPerHit);
        }

        if (_axeTrail != null)
        {
            _axeTrail.AddBlood();
        }

        SprayBlood(SkillTargeting.GetCenter(target));

        if (_drainPrefab == null)
        {
            return;
        }

        // 몸통 중심은 SkillTargeting이 정한 기준을 쓴다 (자식의 무기 콜라이더를 집지 않게)
        GameObject drain = Instantiate(_drainPrefab, SkillTargeting.GetCenter(target), Quaternion.identity);
        if (drain.TryGetComponent(out BloodDrainVfx vfx))
        {
            vfx.Play(transform);
        }
    }

    // 벤 자리에서 피가 도끼가 도는 방향으로 튀고, 핏빛 안개가 잠깐 핀다 (입자는 월드 공간이라 그 자리에 남는다)
    private void SprayBlood(Vector3 point)
    {
        if (_bloodMist != null)
        {
            var mist = new ParticleSystem.EmitParams { position = point, applyShapeToPosition = true };
            _bloodMist.Emit(mist, 1);
        }

        if (_bloodSpray == null)
        {
            return;
        }

        Vector3 outward = point - transform.position;
        outward.y = 0f;
        outward = outward.sqrMagnitude > 0.0001f ? outward.normalized : transform.forward;
        // 몸은 위에서 볼 때 시계 방향(+Y 회전)으로 돈다: 접선 = 위 × 바깥
        float spin = Mathf.Sign(_spinDegreesPerSecond);
        Vector3 tangent = Vector3.Cross(Vector3.up, outward) * spin;

        var emit = new ParticleSystem.EmitParams { position = point, applyShapeToPosition = true };
        for (int i = 0; i < SprayPerHit; i++)
        {
            float speed = UnityEngine.Random.Range(0.6f, 1.2f);
            emit.velocity = (tangent * SprayTangentSpeed + outward * SprayOutwardSpeed + Vector3.up * SprayUpSpeed) * speed
                            + UnityEngine.Random.insideUnitSphere * 1.5f;
            _bloodSpray.Emit(emit, 1);
        }
    }

    // 무기 원래 머티리얼 뒤에 발광 머티리얼을 하나 더 붙인다: 같은 메시를 한 번 더 가산으로 그려 원래 색 위에 붉은빛이 더해진다.
    // 무기에서 붉은 조명도 켠다. 크기는 UpdateWeaponScale이 서서히 키운다
    private void ApplyWeaponGlow()
    {
        if (_weapons == null)
        {
            return;
        }

        if (_weaponScales == null || _weaponScales.Length != _weapons.Length)
        {
            _weaponScales = new Vector3[_weapons.Length];
            for (int i = 0; i < _weapons.Length; i++)
            {
                _weaponScales[i] = _weapons[i] != null ? _weapons[i].transform.localScale : Vector3.one;
            }
        }

        if (_weaponGlowMaterial != null && _glowingWeapons.Count == 0)
        {
            foreach (Renderer weapon in _weapons)
            {
                if (weapon == null)
                {
                    continue;
                }

                Material[] originals = weapon.sharedMaterials;
                var glowing = new Material[originals.Length + 1];
                originals.CopyTo(glowing, 0);
                glowing[originals.Length] = _weaponGlowMaterial;
                _glowingWeapons.Add(weapon);
                _weaponMaterials.Add(originals);
                weapon.sharedMaterials = glowing;
            }
        }

        SetWeaponLight(true);
    }

    private void RestoreWeaponGlow()
    {
        for (int i = 0; i < _glowingWeapons.Count; i++)
        {
            if (_glowingWeapons[i] != null)
            {
                _glowingWeapons[i].sharedMaterials = _weaponMaterials[i];
            }
        }

        _glowingWeapons.Clear();
        _weaponMaterials.Clear();
        SetWeaponLight(false);
    }

    // 시전 중에는 _weaponScale배로, 끝나면 원래 크기로 _weaponScaleSeconds 동안 바꾼다
    private void UpdateWeaponScale()
    {
        if (_weaponScales == null)
        {
            return;
        }

        float target = _spinning ? 1f : 0f;
        if (Mathf.Approximately(_weaponGrow, target))
        {
            return;
        }

        _weaponGrow = _weaponScaleSeconds > 0f && !_snapWeaponScale
            ? Mathf.MoveTowards(_weaponGrow, target, Time.deltaTime / _weaponScaleSeconds)
            : target;
        float scale = Mathf.Lerp(1f, _weaponScale, _weaponGrow);
        for (int i = 0; i < _weapons.Length; i++)
        {
            if (_weapons[i] != null)
            {
                _weapons[i].transform.localScale = _weaponScales[i] * scale;
            }
        }
    }

    private void SetWeaponLight(bool on)
    {
        if (on && _weaponLight == null && _weaponLightIntensity > 0f && _weapons != null && _weapons.Length > 0 && _weapons[0] != null)
        {
            var holder = new GameObject("WhirlwindWeaponLight");
            holder.transform.SetParent(_weapons[0].transform, false);
            holder.transform.localPosition = _weapons[0].localBounds.center;
            _weaponLight = holder.AddComponent<Light>();
            _weaponLight.type = LightType.Point;
            _weaponLight.shadows = LightShadows.None;
        }

        if (_weaponLight == null)
        {
            return;
        }

        _weaponLight.color = _weaponLightColor;
        _weaponLight.intensity = _weaponLightIntensity;
        _weaponLight.range = _weaponLightRange;
        _weaponLight.enabled = on;
    }
}
