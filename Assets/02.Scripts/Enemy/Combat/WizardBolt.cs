using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 마법사 마법탄. 마법사가 정한 방향(대상 높이에 맞춰 기울어짐)으로 직선으로 날아가며 매 프레임 지나간 구간을 SphereCast로 검사한다.
    /// 파티원(Team.Player)에게 맞으면 피해를 주고 사라진다. 회피(무적)로 피해가 0이면 통과하고, 그 탄에는 다시 맞지 않는다. 다른 적은 통과한다.
    /// 벽·바닥(Ground·Environment 레이어)에 닿거나 사거리를 다 가면 사라진다.
    /// 통·상자(IDamageable.Kind == Prop)가 앞을 막으면 거기 맞고 사라진다: 맞을 수 있으면 피해도 준다
    /// (BomberBlast처럼 편을 가리지 않는 Neutral·공격자 없음으로 보내 같은 편 거부·가짜 연계를 피한다).
    /// 마법사가 몇 개를 만들어 두고 다시 쓴다(WizardBehaviour).
    /// </summary>
    public sealed class WizardBolt : MonoBehaviour
    {
        // shortcut: 한 프레임 구간에서 잡을 콜라이더 상한 16. 가득 차도 재조회하지 않는다(먼 것부터 누락 가능). 지름 0.5m·한 프레임 길이 구간이라 넘칠 일이 드물다
        private const int MaxHits = 16;
        private static readonly RaycastHit[] Hits = new RaycastHit[MaxHits];

        [Tooltip("판정 구 반지름(m). 물리 판정 여유값")]
        [SerializeField, Min(0.01f)] private float _radius = 0.25f;

        [Tooltip("벽·대상에 맞았을 때 연출. 탄마다 하나 만들어 다시 쓴다 (루트 파티클 Stop Action = Disable). 비우면 없음")]
        [SerializeField] private ParticleSystem _impactVfx;

        [Tooltip("꼬리 연출. 다시 쓸 때 이전 꼬리를 지운다")]
        [SerializeField] private TrailRenderer _trail;

        private GameObject _attacker;
        private Vector3 _direction;
        private float _speed;
        private float _remaining;
        private float _damage;
        private int _hitMask;
        private int _terrainMask;
        private int _attackId;
        private ParticleSystem _impact;
        // 이 탄을 회피(무적)로 흘려보낸 대상. 탄이 몸을 다 빠져나가기 전에 무적이 끝나도 다시 맞지 않는다
        private readonly HashSet<IDamageable> _dodged = new HashSet<IDamageable>();

        public bool IsFlying => gameObject.activeSelf;

        /// <summary>origin에서 direction(기울기 포함)으로 쏜다. range(비행 거리)를 다 가면 사라진다.</summary>
        public void Launch(GameObject attacker, Vector3 origin, Vector3 direction, float speed, float range, float damage,
                           LayerMask targetMask)
        {
            if (direction.sqrMagnitude < 0.0001f || speed <= 0f || range <= 0f)
                return;

            _attacker = attacker;
            _direction = direction.normalized;
            _speed = speed;
            _remaining = range;
            _damage = damage;
            _terrainMask = GameLayers.TerrainMask;
            // 통·상자도 앞을 막으므로 Breakable을 후보에 넣는다. 통·상자인지는 레이어가 아니라 IDamageable.Kind로 가린다
            _hitMask = targetMask | _terrainMask | (1 << GameLayers.Breakable);
            _attackId = AttackIds.Next();
            _dodged.Clear();

            transform.SetPositionAndRotation(origin, Quaternion.LookRotation(_direction));
            gameObject.SetActive(true);
            if (_trail != null)
                _trail.Clear();
        }

        private void Update()
        {
            // 일시정지(timeScale 0)면 deltaTime이 0이다. 사라지지 않고 그 자리에 멈춰 있는다
            float step = Mathf.Min(_speed * Time.deltaTime, _remaining);
            if (step <= 0f)
                return;

            Vector3 from = transform.position;
            if (TryHit(from, step, out Vector3 stopPoint))
            {
                transform.position = stopPoint;
                Finish(true);
                return;
            }

            transform.position = from + _direction * step;
            _remaining -= step;
            if (_remaining <= 0f)
                Finish(false);
        }

        // 이번 프레임 구간에서 가장 먼저 멈출 곳(벽, 통·상자, 맞은 파티원)을 찾는다
        private bool TryHit(Vector3 from, float step, out Vector3 stopPoint)
        {
            stopPoint = from;
            int count = Physics.SphereCastNonAlloc(from, _radius, _direction, Hits, step, _hitMask, QueryTriggerInteraction.Ignore);
            // 결과는 거리순이 아니므로 가까운 것부터 본다
            System.Array.Sort(Hits, 0, count, HitDistanceComparer.Instance);
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = Hits[i];
                Collider other = hit.collider;
                if (_attacker != null && other.transform.IsChildOf(_attacker.transform))
                    continue;

                // 시작부터 겹쳐 있으면 distance 0, point (0,0,0)이다 → 지금 자리를 맞은 곳으로 본다
                Vector3 point = hit.distance > 0f ? hit.point : from;
                Vector3 center = hit.distance > 0f ? from + _direction * hit.distance : from;

                if (((1 << other.gameObject.layer) & _terrainMask) != 0)
                {
                    stopPoint = center;
                    return true;
                }

                IDamageable target = other.GetComponentInParent<IDamageable>();
                if (target != null && target.Kind == TargetKind.Prop)
                {
                    // 통·상자가 막는다. 이미 부서지는 중이 아니면 피해를 준다
                    if (target.IsAlive)
                    {
                        var propHit = new DamageInfo(_damage, null, Team.Neutral, point, DamageKind.Basic, SkillSlot.None, _attackId, _attackId);
                        target.TakeDamage(in propHit);
                    }

                    stopPoint = center;
                    return true;
                }

                if (target == null || !target.IsAlive || target.Team == Team.Enemy || _dodged.Contains(target))
                    continue;

                var info = new DamageInfo(_damage, _attacker, Team.Enemy, point, DamageKind.Basic, SkillSlot.None, _attackId, _attackId);
                DamageResult result = target.TakeDamage(in info);
                // 회피(무적)·거부면 맞지 않은 것으로 보고 지나간다. 몸을 빠져나가는 동안 무적이 끝나도 다시 맞지 않게 기억해 둔다
                if (!result.Accepted || result.FinalAmount <= 0f)
                {
                    _dodged.Add(target);
                    continue;
                }

                stopPoint = center;
                return true;
            }

            return false;
        }

        private void Finish(bool hit)
        {
            if (hit)
                SoundManager.Play(SoundId.Enemy_WizardBoltImpact, transform.position);
            if (hit && _impactVfx != null)
                PlayImpact();
            _attacker = null;
            // 다음 발사까지 대상 참조를 붙잡아 두지 않는다
            _dodged.Clear();
            gameObject.SetActive(false);
        }

        // 처음 맞을 때 만들고 다시 쓴다. 탄은 맞자마자 꺼지므로 자식으로 두지 않는다
        private void PlayImpact()
        {
            if (_impact == null)
                _impact = Instantiate(_impactVfx);

            _impact.transform.SetPositionAndRotation(transform.position, Quaternion.identity);
            _impact.gameObject.SetActive(true);
            _impact.Play(true);
        }

        private void OnDestroy()
        {
            if (_impact != null)
                Destroy(_impact.gameObject);
        }

        private sealed class HitDistanceComparer : IComparer<RaycastHit>
        {
            public static readonly HitDistanceComparer Instance = new HitDistanceComparer();

            public int Compare(RaycastHit a, RaycastHit b)
            {
                return a.distance.CompareTo(b.distance);
            }
        }
    }
}
