using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

public interface IBoltHitModifier
{
    float BonusDamage(IDamageable target);
    void RecordHit(IDamageable target, DamageResult result);
}

/// <summary>
/// 쌍석궁과 마법사의 평타 투사체. 허용된 수만큼 대상을 맞히거나 벽 또는 사거리 끝에 닿으면 사라진다.
/// 같은 편(플레이어 팀)과 이미 죽은 대상은 통과한다. 피해는 발사한 캐릭터의 ICombatEvents.Deal로 준다.
/// shortcut: 풀링 없이 만들고 지운다. 연사가 초당 2.5발이라 잡몹 20마리 규모에서는 충분하다.
/// </summary>
public class CrossbowBolt : MonoBehaviour
{
    // 볼트 굵기(충돌 판정 반경)
    private const float Radius = 0.12f;

    // shortcut: 한 걸음에 닿는 콜라이더가 이 수를 넘으면 가장 가까운 것이 빠질 수 있다(NonAlloc은 가까운 순을 보장하지 않는다). 적이 이만큼 몰리면 늘린다.
    private const int MaxHits = 16;
    private static readonly RaycastHit[] Hits = new RaycastHit[MaxHits];

    // 적이나 벽에 닿은 자리에 만든다 (임시 파티클, 에셋이 오면 교체). 비어 있으면 연출만 빠진다.
    [SerializeField] private GameObject _impactPrefab;

    private ICombatEvents _combat;
    private Transform _owner;
    private GameObject _attacker;
    private Vector3 _direction;
    private float _speed;
    private float _remaining;
    private float _damage;
    private int _attackId;
    private int _castId;
    private bool _active;
    private bool _dealsDamage;
    private IBoltHitModifier _hitModifier;
    private int _maxTargets;
    private HashSet<IDamageable> _hitTargets;

    /// <summary>
    /// 발사한다. direction은 3D 방향(경사를 따라 위아래로 기울 수 있다), range는 이 지점에서 날아갈 최대 거리다(경로를 따라 잰다).
    /// dealsDamage가 false면 피해를 주지 않는 연출용 볼트다 (다발 사격: 여러 발은 연출이고 판정은 부채꼴 한 번). 벽에는 똑같이 막히고 충돌 이펙트도 나온다.
    /// </summary>
    public void Launch(ICombatEvents combat, GameObject attacker, Vector3 direction, float speed, float range, float damage, int attackId, int castId,
                       bool dealsDamage = true, IBoltHitModifier hitModifier = null,
                       int maxTargets = 1)
    {
        _dealsDamage = dealsDamage;
        _hitModifier = hitModifier;
        _maxTargets = Mathf.Max(1, maxTargets);
        _hitTargets = dealsDamage && _maxTargets > 1 ? new HashSet<IDamageable>() : null;
        _combat = combat;
        _attacker = attacker;
        _owner = attacker.transform;
        _direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.ProjectOnPlane(attacker.transform.forward, Vector3.up).normalized;
        transform.rotation = Quaternion.LookRotation(_direction);
        _speed = speed;
        _remaining = range;
        _damage = damage;
        _attackId = attackId;
        _castId = castId;
        _active = true;
    }

    private void Update()
    {
        Step(Time.deltaTime);
    }

    private void Step(float deltaTime)
    {
        if (!_active)
            return;

        float step = Mathf.Min(_speed * deltaTime, _remaining);
        while (TryFindHit(step, out RaycastHit hit, out IDamageable target))
        {
            bool stops = target == null || _hitTargets == null || _hitTargets.Count + 1 >= _maxTargets;
            if (stops)
                transform.position = hit.point;

            if (target != null && _dealsDamage)
            {
                // 증오 중첩 배율은 적중 시점에 읽는다 (Deal이 이 적중으로 중첩을 올리기 전 값). 패시브가 없는 직업은 1배다.
                float damage = _damage;
                if (_attacker != null && _attacker.TryGetComponent(out RogueHatred hatred))
                    damage *= hatred.DamageMultiplier;

                damage += _hitModifier?.BonusDamage(target) ?? 0f;
                _hitTargets?.Add(target);
                var info = new DamageInfo(damage, _attacker, Team.Player, hit.point, DamageKind.Basic, SkillSlot.Basic, _attackId, _castId);
                DamageResult result = _combat.Deal(target, in info);
                _hitModifier?.RecordHit(target, result);
            }

            // 불꽃이 쏜 쪽으로 튀도록 맞은 면 바깥(볼트가 온 방향)을 바라보게 만든다
            if (_impactPrefab != null)
                Instantiate(_impactPrefab, hit.point, Quaternion.LookRotation(-_direction));

            if (stops)
            {
                Finish();
                return;
            }
        }

        transform.position += _direction * step;
        _remaining -= step;
        if (_remaining <= 0f)
            Finish();
    }

    // 이번 걸음 안에서 가장 가까운 막는 대상을 찾는다. 피해를 받는 대상이면 target도 돌려주고, 벽 같은 것이면 target은 null이다.
    private bool TryFindHit(float distance, out RaycastHit best, out IDamageable bestTarget)
    {
        best = default;
        bestTarget = null;
        int count = Physics.SphereCastNonAlloc(transform.position, Radius, _direction, Hits, distance, GameLayers.ProjectileHitMask, QueryTriggerInteraction.Ignore);
        float nearest = float.MaxValue;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = Hits[i];
            if (hit.collider.transform.IsChildOf(_owner) || hit.distance >= nearest)
                continue;

            IDamageable target = hit.collider.GetComponentInParent<IDamageable>();
            if (target != null && (target.Team == Team.Player || !target.IsAlive || _hitTargets?.Contains(target) == true))
                continue;

            nearest = hit.distance;
            best = hit;
            bestTarget = target;
            found = true;
        }

        return found;
    }

    private void Finish()
    {
        _active = false;
        Destroy(gameObject);
    }
}
