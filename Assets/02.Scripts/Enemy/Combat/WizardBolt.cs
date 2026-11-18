using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 마법사 마법탄. 직선으로 날아가며 매 프레임 지나간 구간을 SphereCast로 검사한다.
    /// 파티원(Team.Player)에게 맞으면 피해를 주고 사라진다. 회피(무적)로 피해가 0이면 통과한다. 다른 적은 통과한다.
    /// 벽·바닥(Ground·Environment 레이어)에 닿거나 사거리를 다 가면 사라진다.
    /// 통·상자(Breakable 레이어, 또는 TargetKind.Prop)가 앞을 막으면 거기 맞고 사라진다: 맞을 수 있으면 피해도 준다
    /// (BomberBlast처럼 편을 가리지 않는 Neutral·공격자 없음으로 보내 같은 편 거부·가짜 연계를 피한다).
    /// 마법사가 몇 개를 만들어 두고 다시 쓴다(WizardBehaviour).
    /// </summary>
    public sealed class WizardBolt : MonoBehaviour
    {
        // 한 프레임 구간에서 잡을 최대 콜라이더 수. 넘치면 먼 것부터 누락될 수 있지만 마법탄 지름 0.5m 구간이라 충분하다
        private const int MaxHits = 16;
        private static readonly RaycastHit[] Hits = new RaycastHit[MaxHits];

        [Tooltip("판정 구 반지름(m). 물리 판정 여유값")]
        [SerializeField, Min(0.01f)] private float _radius = 0.25f;

        [Tooltip("벽·대상에 맞았을 때 만들 연출 (스스로 지워져야 한다). 비우면 없음")]
        [SerializeField] private GameObject _impactVfx;

        [Tooltip("꼬리 연출. 다시 쓸 때 이전 꼬리를 지운다")]
        [SerializeField] private TrailRenderer _trail;

        private GameObject _attacker;
        private Vector3 _direction;
        private float _speed;
        private float _remaining;
        private float _damage;
        private int _hitMask;
        private int _terrainMask;
        private int _breakableMask;
        private int _attackId;

        public bool IsFlying => gameObject.activeSelf;

        /// <summary>origin에서 direction(수평)으로 쏜다. range를 다 가면 사라진다.</summary>
        public void Launch(GameObject attacker, Vector3 origin, Vector3 direction, float speed, float range, float damage,
                           LayerMask targetMask)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f || speed <= 0f || range <= 0f)
                return;

            _attacker = attacker;
            _direction = direction.normalized;
            _speed = speed;
            _remaining = range;
            _damage = damage;
            _terrainMask = GameLayers.TerrainMask;
            _breakableMask = 1 << GameLayers.Breakable;
            _hitMask = targetMask | _terrainMask | _breakableMask;
            _attackId = AttackIds.Next();

            transform.SetPositionAndRotation(origin, Quaternion.LookRotation(_direction));
            gameObject.SetActive(true);
            if (_trail != null)
                _trail.Clear();
        }

        private void Update()
        {
            float step = Mathf.Min(_speed * Time.deltaTime, _remaining);
            if (step <= 0f)
            {
                Finish(false);
                return;
            }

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
                bool isProp = ((1 << other.gameObject.layer) & _breakableMask) != 0
                    || (target != null && target.Kind == TargetKind.Prop);
                if (isProp)
                {
                    // 통·상자가 막는다. 부서질 수 있으면 피해를 주고, 아니어도 마법탄은 여기서 사라진다
                    if (target != null && target.IsAlive)
                    {
                        var propHit = new DamageInfo(_damage, null, Team.Neutral, point, DamageKind.Basic, SkillSlot.None, _attackId, _attackId);
                        target.TakeDamage(in propHit);
                    }

                    stopPoint = center;
                    return true;
                }

                if (target == null || !target.IsAlive || target.Team == Team.Enemy)
                    continue;

                var info = new DamageInfo(_damage, _attacker, Team.Enemy, point, DamageKind.Basic, SkillSlot.None, _attackId, _attackId);
                DamageResult result = target.TakeDamage(in info);
                // 회피(무적)·거부면 맞지 않은 것으로 보고 지나간다
                if (!result.Accepted || result.FinalAmount <= 0f)
                    continue;

                stopPoint = center;
                return true;
            }

            return false;
        }

        private void Finish(bool hit)
        {
            if (hit && _impactVfx != null)
                Instantiate(_impactVfx, transform.position, Quaternion.identity);
            _attacker = null;
            gameObject.SetActive(false);
        }

        private sealed class HitDistanceComparer : System.Collections.Generic.IComparer<RaycastHit>
        {
            public static readonly HitDistanceComparer Instance = new HitDistanceComparer();

            public int Compare(RaycastHit a, RaycastHit b)
            {
                return a.distance.CompareTo(b.distance);
            }
        }
    }
}
