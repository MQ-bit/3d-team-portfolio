using System.Collections;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 쌍석궁 R 난사: 시전하면 게임 전체가 TimeScale 배율로 느려지고, 캐릭터만 원래 속도로 움직이며 MaxTicks발을 사방으로 쏜다.
/// 한 발의 흐름(실제 시간 TickInterval): 지금 자세를 잔상으로 남기고 → 무작위 방향으로 즉시 돌아서 → 평타 모션을 빠르게 재생하고
/// → 쏘는 순간 화살이 생기고 몸이 하얗게 번쩍이며 FreezeTime 동안 모션이 멈춘다 → 남은 모션을 재생한다.
/// 화살은 판정 없는 연출이다: 오브젝트가 아니라 파티클 한 시스템의 메시 입자라서 물리 쿼리도 화살별 갱신도 없다.
/// 슬로우 동안에는 ProjectileSpeed로 천천히 떠 있다가, 시전이 끝나(또는 끊겨) 슬로우가 풀리는 순간 ReleaseSpeed로 날아간다.
/// 피해는 슬로우가 풀리는 순간 한 번: 캐릭터 둘레 Range 안의 적 모두에게 Damage를 준다.
/// 시전이 끝까지 가지 못하고 끊기면(사망·붙잡힘·비활성화) 화살만 날려 보내고 피해는 주지 않는다.
/// 시전 중에는 무적이다: 받는 피해를 0으로 만들고(IDamageModifier·시간 무적) 상태 이상도 받지 않는다(IStatusFilter).
/// 슬로우는 조작 중인 캐릭터가 쓸 때만 건다. 동료가 쓰면 게임 시간 그대로 같은 흐름을 진행한다.
/// 시전 중에는 PlayerAim을 멈춰 이동 방향 회전과 평타 입력을 막는다.
/// StrafeArmAim이 붙어 있으면 발마다 팔 자세를 바꾼다: 한 팔로 비스듬히 쏘기, 가슴 앞을 가로질러 쏘기, 몇 발마다(그리고 마지막 발) 양팔을 벌려 양옆으로 쏘기.
/// 화살은 팔이 겨눈 방향으로 나간다. 화살은 연출이라 피해 범위(캐릭터 둘레)는 그대로다.
/// shortcut: 잔상(Afterimage)은 발마다 메시를 새로 굽는다. 20발 안팎이라 충분하고, 발 수를 크게 늘리면 풀링한다.
/// shortcut: StatusReceiver는 IStatusFilter를 하나만 찾는다. 광폭화(BerserkSkill)와 같은 오브젝트에 붙이면 둘 중 하나만 적용된다.
/// shortcut: 벽 뒤의 적도 범위 안이면 맞는다 (화살비·강공격과 같다).
/// </summary>
public class StrafeSkill : SkillBehaviour, IDamageModifier, IStatusFilter
{
    // 평타 모션 한 주기와 그 안에서 볼트가 나가는 시점 (Shoot 상태 속도 1 기준, RogueAttack과 같은 클립)
    private const float ClipCycleSeconds = 0.4f;
    private const float BoltSpawnDelay = 0.08f;

    // 모션을 재생할 시간이 이보다 짧아지지 않게 한다 (TickInterval이 FreezeTime보다 짧게 들어온 경우)
    private const float MinMotionSeconds = 0.05f;

    // 새 방향은 지금 방향에서 최소 이만큼 돌린다 (연달아 비슷한 방향을 보면 회전이 보이지 않는다)
    private const float MinTurnDegrees = 60f;

    // 화살 입자 연출: 떠 있는 동안의 수명(게임 시간 초, 풀릴 때 다시 정한다), 화살 크기, 화살 중심에서 촉까지의 거리, 촉의 빛 크기,
    // 풀린 뒤 화살 연출을 남겨 두는 시간
    private const float HoverLifetime = 10f;
    private const float ArrowSize = 0.8f;
    private const float ArrowTipOffset = 0.43f;
    private const float GlowSize = 0.35f;
    private const float VfxLingerSeconds = 1f;

    private const int Right = 0;

    // 시간 무적을 매 프레임 이만큼 앞으로 늘린다 (Rogue 덮치기처럼 피해 없이 IsInvulnerable만 보는 공격용). 판정 여유값
    private const float InvulnerableRefreshSeconds = 0.1f;

    private static readonly int AttackSpeedHash = UnityEngine.Animator.StringToHash("AttackSpeed");

    [Tooltip("시전 내내 캐릭터에 붙어 재생하는 난사 이펙트")]
    [SerializeField] private GameObject _strafePrefab;
    [Tooltip("화살 입자 프리팹: 루트는 화살 메시 파티클, 자식 Glow는 촉의 빛 파티클 (둘 다 여기서 Emit으로 직접 낸다)")]
    [SerializeField] private GameObject _boltPrefab;
    [SerializeField] private GameObject _hitPrefab;
    [Tooltip("쏠 때 총구에서 터지는 파티클. 비어 있으면 연출만 빠진다.")]
    [SerializeField] private GameObject _muzzleFlashPrefab;

    [Header("발사 위치 (몸 기준, 평타와 같은 값)")]
    [SerializeField] private Vector3 _rightMuzzle = new(0.7f, 0.85f, 1.1f);
    [SerializeField] private Vector3 _leftMuzzle = new(-0.5f, 0.82f, 1.2f);

    [Header("잔상 (회피 잔상과 같은 재질)")]
    [SerializeField] private Material _ghostMaterial;
    [SerializeField] private Color _ghostColor = new(0.04f, 0.03f, 0.05f, 0.5f);
    [Tooltip("잔상이 사라지는 데 걸리는 시간(게임 시간 초). 슬로우 중에는 그만큼 오래 남는다.")]
    [SerializeField, Range(0.05f, 1f)] private float _ghostSeconds = 0.35f;

    [Header("팔 자세 (StrafeArmAim이 붙어 있을 때, 몸 기준 각도)")]
    [Tooltip("한 팔로 쏠 때 쏜 팔이 바깥으로 벌어지는 각도 범위(도)")]
    [SerializeField] private Vector2 _singleYaw = new(5f, 55f);
    [Tooltip("팔을 위아래로 드는 각도 범위(도, 위가 +)")]
    [SerializeField] private Vector2 _aimPitch = new(-6f, 10f);
    [Tooltip("양팔을 활짝 벌려 양옆으로 쏠 때 벌어지는 각도 범위(도)")]
    [SerializeField] private Vector2 _spreadYaw = new(70f, 100f);
    [Tooltip("이 발 수마다 한 번 양팔을 벌려 두 발을 쏜다. 마지막 발도 양팔로 쏜다. 0이면 마지막 발만")]
    [SerializeField, Min(0)] private int _spreadEvery = 4;
    [Tooltip("쏜 팔이 가슴 앞을 가로질러 반대편을 쏠 확률")]
    [SerializeField, Range(0f, 1f)] private float _crossChance = 0.2f;
    [Tooltip("가로질러 쏠 때 반대편으로 넘어가는 각도 범위(도)")]
    [SerializeField] private Vector2 _crossYaw = new(25f, 50f);
    [Tooltip("쏘지 않는 팔이 벌어져 있는 각도 범위(도)")]
    [SerializeField] private Vector2 _restYaw = new(15f, 50f);

    [Header("발사 순간 번쩍임")]
    [Tooltip("쏘는 순간 몸에 덮어씌울 머티리얼 (피격 번쩍임과 같은 흰색 Unlit)")]
    [SerializeField] private Material _flashMaterial;

    private readonly List<IDamageable> _targets = new();
    private readonly List<Renderer> _bodyRenderers = new();
    private Material[][] _originalMaterials;
    private ParticleSystem.Particle[] _particles;

    private PlayerAim _aim;
    private RogueMotionBake _arms;
    private StrafeArmAim _armAim;
    private Animator _model;
    private bool _hasAttackSpeed;
    private AnimatorUpdateMode _modelUpdateMode;
    private GameObject _strafeEffect;
    private ParticleSystem _arrows;
    private ParticleSystem _glows;
    private SkillCastContext _cast;
    private int _shots;
    private int _fired;
    private bool _stoppedAim;
    private bool _modelTaken;
    private bool _flashing;
    private bool _modelFrozen;
    // 조작 중인 캐릭터가 써서 게임 전체를 느리게 했는지 (동료는 슬로우 없이 게임 시간으로 진행한다)
    private bool _slowed;
    // 마지막 발까지 쏘고 정상으로 끝났는지. 끊기면 피해를 주지 않는다
    private bool _completed;
    private Health _health;

    public override bool IsChanneling => IsCasting;

    // 스킬 슬롯 모션 대신 평타 모션을 발마다 재생한다
    protected override bool DeferMotion => true;

    protected override void Awake()
    {
        base.Awake();
        _aim = GetComponent<PlayerAim>();
        _arms = GetComponent<RogueMotionBake>();   // 없으면 반동 연출만 빠진다
        _armAim = GetComponent<StrafeArmAim>();    // 없으면 팔은 클립 자세 그대로, 화살은 몸 정면으로 나간다
        _health = GetComponent<Health>();
        _model = GetComponentInChildren<Animator>();
        if (_model == null)
        {
            return;
        }

        foreach (AnimatorControllerParameter parameter in _model.parameters)
        {
            _hasAttackSpeed |= parameter.nameHash == AttackSpeedHash;
        }

        // 몸 메시만 번쩍인다 (파티클·궤적 렌더러는 그대로)
        foreach (Renderer renderer in _model.GetComponentsInChildren<Renderer>())
        {
            if (renderer is MeshRenderer or SkinnedMeshRenderer)
            {
                _bodyRenderers.Add(renderer);
            }
        }

        _originalMaterials = new Material[_bodyRenderers.Count][];
    }

    /// <summary>시전 중에는 받는 피해를 0으로 만든다.</summary>
    public float Modify(in DamageInfo info, float amount)
    {
        return IsCasting ? 0f : amount;
    }

    /// <summary>시전 중에는 어떤 상태 이상도 받지 않는다 (StatusReceiver가 Apply 때 묻는다).</summary>
    public bool Filter(in StatusEffect effect, ref float duration)
    {
        return !IsCasting;
    }

    protected override void Update()
    {
        base.Update();
        if (IsCasting && _health != null)
        {
            _health.SetInvulnerable(InvulnerableRefreshSeconds);
        }
    }

    protected override IEnumerator Run(SkillCastContext context)
    {
        _cast = context;
        _completed = false;
        _shots = Mathf.Max(1, Mathf.RoundToInt(context.Value(SkillKeys.MaxTicks, 1f)));
        _fired = 0;
        float freeze = Mathf.Max(0f, context.Value(SkillKeys.FreezeTime));
        float motionSeconds = Mathf.Max(MinMotionSeconds, context.Value(SkillKeys.TickInterval) - freeze);
        float slowSpeed = context.Value(SkillKeys.ProjectileSpeed);

        // 모션 한 주기를 정지 시간을 뺀 나머지에 맞춘다
        float motionSpeed = ClipCycleSeconds / motionSeconds;
        float fireDelay = BoltSpawnDelay / motionSpeed;

        Begin(context);

        for (int shot = 0; shot < _shots; shot++)
        {
            int side = shot % 2;

            LeaveAfterimage();
            TurnTo(Quaternion.AngleAxis(Random.Range(MinTurnDegrees, 360f - MinTurnDegrees), Vector3.up) * transform.forward);
            bool both = AimArms(shot, side);

            if (_hasAttackSpeed)
            {
                _model.SetFloat(AttackSpeedHash, motionSpeed);
            }

            // 0은 오른손, 1은 왼손 (평타와 같다)
            if (Animator != null)
            {
                Animator.PlayAttack(side);
            }

            yield return WaitRealtime(fireDelay);

            // 피해는 쏜 발 수(_fired)의 비율로 정하므로 양팔로 쏴도 한 발로 센다
            _fired++;
            Fire(side, slowSpeed);
            if (both)
            {
                Fire(1 - side, slowSpeed);
            }

            SetFrozen(true);
            yield return WaitRealtime(freeze);
            SetFrozen(false);

            // 반동은 게임 시간으로 흐르므로 슬로우만큼 빠르게 걸어 실제 시간으로는 모션과 같은 빠르기가 되게 한다
            if (_arms != null && Time.timeScale > 0f)
            {
                _arms.Kick(side == Right ? RogueMotionBake.Right : RogueMotionBake.Left, _slowed ? motionSpeed / Time.timeScale : motionSpeed);
            }

            if (_armAim != null)
            {
                _armAim.Recoil(side);
                if (both)
                {
                    _armAim.Recoil(1 - side);
                }
            }

            yield return WaitRealtime(motionSeconds - fireDelay);
        }

        LeaveAfterimage();
        _completed = true;
    }

    protected override void OnFinished()
    {
        if (_health != null)
        {
            _health.RemoveModifier(this);
        }

        if (_slowed)
        {
            _slowed = false;
            TimeControl.Release(this);
        }

        SetFrozen(false);
        if (_armAim != null)
        {
            _armAim.End();
        }

        if (_modelTaken)
        {
            _modelTaken = false;
            _model.updateMode = _modelUpdateMode;
        }

        if (_stoppedAim)
        {
            _stoppedAim = false;
            _aim.Resume();
        }

        if (_strafeEffect != null)
        {
            Destroy(_strafeEffect);
            _strafeEffect = null;
        }

        Release(_completed);
        _completed = false;
    }

    // 조작 중인 캐릭터면 슬로우를 걸고 캐릭터만 실제 시간으로 움직이게 한다. 되돌리는 것은 OnFinished가 맡는다 (정상 종료와 중단 모두).
    private void Begin(in SkillCastContext context)
    {
        if (_health != null)
        {
            _health.AddModifier(this);
            _health.SetInvulnerable(InvulnerableRefreshSeconds);
        }

        // 동료가 쓴 난사는 게임 전체를 느리게 하지 않는다 (플레이어 조작·적·쿨타임이 함께 느려지는 것을 막는다)
        _slowed = TryGetComponent(out PlayerSkill caster) && caster.IsControlled;
        if (_slowed)
        {
            TimeControl.Set(this, context.Value(SkillKeys.TimeScale, 1f));
        }

        SetMoveSpeedScale(context.Value(SkillKeys.MoveSpeedMul, 1f));

        if (_model != null && _slowed)
        {
            _modelUpdateMode = _model.updateMode;
            _model.updateMode = AnimatorUpdateMode.UnscaledTime;
            _modelTaken = true;
        }

        // 이동 방향 회전과 평타 입력을 막는다 (RogueAttack은 PlayerAim이 멈춰 있으면 입력을 받지 않는다)
        if (_aim != null && !_aim.IsStopped)
        {
            _aim.Interrupt();
            _stoppedAim = true;
        }

        if (_armAim != null)
        {
            _armAim.SetAim(StrafeArmAim.Right, _restYaw.x, 0f, 0f, true);
            _armAim.SetAim(StrafeArmAim.Left, -_restYaw.x, 0f, 0f, true);
            _armAim.Begin();
        }

        if (_strafePrefab != null)
        {
            _strafeEffect = Instantiate(_strafePrefab, transform);
            _strafeEffect.transform.localPosition = Vector3.up;
        }

        if (_boltPrefab != null)
        {
            GameObject vfx = Instantiate(_boltPrefab, Vector3.zero, Quaternion.identity);
            _arrows = vfx.GetComponent<ParticleSystem>();
            if (_arrows == null)
            {
                // 루트에 화살 파티클이 없는 프리팹은 쓸 수 없고 지울 주체도 없으니 남기지 않는다
                Destroy(vfx);
                return;
            }

            Transform glow = vfx.transform.Find("Glow");
            _glows = glow != null ? glow.GetComponent<ParticleSystem>() : null;
            PrepareEmitter(_arrows);
            PrepareEmitter(_glows);
        }
    }

    // 입자는 Emit으로만 내고, 월드 공간에서 준 속도 그대로 날아가게 한다 (프리팹의 자동 방출·충돌·크기 변화는 쓰지 않는다)
    private void PrepareEmitter(ParticleSystem system)
    {
        if (system == null)
        {
            return;
        }

        ParticleSystem.MainModule main = system.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.loop = false;
        main.maxParticles = Mathf.Max(main.maxParticles, _shots);
        ParticleSystem.EmissionModule emission = system.emission;
        emission.enabled = false;
        ParticleSystem.CollisionModule collision = system.collision;
        collision.enabled = false;
        ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
        size.enabled = false;
        system.Clear();
        system.Play();
    }

    // 이번 발의 팔 자세를 정한다. 쏘는 팔은 바로 그 자세가 되고(몸도 바로 돌아서므로), 쏘지 않는 팔은 새 자세로 흘러간다.
    // 양팔로 쏘면 true. 오른팔은 바깥이 +yaw, 왼팔은 바깥이 -yaw다.
    private bool AimArms(int shot, int side)
    {
        if (_armAim == null)
        {
            return false;
        }

        float pitch = Random.Range(_aimPitch.x, _aimPitch.y);
        bool spread = shot == _shots - 1 || (_spreadEvery > 0 && shot % _spreadEvery == _spreadEvery - 1);
        if (spread)
        {
            float open = Random.Range(_spreadYaw.x, _spreadYaw.y);
            _armAim.SetAim(StrafeArmAim.Right, open, pitch, 1f, true);
            _armAim.SetAim(StrafeArmAim.Left, -open, pitch, 1f, true);
            return true;
        }

        float outward = side == Right ? 1f : -1f;
        int off = 1 - side;
        if (Random.value < _crossChance)
        {
            // 쏜 팔은 가슴 앞을 가로질러 반대편을 겨누고, 쏘지 않는 팔은 같은 쪽으로 활짝 벌어져 비켜 준다
            _armAim.SetAim(side, -outward * Random.Range(_crossYaw.x, _crossYaw.y), pitch, 0.3f, true);
            _armAim.SetAim(off, -outward * Random.Range(_spreadYaw.x, _spreadYaw.y), Random.Range(_aimPitch.x, _aimPitch.y), 0.8f);
            return false;
        }

        _armAim.SetAim(side, outward * Random.Range(_singleYaw.x, _singleYaw.y), pitch, Random.Range(0.2f, 0.9f), true);
        _armAim.SetAim(off, -outward * Random.Range(_restYaw.x, _restYaw.y), Random.Range(_aimPitch.x, _aimPitch.y), 0.3f);
        return false;
    }

    // 화살 한 발(메시 입자)과 촉의 빛을 팔이 겨눈 방향(팔 보정이 없으면 몸 정면)으로 띄운다. 판정은 없다.
    private void Fire(int side, float speed)
    {
        Vector3 direction = _armAim != null ? _armAim.AimDirection(side) : transform.forward;
        // 팔 본이 비어 있으면 몸 기준 발사 위치를 쓴다
        Vector3 muzzle = _armAim != null && _armAim.HasArm(side)
            ? _armAim.Muzzle(side)
            : transform.TransformPoint(side == Right ? _rightMuzzle : _leftMuzzle);
        if (_muzzleFlashPrefab != null)
        {
            Instantiate(_muzzleFlashPrefab, muzzle, Quaternion.LookRotation(direction));
        }

        var emit = new ParticleSystem.EmitParams
        {
            position = muzzle,
            velocity = direction * speed,
            rotation3D = Quaternion.LookRotation(direction).eulerAngles,
            startLifetime = HoverLifetime,
            startSize = ArrowSize,
        };

        if (_arrows != null)
        {
            _arrows.Emit(emit, 1);
        }

        if (_glows != null)
        {
            emit.position = muzzle + direction * ArrowTipOffset;
            emit.rotation3D = Vector3.zero;
            emit.startSize = GlowSize;
            _glows.Emit(emit, 1);
        }
    }

    // 슬로우가 풀리는 순간: 떠 있던 화살을 날려 보내고, 끝까지 쏘았으면 범위 안의 적에게 피해를 한 번 준다
    private void Release(bool dealDamage)
    {
        float range = _cast.Value(SkillKeys.Range);
        float speed = _cast.Value(SkillKeys.ReleaseSpeed);
        Launch(_arrows, range, speed);
        Launch(_glows, range, speed);
        if (_arrows != null)
        {
            Destroy(_arrows.gameObject, VfxLingerSeconds);
        }

        _arrows = null;
        _glows = null;

        // 끊긴 시전(사망·붙잡힘·비활성화)은 피해를 주지 않는다. 비활성화 중에 Instantiate하지 않는 것도 여기서 막는다
        int fired = _fired;
        _fired = 0;
        if (!dealDamage || fired <= 0)
        {
            return;
        }

        float damage = _cast.Value(SkillKeys.Damage) * fired / _shots;
        SkillTargeting.FindEnemies(gameObject, transform.position, range, _targets);
        foreach (IDamageable target in _targets)
        {
            SkillDamage.Deal(_cast, target, damage, DamageKind.Skill);
            if (_hitPrefab != null)
            {
                Instantiate(_hitPrefab, SkillTargeting.GetCenter(target), Quaternion.identity);
            }
        }
    }

    // 떠 있는 입자를 지금 방향 그대로 speed로 날리고, range만큼 날아간 뒤 사라지게 한다
    private void Launch(ParticleSystem system, float range, float speed)
    {
        if (system == null || speed <= 0f)
        {
            return;
        }

        if (_particles == null || _particles.Length < system.main.maxParticles)
        {
            _particles = new ParticleSystem.Particle[system.main.maxParticles];
        }

        int count = system.GetParticles(_particles);
        float lifetime = range / speed;
        for (int i = 0; i < count; i++)
        {
            _particles[i].velocity = _particles[i].velocity.normalized * speed;
            _particles[i].startLifetime = lifetime;
            _particles[i].remainingLifetime = lifetime;
        }

        system.SetParticles(_particles, count);
    }

    // 모델(무기 포함)의 지금 자세를 그 자리에 남긴다. 루트가 아니라 모델을 넘겨서 캐릭터에 붙은 이펙트 메시는 복사하지 않는다.
    private void LeaveAfterimage()
    {
        if (_model != null)
        {
            Afterimage.Spawn(_model.transform, Vector3.zero, _ghostMaterial, _ghostColor, _ghostSeconds);
        }
    }

    // 회전 과정 없이 바로 그 방향을 본다
    private void TurnTo(Vector3 direction)
    {
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f)
        {
            return;
        }

        var rotation = Quaternion.LookRotation(direction);
        if (Body != null)
        {
            Body.rotation = rotation;
        }

        transform.rotation = rotation;   // 보간 중이던 이전 방향이 남지 않도록 같이 돌린다
    }

    // 모션을 멈추고 몸을 흰색 머티리얼로 덮는다. 풀 때 원래 머티리얼로 돌려 놓는다.
    private void SetFrozen(bool frozen)
    {
        // 멈춘 적이 있을 때만 되돌린다 (시전 전 SetFrozen(false)가 다른 쪽이 정한 속도를 덮어쓰지 않게)
        if (_model != null && (frozen || _modelFrozen))
        {
            _model.speed = frozen ? 0f : 1f;
            _modelFrozen = frozen;
        }

        if (_flashMaterial == null || frozen == _flashing)
        {
            return;
        }

        _flashing = frozen;
        for (int i = 0; i < _bodyRenderers.Count; i++)
        {
            Renderer renderer = _bodyRenderers[i];
            if (renderer == null)
            {
                continue;
            }

            if (!frozen)
            {
                renderer.sharedMaterials = _originalMaterials[i];
                continue;
            }

            Material[] originals = renderer.sharedMaterials;
            _originalMaterials[i] = originals;
            var flashes = new Material[originals.Length];
            for (int m = 0; m < flashes.Length; m++)
            {
                flashes[m] = _flashMaterial;
            }

            renderer.sharedMaterials = flashes;
        }
    }

    // 슬로우를 건 시전은 슬로우와 상관없이 실제 시간으로, 동료의 시전은 게임 시간으로 기다린다.
    // 결과 화면처럼 게임이 완전히 멈춘 동안에는 세지 않는다.
    private IEnumerator WaitRealtime(float seconds)
    {
        float elapsed = 0f;
        while (elapsed < seconds)
        {
            yield return null;
            if (Time.timeScale > 0f)
            {
                elapsed += _slowed ? Time.unscaledDeltaTime : Time.deltaTime;
            }
        }
    }
}
