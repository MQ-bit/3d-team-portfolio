using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// MG20 패시브 여세: 직접 처치하면 쿨 중인 우클릭(중력장)·마력 구체(R) 중 남은 시간이 긴 쪽(같으면 R)의 쿨을 줄인다.
    /// R은 구슬·마나를 쓰는 자원 칸이라, R 쪽 감소는 구슬 회복을 그만큼 앞당긴다 (SkillCooldowns.Reduce → MageOrbMana.Advance).
    /// 입력에 의존하지 않아 플레이어와 동료가 같이 쓴다.
    /// </summary>
    [RequireComponent(typeof(MageAttack))]
    public class MageMomentum : MonoBehaviour
    {
        private const string MaxReductionKey = "MaxReduction";
        private const string ProcIntervalKey = "ProcInterval";
        private const string OrbCapKey = "OrbCapPerCast";
        // R 쿨의 시전당 감소 상한을 특성과 합산하려고 같은 키를 공유한다.
        private const string CapKey = "MageMomentum";

        [SerializeField] private PassiveData _passive;

        private ICombatEvents _combat;
        private ISkillCooldowns _cooldowns;
        private ITraitRunner _traits;
        public event System.Action<float> Triggered;
        public float MaxReduction
        {
            get
            {
                float value = _passive != null ? _passive.Get(MaxReductionKey) : 0f;
                return _traits?.Stats.Resolve(SkillSlot.Passive, MaxReductionKey, value) ?? value;
            }
        }
        private float _nextProc;
        private int _lastAttackId;
        private int _lastCastId;

        private void Awake()
        {
            _combat = GetComponent<ICombatEvents>();
            _cooldowns = GetComponent<ISkillCooldowns>();
            _traits = GetComponent<ITraitRunner>();
            if (_passive == null)
                Debug.LogWarning("MageMomentum: Passive_Momentum이 연결되지 않았다.", this);
        }

        private void OnEnable()
        {
            if (_combat != null)
                _combat.HitLanded += OnHitLanded;
        }

        private void OnDisable()
        {
            if (_combat != null)
                _combat.HitLanded -= OnHitLanded;
        }

        private void OnHitLanded(HitReport report)
        {
            if (_passive == null || _cooldowns == null || !report.Result.IsKilled || report.Info.Attacker != gameObject)
                return;
            if (Time.time < _nextProc || report.Info.AttackId == _lastAttackId || report.Info.CastId == _lastCastId)
                return;

            float heavy = _cooldowns.GetRemaining(SkillSlot.Heavy);
            float orb = _cooldowns.GetRemaining(SkillSlot.R);
            // 줄일 쿨이 없으면 발동 간격도 시작하지 않는다.
            if (heavy <= 0f && orb <= 0f)
                return;

            float max = MaxReduction;
            SkillSlot slot = heavy > orb ? SkillSlot.Heavy : SkillSlot.R;
            float reduced = slot == SkillSlot.Heavy
                ? _cooldowns.Reduce(SkillSlot.Heavy, max)
                : _cooldowns.Reduce(SkillSlot.R, max, CapKey, _passive.Get(OrbCapKey));
            if (reduced <= 0f)
                return;

            _nextProc = Time.time + _passive.Get(ProcIntervalKey);
            _lastAttackId = report.Info.AttackId;
            _lastCastId = report.Info.CastId;
            Triggered?.Invoke(reduced);
        }
    }
}
