using System.Collections;
using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 메이지 E 마력 폭풍: 마법 준비(Windup) 뒤 마법사 둘레를 돌던 구슬 하나가 검은 잔상을 남기며 조준 지점(메이지 기준 최대 Range)으로
/// 날아가 커지고, 그 자리에서 마력 폭풍 구체로 바뀌어 띠가 휘감겨 든다. 터진 뒤 구슬은 마법사 곁에 다시 나타난다.
/// Duration 동안 띠들이 구체 둘레를 돌며 늘어나고 진해지다가 구체를 감싸 조이고, 그 순간 터져
/// Radius 안의 적에게 Damage를 한 번 주고 폭풍 중심에서 바깥으로 KnockbackDistance만큼 KnockbackTime 동안 밀어낸다.
/// 연출은 ArcaneStormVfx(3D 구체·띠·마력 파편)가 같은 시각표로 맡고, 피해와 넉백은 여기서 준다.
/// 시전 상태는 구체를 만든 순간 끝난다: 폭풍이 모이는 동안 마법사는 움직이고 다른 스킬도 쓸 수 있다.
/// </summary>
public class ArcaneStormSkill : SkillBehaviour
{
    // 폭풍 구체 중심의 바닥 위 높이 (연출)
    private const float EffectHeight = 1.2f;
    private const float DefaultKnockbackTime = 0.3f;

    // 구슬이 날아가며 위로 휘는 높이, 잔상 간격, 터진 뒤 구슬이 돌아오기까지 (연출)
    private const float FlightArc = 0.8f;
    private const float GhostInterval = 0.025f;
    private const float OrbReturnDelay = 0.4f;

    [SerializeField] private ArcaneStormVfx _stormPrefab;
    [Tooltip("마법사 둘레를 도는 구슬 중 폭풍 자리로 날려 보낼 하나 (비우면 폭풍이 그 자리에 바로 생긴다)")]
    [SerializeField] private Transform _launchOrb;
    [SerializeField] private float _flightSeconds = 0.35f;
    [Tooltip("날아가는 구슬이 남기는 잔상 재질 (쌍석궁 회피 잔상과 같은 알파 재질)")]
    [SerializeField] private Material _ghostMaterial;
    [SerializeField] private Color _ghostColor = new(0.04f, 0.03f, 0.05f, 0.5f);
    [SerializeField] private float _ghostSeconds = 0.3f;

    private readonly List<IDamageable> _targets = new();
    private SpellPreparation _preparation;
    private PlayerAim _aim;

    // 마법 준비가 있으면 발사 모션은 준비를 마친 뒤에 재생한다
    protected override bool DeferMotion => _preparation != null;

    protected override void Awake()
    {
        base.Awake();
        _preparation = GetComponent<SpellPreparation>();
        _aim = GetComponent<PlayerAim>();
    }

    protected override void OnFinished()
    {
        if (_preparation != null)
        {
            _preparation.Abort();
        }
    }

    protected override IEnumerator Run(SkillCastContext context)
    {
        Vector3 center = ClampToRange(context.AimPoint, context.Value(SkillKeys.Range));
        if (_aim != null && _aim.TryGroundHeight(center, out float groundY))
        {
            center.y = groundY;
        }

        yield return SpellPreparation.Wait(_preparation, this, context.Value(SkillKeys.Windup),
                                           () => PlayCastMotion(context));

        // 구체 비행·폭풍·폭발은 시전(Run)과 따로 돈다: 마법사가 움직이거나 다른 스킬을 써도 폭풍은 제자리에서 터진다
        StartCoroutine(Storm(context, center));
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        ShowLaunchOrb(true);
    }

    private IEnumerator Storm(SkillCastContext context, Vector3 center)
    {
        float buildUp = context.Value(SkillKeys.Duration);
        float radius = context.Value(SkillKeys.Radius);
        Vector3 stormPosition = center + Vector3.up * EffectHeight;

        if (_launchOrb != null && _stormPrefab != null)
        {
            yield return FlyOrb(stormPosition, _stormPrefab.CoreDiameter);
        }

        if (_stormPrefab != null)
        {
            ArcaneStormVfx storm = Instantiate(_stormPrefab, stormPosition, Quaternion.identity);
            storm.Play(buildUp, radius, center.y, _launchOrb != null);
        }

        yield return new WaitForSeconds(buildUp);
        Burst(context, center, radius);

        // 터지고 나면 날려 보낸 구슬이 마법사 곁에 다시 나타난다
        yield return new WaitForSeconds(OrbReturnDelay);
        ShowLaunchOrb(true);
    }

    // 마법사 둘레를 도는 구슬 하나를 숨기고, 같은 모습의 구슬이 검은 잔상을 남기며 폭풍 자리로 날아가 폭풍 구체 크기까지 커진다
    private IEnumerator FlyOrb(Vector3 target, float targetDiameter)
    {
        GameObject flyer = Instantiate(_launchOrb.gameObject, _launchOrb.position, _launchOrb.rotation);
        // 원본 구슬을 돌리는 컴포넌트는 복제본에서 빼서 제자리를 돌지 않게 한다
        foreach (MonoBehaviour behaviour in flyer.GetComponents<MonoBehaviour>())
        {
            behaviour.enabled = false;
            Destroy(behaviour);
        }

        ShowLaunchOrb(false);
        Vector3 start = flyer.transform.position;
        float startDiameter = _launchOrb.lossyScale.x;
        float nextGhost = 0f;
        for (float t = 0f; t < _flightSeconds; t += Time.deltaTime)
        {
            float k = Mathf.Clamp01(t / _flightSeconds);
            float eased = k * k;   // 점점 빨라지며 날아간다
            // 살짝 위로 휘어 날아간다
            Vector3 position = Vector3.Lerp(start, target, eased) + Vector3.up * (Mathf.Sin(k * Mathf.PI) * FlightArc);
            flyer.transform.position = position;
            flyer.transform.localScale = Vector3.one * Mathf.Lerp(startDiameter, targetDiameter * 0.9f, k * k * k);
            if (_ghostMaterial != null && t >= nextGhost)
            {
                Afterimage.Spawn(flyer.transform, Vector3.zero, _ghostMaterial, _ghostColor, _ghostSeconds);
                nextGhost = t + GhostInterval;
            }

            yield return null;
        }

        Destroy(flyer);
    }

    private void ShowLaunchOrb(bool visible)
    {
        if (_launchOrb == null)
        {
            return;
        }

        foreach (Renderer target in _launchOrb.GetComponentsInChildren<Renderer>(true))
        {
            target.enabled = visible;
        }
    }

    private void Burst(in SkillCastContext context, Vector3 center, float radius)
    {

        float damage = context.Value(SkillKeys.Damage);
        float knockback = context.Value(SkillKeys.KnockbackDistance);
        float knockbackTime = context.Value(SkillKeys.KnockbackTime, DefaultKnockbackTime);
        SkillTargeting.FindEnemies(context.Caster, center + Vector3.up * EffectHeight, radius, _targets);
        foreach (IDamageable target in _targets)
        {
            SkillDamage.Deal(context, target, damage, DamageKind.Skill);
            if (knockback <= 0f || target is not Component component ||
                !component.TryGetComponent(out IDisplaceable displaceable))
            {
                continue;
            }

            Vector3 away = component.transform.position - center;
            away.y = 0f;
            if (away.sqrMagnitude < 0.0001f)
            {
                away = Random.insideUnitCircle.normalized;
                away = new Vector3(away.x, 0f, away.y);
            }

            displaceable.Displace(away.normalized, knockback, knockbackTime);
        }
    }

    // 메이지 기준 range 안으로 자르고 메이지 발 높이에 둔다
    private Vector3 ClampToRange(Vector3 aimPoint, float range)
    {
        Vector3 offset = aimPoint - transform.position;
        offset.y = 0f;
        return transform.position + Vector3.ClampMagnitude(offset, range);
    }
}
