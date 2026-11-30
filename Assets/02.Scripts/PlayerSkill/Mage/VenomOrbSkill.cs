using System.Collections;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 메이지 Q 중독의 구슬(마법 구슬 1개): 마법 준비(Windup) 뒤 마법사 둘레의 구슬 하나가 조준 지점(메이지 기준 최대 Range)으로 날아가 공중에 멈춘다.
/// 도착하면 Radius 안의 적에게 Damage(지금 가안 0)를 주고 마법 중독(MagicPoison)을 건다. 그 뒤 Duration 동안 구슬이 보라 기운(_auraPrefab)을 뿜고,
/// AuraRadius 반경에 은은한 보라 막(ManaFieldVfx)으로 마나 증폭 공간을 만든다. 이 마법사의 마력 폭풍(E)이 이 공간 안에서 터지면 피해·폭발 범위가 ZoneAmplify배가 된다 (AmplifyAt).
/// TickInterval마다 AuraRadius 안의 적 모두(최대 MaxTargets명)에게 검보라 조각(_shardPrefab)을 사방으로 동시에 뿌린다 (이미 중독된 적도 다시 맞는다).
/// 조각이 닿으면 약한 피해 ShardDamage를 주고 PoisonDuration 동안 중독시킨다 (걸려 있으면 시간을 새로 고치고 중첩을 1 쌓는다, 최대 PoisonMaxStacks).
/// 중첩이 쌓일수록 조각 피해와 폭발 피해가 중첩 하나당 PoisonStackBonus만큼 세진다. 중독된 적 몸에는 보라 기운(MagicPoisonMark)이 붙고 중첩만큼 짙어진다.
/// 이 마법사의 다른 스킬(_detonateSlots, 기본 E·R)이 중독된 적을 맞히면 중독을 풀고, 몸의 보라 가스가 머리 위로 빨려 들어간 뒤 터지며(_detonateVfx) 그 순간 BurstDamage를 더 준다.
/// 시전(캐스팅)은 준비가 끝나면 끝난다: 그 뒤 구슬 비행·기운은 따로 돌고, 마법사는 바로 움직이거나 다음 마법을 쓸 수 있다.
/// 준비 중에만 제자리에 선다.
/// </summary>
public class VenomOrbSkill : SkillBehaviour
{
    // 구슬이 멈추는 바닥 위 높이, 조각이 구슬 둘레에서 나오는 거리, 틱 최소 간격 (연출·판정 여유값)
    private const float HubHeight = 1.6f;
    private const float ShardSpawnRadius = 0.35f;
    private const float MinTickInterval = 0.05f;
    // 기운이 끝난 뒤 구슬이 줄어드는 시간, 원래 구슬이 마법사 곁으로 돌아오기까지 (연출)
    private const float OrbShrinkSeconds = 0.3f;
    private const float OrbReturnDelay = 0.3f;

    [Tooltip("구슬이 도착하는 순간 터지는 연출 (재생이 끝나면 스스로 사라진다)")]
    [SerializeField] private GameObject _arrivePrefab;
    [Tooltip("구슬이 머무는 동안 뿜는 보라 기운 (Looping 파티클, 끝나면 방출을 멈추고 지운다)")]
    [SerializeField] private ParticleSystem _auraPrefab;
    [SerializeField] private float _auraFadeSeconds = 1f;
    [Tooltip("다가온 적에게 날아가는 검보라 조각 (비행 연출, SkillProjectile이 붙는다)")]
    [SerializeField] private GameObject _shardPrefab;
    [Tooltip("마법 중독 효과 (종류 Marked, 유지 연출: 몸에 붙는 보라 기운). 비우면 연출 없는 기본 표식")]
    [SerializeField] private StatusDef _poisonStatus;
    [Tooltip("중독된 적을 다른 마법이 맞혔을 때 터지는 보라 폭발")]
    [SerializeField] private GameObject _detonatePrefab;
    [Tooltip("중독이 터질 때: 몸에서 흘러나온 보라 가스가 머리 위로 빨려 들어간 뒤 터지는 연출. 있으면 _detonatePrefab 대신 쓰고, 추가 피해도 터지는 순간에 준다")]
    [SerializeField] private PoisonDetonateVfx _detonateVfx;
    [Tooltip("구슬이 기운을 뿜는 동안의 크기(지름, m)")]
    [SerializeField] private float _hubDiameter = 0.8f;
    [Tooltip("중독된 적을 맞히면 폭발시키는 이 마법사의 스킬 슬롯")]
    [SerializeField] private SkillSlot[] _detonateSlots = { SkillSlot.E, SkillSlot.R };

    private readonly List<IDamageable> _targets = new();
    // 조각이 날아가는 중인 적 (도착하기 전에 같은 적에게 또 날리지 않는다)
    private readonly HashSet<IDamageable> _shardTargets = new();
    private readonly List<SphereRun> _active = new();
    // 기운이 끝나 줄어들며 지워지는 중인 구슬 복제본
    private readonly HashSet<GameObject> _shrinking = new();
    private SpellPreparation _preparation;
    private PlayerAim _aim;
    private MageOrbLaunch _orbLaunch;
    private MageOrbMana _mana;
    // 폭발 피해에 쓰는 마지막 시전 (특성·레벨 배율이 이 시전 기준으로 들어간다)
    private SkillCastContext _lastCast;
    private bool _hasCast;

    private sealed class SphereRun
    {
        public MageOrbLaunch.Launch Launch;
        public ParticleSystem Aura;
        public ManaFieldVfx Field;
        // 마나 증폭 공간 (기운이 도는 동안만 Zones에 들어 있다)
        public GameObject Owner;
        public Vector3 Center;
        public float Radius;
        public float Amplify = 1f;
    }

    // 지금 열려 있는 마나 증폭 공간들 (여러 마법사·여러 구슬이 겹쳐 있을 수 있다)
    private static readonly List<SphereRun> Zones = new();

    // 도메인 리로드 없이 플레이를 다시 시작해도 지난 판의 공간이 남지 않게 비운다
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetZones()
    {
        Zones.Clear();
    }

    /// <summary>
    /// caster가 연 마나 증폭 공간 안에 point가 있으면 그 배율(ZoneAmplify), 없으면 1. 겹쳐 있으면 가장 큰 배율 하나만 쓴다.
    /// 마력 폭풍(E)이 폭풍을 띄울 때 물어본다.
    /// </summary>
    public static float AmplifyAt(GameObject caster, Vector3 point)
    {
        float best = 1f;
        foreach (SphereRun zone in Zones)
        {
            if (zone.Owner != caster)
            {
                continue;
            }

            Vector3 offset = point - zone.Center;
            offset.y = 0f;
            if (offset.sqrMagnitude <= zone.Radius * zone.Radius)
            {
                best = Mathf.Max(best, zone.Amplify);
            }
        }

        return best;
    }

    /// <summary>
    /// caster가 연 마나 증폭 공간 하나 (가장 최근 것). 동료 메이지가 마력 폭풍(E)을 그 안에 터뜨려 연계할 때 쓴다 (11/26 송재현).
    /// </summary>
    public static bool TryGetZone(GameObject caster, out Vector3 center, out float radius)
    {
        for (int i = Zones.Count - 1; i >= 0; i--)
        {
            if (Zones[i].Owner == caster)
            {
                center = Zones[i].Center;
                radius = Zones[i].Radius;
                return true;
            }
        }

        center = default;
        radius = 0f;
        return false;
    }

    // 마법 준비가 있으면 발사 모션은 준비를 마친 뒤에 재생한다
    protected override bool DeferMotion => _preparation != null;

    // 마법 준비(캐스팅) 중에만 회피를 막는다. 준비가 끝난 뒤에는 회피로 끊을 수 있다
    public override bool BlocksDodge => IsCasting && _preparation != null && _preparation.IsPreparing;

    protected override void Awake()
    {
        base.Awake();
        _aim = GetComponent<PlayerAim>();
        _preparation = GetComponent<SpellPreparation>();
        _orbLaunch = GetComponent<MageOrbLaunch>();
        _mana = GetComponent<MageOrbMana>();
    }

    private void OnEnable()
    {
        if (CombatEvents != null)
        {
            CombatEvents.HitLanded += OnHitLanded;
        }
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        if (CombatEvents != null)
        {
            CombatEvents.HitLanded -= OnHitLanded;
        }

        // 꺼지면 코루틴도 멈추므로 기운·구슬 복제본을 남기지 않는다
        foreach (SphereRun run in _active.ToArray())
        {
            EndSphere(run);
        }

        // 기운이 끝나 줄어들던 구슬도 코루틴이 멈추므로 바로 지운다
        foreach (GameObject orb in _shrinking)
        {
            if (orb != null)
            {
                Destroy(orb);
            }
        }

        _shrinking.Clear();
        _shardTargets.Clear();
    }

    protected override IEnumerator Run(SkillCastContext context)
    {
        SetMoveSpeedScale(0f);
        Vector3 ground = ClampToRange(context.AimPoint, context.Value(SkillKeys.Range));
        if (_aim != null && _aim.TryGroundHeight(ground, out float groundY))
        {
            ground.y = groundY;
        }

        SkillFacing.FaceAim(_aim, transform.position, ground, context.Value(SkillKeys.Windup));

        // 특성 "빠른 영창"처럼 준비 시간이 줄면 그 비율만큼 마법진이 빨리 돌고 테두리에 빛이 감돈다
        float windup = context.Value(SkillKeys.Windup);
        float baseWindup = context.Skill != null ? context.Skill.Get(SkillKeys.Windup, context.Rank, windup) : windup;
        float haste = windup > 0f ? baseWindup / windup : 1f;
        yield return SpellPreparation.Wait(_preparation, this, windup, () => PlayCastMotion(context), haste);
        // 11/29 (송재현): 구슬이 날아가는 소리 (모으는 소리는 시전 시작, 터지는 소리는 도착)
        SoundManager.Play(SoundId.Skill_Venom_Launch, transform.position, gameObject);

        // 캐스팅은 여기서 끝난다. 구슬 비행·기운은 시전과 따로 돌아 마법사가 움직이거나 다음 마법을 써도 이어진다
        var run = new SphereRun { Launch = new MageOrbLaunch.Launch() };
        _active.Add(run);
        StartCoroutine(Sphere(context, ground, run));
    }

    protected override void OnFinished()
    {
        if (_preparation != null)
        {
            _preparation.Abort();
        }

        // 구슬을 날리기 전(준비 중)에 끊기면 구슬을 돌려준다. 이미 날려 보낸 구슬은 쓴 것이다
        if (_mana != null)
        {
            _mana.RefundReserved();
        }
    }

    // 도중에 예외가 나서 코루틴이 죽어도 구슬·기운·증폭 공간이 남지 않게 finally에서 정리한다 (EndSphere는 두 번 불려도 한 번만 정리한다).
    // finally는 이 반복기 안에서 난 예외에만 돈다: 중첩 코루틴(yield return IEnumerator)의 예외는 Unity가 바깥으로 넘기지 않으므로
    // 구슬 비행도 yield return으로 맡기지 않고 여기서 한 단계씩 돌린다
    private IEnumerator Sphere(SkillCastContext context, Vector3 ground, SphereRun run)
    {
        try
        {
            Vector3 hub = ground + Vector3.up * HubHeight;
            if (_orbLaunch != null)
            {
                IEnumerator flight = _orbLaunch.Fly(hub, _hubDiameter, true, run.Launch);
                while (flight.MoveNext())
                {
                    yield return flight.Current;
                }
            }
            else if (_mana != null)
            {
                // 구슬을 날려 보낼 수 없으면 여기서 쓴다 (시전이 끝날 때 OnFinished가 돌려주지 않게, 첫 yield 전에 처리한다)
                _mana.ConsumeReserved();
            }

            _lastCast = context;
            _hasCast = true;
            SoundManager.Play(SoundId.Skill_Venom_Splash, hub, context.Caster);

            // 도착: 둘레의 적에게 피해를 주고 중독시킨다
            if (_arrivePrefab != null)
            {
                Instantiate(_arrivePrefab, hub, Quaternion.identity);
            }

            float poisonSeconds = context.Value(SkillKeys.PoisonDuration);
            SkillTargeting.FindEnemies(gameObject, ground, context.Value(SkillKeys.Radius), _targets);
            foreach (IDamageable target in _targets)
            {
                SkillDamage.Deal(context, target, context.Value(SkillKeys.Damage), DamageKind.Skill);
                MagicPoison.Apply(context, target, poisonSeconds, _poisonStatus, MaxStacks(context));
            }

            float auraRadius = context.Value(SkillKeys.AuraRadius);
            if (_auraPrefab != null)
            {
                run.Aura = Instantiate(_auraPrefab, hub, Quaternion.identity);
                run.Field = run.Aura.GetComponent<ManaFieldVfx>();
                if (run.Field != null)
                {
                    run.Field.Begin(auraRadius);
                }
            }

            // 기운이 도는 동안 마나 증폭 공간을 연다
            run.Owner = gameObject;
            run.Center = ground;
            run.Radius = auraRadius;
            run.Amplify = Mathf.Max(1f, context.Value(SkillKeys.ZoneAmplify, 1f));
            Zones.Add(run);

            // 머무는 동안: 기운 안에 들어온 적에게 조각을 날려 중독시킨다
            float duration = context.Value(SkillKeys.Duration);
            float interval = Mathf.Max(MinTickInterval, context.Value(SkillKeys.TickInterval));
            int maxTargets = Mathf.Max(1, Mathf.RoundToInt(context.Value(SkillKeys.MaxTargets, 1f)));
            float nextTick = 0f;
            for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
            {
                if (elapsed >= nextTick)
                {
                    SendShards(context, hub, ground, auraRadius, maxTargets);
                    nextTick += interval;
                }

                yield return null;
            }
        }
        finally
        {
            EndSphere(run);
        }
    }

    // 기운이 한 번 맥동할 때마다 기운 안의 적 모두(가까운 순으로 최대 maxTargets명)에게 조각을 사방으로 동시에 뿌린다.
    // 이미 중독된 적도 다시 맞아 약한 피해를 받고 중독 시간이 새로 고쳐진다. 조각이 날아가는 중인 적은 건너뛴다
    private void SendShards(in SkillCastContext context, Vector3 hub, Vector3 ground, float radius, int maxTargets)
    {
        if (_shardPrefab == null)
        {
            return;
        }

        SkillTargeting.FindEnemies(gameObject, ground, radius, _targets);
        _targets.RemoveAll(target => _shardTargets.Contains(target));
        if (_targets.Count == 0)
        {
            return;
        }

        _targets.Sort((a, b) => DistanceSqr(a, ground).CompareTo(DistanceSqr(b, ground)));
        int count = Mathf.Min(maxTargets, _targets.Count);
        for (int i = 0; i < count; i++)
        {
            FireShard(context, hub, _targets[i]);
        }
    }

    private void FireShard(SkillCastContext context, Vector3 hub, IDamageable target)
    {
        Vector3 toTarget = SkillTargeting.GetCenter(target) - hub;
        Vector3 start = hub + (toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : Vector3.forward) * ShardSpawnRadius;
        var shard = SkillProjectile.Spawn(_shardPrefab, start);
        _shardTargets.Add(target);
        shard.LaunchHoming(gameObject, target, context.Value(SkillKeys.ProjectileSpeed), (_, hit) =>
        {
            _shardTargets.Remove(target);
            if (hit == null)
            {
                return;
            }

            // 이미 쌓인 중첩만큼 세게 맞힌 뒤 중첩을 하나 더 쌓는다
            float multiplier = MagicPoison.DamageMultiplier(MagicPoison.GetStacks(hit, Data), context.Value(SkillKeys.PoisonStackBonus));
            SkillDamage.Deal(context, hit, context.Value(SkillKeys.ShardDamage) * multiplier, DamageKind.SkillTick);
            MagicPoison.Apply(context, hit, context.Value(SkillKeys.PoisonDuration), _poisonStatus, MaxStacks(context));
        });
    }

    private static int MaxStacks(in SkillCastContext context)
    {
        return Mathf.Max(1, Mathf.RoundToInt(context.Value(SkillKeys.PoisonMaxStacks, 1f)));
    }

    // 이 마법사의 다른 스킬이 중독된 적을 맞히면 중독을 풀고 보라 폭발과 추가 피해를 준다.
    // 추가 피해는 Q 슬롯으로 들어가므로 다시 폭발을 부르지 않는다
    private void OnHitLanded(HitReport report)
    {
        if (!_hasCast || !IsDetonateSlot(report.Info.Slot) || SkillDamage.IsDealingBonus)
        {
            return;
        }

        IDamageable target = report.Target;
        if (!MagicPoison.Consume(target, Data, out int stacks))
        {
            return;
        }

        if (target is not Component component || component == null)
        {
            return;
        }

        Vector3 center = SkillTargeting.GetCenter(target);
        // 가스가 머리 위로 빨려 들어간 뒤 터지는 연출이 있으면, 추가 피해도 터지는 순간에 맞춰 준다
        var detonate = PoisonDetonateVfx.Play(_detonateVfx, center, component.transform);
        if (detonate != null && isActiveAndEnabled)
        {
            StartCoroutine(BurstAfter(target, detonate.SuctionSeconds, stacks));
            return;
        }

        if (_detonatePrefab != null)
        {
            Instantiate(_detonatePrefab, center, Quaternion.identity);
        }

        DealBurst(target, stacks);
    }

    private IEnumerator BurstAfter(IDamageable target, float seconds, int stacks)
    {
        yield return new WaitForSeconds(seconds);
        DealBurst(target, stacks);
    }

    // 폭발 피해는 터질 때 쌓여 있던 중첩 수만큼 세진다
    private void DealBurst(IDamageable target, int stacks)
    {
        if (target is Component component && component != null && target.IsAlive)
        {
            float multiplier = MagicPoison.DamageMultiplier(stacks, _lastCast.Value(SkillKeys.PoisonStackBonus));
            SkillDamage.Deal(_lastCast, target, _lastCast.Value(SkillKeys.BurstDamage) * multiplier, DamageKind.Skill);
        }
    }

    private bool IsDetonateSlot(SkillSlot slot)
    {
        foreach (SkillSlot detonate in _detonateSlots)
        {
            if (detonate == slot)
            {
                return true;
            }
        }

        return false;
    }

    // 기운 하나를 정리한다: 방출을 멈추고, 도착한 구슬 복제본은 줄여서 지우고, 날던 중이면 바로 지운다 (허공에 남지 않게)
    private void EndSphere(SphereRun run)
    {
        if (!_active.Remove(run))
        {
            return;
        }

        Zones.Remove(run);
        if (run.Field != null)
        {
            run.Field.End(_auraFadeSeconds);
            run.Field = null;
        }

        if (run.Aura != null)
        {
            run.Aura.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            Destroy(run.Aura.gameObject, _auraFadeSeconds);
            run.Aura = null;
        }

        MageOrbLaunch.Launch launch = run.Launch;
        bool canRunCoroutine = isActiveAndEnabled;
        if (launch.Flyer != null && launch.Arrived)
        {
            if (canRunCoroutine)
            {
                StartCoroutine(ShrinkAndDestroy(launch.Flyer.transform));
            }
            else
            {
                Destroy(launch.Flyer);
            }
        }
        else if (_orbLaunch != null)
        {
            _orbLaunch.Abort(launch);
        }

        if (_orbLaunch == null)
        {
            return;
        }

        // 마법사가 꺼지는 중에는 코루틴을 시작할 수 없어 바로 되돌린다
        if (canRunCoroutine)
        {
            StartCoroutine(ReturnOrb(launch));
        }
        else
        {
            _orbLaunch.Return(launch);
        }
    }

    // 줄어드는 중에 마법사가 꺼지면 이 코루틴이 멈추므로, _shrinking에 넣어 두고 OnDisable이 지운다
    private IEnumerator ShrinkAndDestroy(Transform orb)
    {
        _shrinking.Add(orb.gameObject);
        Vector3 start = orb.localScale;
        for (float t = 0f; t < OrbShrinkSeconds && orb != null; t += Time.deltaTime)
        {
            orb.localScale = Vector3.Lerp(start, Vector3.zero, t / OrbShrinkSeconds);
            yield return null;
        }

        if (orb != null)
        {
            _shrinking.Remove(orb.gameObject);
            Destroy(orb.gameObject);
        }
    }

    private IEnumerator ReturnOrb(MageOrbLaunch.Launch launch)
    {
        yield return new WaitForSeconds(OrbReturnDelay);
        _orbLaunch.Return(launch);
    }

    private static float DistanceSqr(IDamageable target, Vector3 point)
    {
        Vector3 offset = SkillTargeting.GetCenter(target) - point;
        offset.y = 0f;
        return offset.sqrMagnitude;
    }

    // 메이지 기준 range 안으로 자르고 메이지 발 높이에 둔다
    private Vector3 ClampToRange(Vector3 aimPoint, float range)
    {
        Vector3 offset = aimPoint - transform.position;
        offset.y = 0f;
        return transform.position + Vector3.ClampMagnitude(offset, range);
    }
}
