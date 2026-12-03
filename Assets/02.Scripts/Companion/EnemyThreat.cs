using BoneBreaker.Enemy;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 실제 적(EnemyController)을 동료 AI가 읽는 위협 정보(ICompanionThreat)로 보여 주는 어댑터.
    /// EnemyThreatBridge가 실행 중에 적에게 붙인다 (적 코드·프리팹은 고치지 않는다).
    /// 적 오브젝트에 붙는 컴포넌트라서 핑도 충돌체에서 이 대상을 찾는다 (공격 핑 → 그 적을 같이 친다).
    /// 풀이 적을 꺼내면 켜지고(등록) 돌려받으면 꺼진다(해제).
    /// 특수 스킬 경고(DangerZone)는 적 쪽에 알려 주는 자리가 생기면 채운다. 지금은 없음.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(EnemyController))]
    public class EnemyThreat : MonoBehaviour, ICompanionThreat, IConcealable
    {
        private const float MinAttackInterval = 0.1f;

        private EnemyController _enemy;

        private EnemyController Enemy => _enemy != null ? _enemy : _enemy = GetComponent<EnemyController>();

        // 같은 오브젝트의 은신 판정 (Rogue만 있다). 동료 AI는 CombatRegistry.IsNoticed로 이걸 본다
        private IConcealable _concealable;
        private bool _concealableLooked;

        public bool IsConcealed
        {
            get
            {
                if (!_concealableLooked)
                {
                    _concealableLooked = true;
                    foreach (IConcealable concealable in GetComponents<IConcealable>())
                    {
                        if (!ReferenceEquals(concealable, this))
                            _concealable = concealable;
                    }
                }

                return _concealable != null && _concealable.IsConcealed;
            }
        }

        public PingTargetKind PingKind
        {
            get
            {
                switch (Enemy.Type)
                {
                    case EnemyType.Brute: return PingTargetKind.Brute;
                    case EnemyType.Rogue: return PingTargetKind.Rogue;
                    default: return PingTargetKind.Minion;
                }
            }
        }

        public string PingName => Enemy.Type == EnemyType.Minion ? "잡몹" : Enemy.Type.ToString();
        public bool IsPingAlive => Health != null && Health.IsAlive;
        public Transform PingTransform => transform;
        public IHealth Health => Enemy.Health;
        public bool IsSpecial => Enemy.Type.IsSpecial();
        public GameObject CurrentTarget => Enemy.HasTarget ? Enemy.Target.Object : null;
        // 붙잡기는 Rogue만 한다. 다른 적은 RogueBehaviour가 없어 null
        public GameObject GrabbedTarget => TryGetComponent(out RogueBehaviour rogue) ? rogue.GrabbedTarget : null;

        /// <summary>기본 공격 기준 초당 피해. 동료가 목적지 위험도를 셀 때 쓴다 (특수 몬스터는 위험도에서 3배로 센다).</summary>
        public float DamagePerSecond
        {
            get
            {
                EnemyData data = Enemy.Data;
                return data != null ? data.AttackDamage / Mathf.Max(data.AttackInterval, MinAttackInterval) : 0f;
            }
        }

        private void OnEnable()
        {
            CombatRegistry.Register(this);
        }

        private void OnDisable()
        {
            CombatRegistry.Unregister(this);
            CompanionBrain.Forget(this);   // 풀로 돌아가 다시 나오면 동료가 또 알려 준다
        }
    }
}
