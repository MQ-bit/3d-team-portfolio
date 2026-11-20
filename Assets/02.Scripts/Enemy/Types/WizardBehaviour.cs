using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 마법사(버퍼): 공격 슬롯 없이 대상과 RangedKeepDistance(최소~최대) 거리를 두고, 아군 무리 뒤쪽에 선다(WizardKeepRangeState).
    /// 평타 = 마법탄: AttackWindup 동안 지팡이를 내민 뒤(바닥 경고 없음) ProjectileSpeed로 AttackRange까지 날아간다(WizardBoltState). 간격 AttackInterval.
    /// 특수 = 가속 버프: 싸우는 중(대상이 사거리 AttackRange 안이고 벽에 가리지 않음)이고 반경 SpecialRange 안에 받을 적이 BuffMinAllies 이상이면
    /// SpecialWarning 동안 시전하고(맞으면 끊김) 끝나면 반경 안의 다른 적(마법사 제외) 중 가까운 BuffMaxTargets마리에게 공속·이속 버프를 BuffSeconds 동안 건다(WizardBuffState).
    /// 대기시간 SpecialCooldown. 보이는 것은 빙의 연출(Docs/PossessionVFX.md): 시전 중 지팡이 끝 빛·검은 연기 → 받는 적마다 해골 혼령이 날아가
    /// 유령이 내려앉고 눈에 불이 붙는다(PossessionSpirit·PossessionVfx). 화면 밖에서 스폰되자마자 거는 일이 없도록 사거리 조건을 둔다. 바닥 범위 원은 없다(11/18 사용자 결정, 위험 지역으로 오해).
    /// </summary>
    public sealed class WizardBehaviour : EnemyBehaviour
    {
        [Header("마법탄")]
        [SerializeField] private WizardBolt _boltPrefab;

        [Tooltip("마법탄이 나가는 위치 (지팡이 끝). 비우면 몸 앞 위쪽")]
        [SerializeField] private Transform _muzzle;

        [Tooltip("마법탄 비행 높이(m). 바닥 기준. 파티원 몸통에 닿는 높이 (물리 판정 여유값)")]
        [SerializeField, Min(0.1f)] private float _boltHeight = 1.1f;

        [Tooltip("마법탄이 맞힐 대상 레이어 (Player·Companion). 벽(Ground·Environment)은 따로 더한다")]
        [SerializeField] private LayerMask _boltTargetMask;

        [Header("버프 (빙의 연출, Docs/PossessionVFX.md)")]
        [Tooltip("버프 받은 적에게 붙는 유령·눈 불 (VFX_Enemy_Possession). 비우면 연출 없이 버프만")]
        [SerializeField] private PossessionVfx _possessionVfx;

        [Tooltip("지팡이 끝에서 버프 받는 적에게 날아가는 해골 혼령 (VFX_Enemy_PossessionSpirit). 비우면 혼령 없이 바로 빙의 연출")]
        [SerializeField] private PossessionSpirit _spiritPrefab;

        [Tooltip("혼령을 하나씩 내보내는 간격(초). 연출 값 (데모 0.1)")]
        [SerializeField, Min(0f)] private float _spiritInterval = 0.1f;

        [Tooltip("지팡이 끝 (혼령이 나가고 시전 빛이 모이는 곳)")]
        [SerializeField] private Transform _staffTip;

        [Tooltip("시전 중 지팡이 끝에 모이는 빛 (EyeFire 재질, 반복). 시전이 진행될수록 커진다")]
        [SerializeField] private ParticleSystem _castGlow;

        [Tooltip("시전 중 마법사 둘레에 감기는 검은 연기 (DarkSmoke 재질, 반복)")]
        [SerializeField] private ParticleSystem _castSmoke;

        [Tooltip("시전하는 동안 마법사 몸에 일렁이는 오라 (재욱님 MageAuraVfx 재사용, 모델에 붙임). 비우면 없음")]
        [SerializeField] private MageAuraVfx _castAura;

        [Tooltip("시전하는 동안 곁에 떠서 책장이 넘어가는 빛나는 책 (VFX_Enemy_Spellbook, 마법사 자식). 비우면 없음")]
        [SerializeField] private SpellbookVfx _castBook;

        // 시야 검사에서 직선이 대상 바로 앞에서 걸린 것은 벽으로 치지 않는 거리(m): NavMesh 에이전트 반지름 0.5 + 몸 반지름 여유 (물리 판정 여유값)
        private const float LosEndMargin = 1f;

        private readonly List<WizardBolt> _bolts = new List<WizardBolt>();
        private readonly List<PossessionSpirit> _spirits = new List<PossessionSpirit>();
        private readonly List<EnemyController> _buffTargets = new List<EnemyController>();
        // 버프 대상을 가까운 순으로 정렬한다. 람다를 매번 만들면 할당이 생기므로 한 번 만들어 둔다
        private System.Comparison<EnemyController> _byDistance;
        private EnemyController _controller;
        private float _nextBoltTime;
        private float _nextBuffTime;

        public WizardBoltState BoltState { get; private set; }
        public WizardBuffState BuffState { get; private set; }
        /// <summary>시전 오라. 없으면 null.</summary>
        public MageAuraVfx CastAura => _castAura;
        /// <summary>시전 책. 없으면 null.</summary>
        public SpellbookVfx CastBook => _castBook;

        protected override void Reset()
        {
            base.Reset();
            _boltTargetMask = GameLayers.PartyMask;
        }

        protected override IEnemyState CreateChaseState(EnemyController controller)
        {
            return new WizardKeepRangeState(controller, this);
        }

        protected override void BuildSpecialStates(EnemyController controller)
        {
            _controller = controller;
            _byDistance = CompareDistance;
            BoltState = new WizardBoltState(controller, this);
            BuffState = new WizardBuffState(controller, this);
        }

        public override void ResetForReuse()
        {
            _nextBoltTime = 0f;
            _nextBuffTime = 0f;
        }

        public override IEnemyState PickSpecialState()
        {
            if (_controller == null || !_controller.HasTarget || Time.time < _nextBuffTime)
                return null;

            // 싸우는 중일 때만: 대상이 사거리 안이고 보인다
            Vector3 target = _controller.Target.Object.transform.position;
            float range = _controller.Data.AttackRange;
            if (HorizontalSqrDistance(target, transform.position) > range * range || !HasLineOfSight(target))
                return null;

            return CountBuffTargets() >= _controller.Data.BuffMinAllies ? BuffState : null;
        }

        /// <summary>마법탄을 쏠 수 있으면(간격이 지났고 대상까지 벽이 없으면) 마법탄 상태. 아니면 null(거리만 맞춘다).</summary>
        public override IEnemyState PickAttackState()
        {
            if (_controller == null || !_controller.HasTarget || Time.time < _nextBoltTime)
                return null;

            return HasLineOfSight(_controller.Target.Object.transform.position) ? BoltState : null;
        }

        /// <summary>대상까지 NavMesh 직선이 벽에 막히지 않았는지 (기둥 뒤로는 쏘지 않는다).</summary>
        public bool HasLineOfSight(Vector3 targetPosition)
        {
            return HasLineOfSight(transform.position, targetPosition);
        }

        /// <summary>
        /// from에서 to까지 NavMesh 직선이 벽에 막히지 않았는지.
        /// 벽·기둥에 붙어 선 대상은 발밑이 NavMesh 밖(벽에서 에이전트 반지름만큼 비어 있음)이라 직선이 늘 가장자리에 걸린다.
        /// 걸린 곳이 대상 바로 앞(LosEndMargin 안)이면 사이에 벽이 없는 것으로 본다 (11/18 발견: 기둥에 붙은 플레이어를 끝까지 못 쏨).
        /// </summary>
        public bool HasLineOfSight(Vector3 from, Vector3 to)
        {
            if (!EnemyMotor.RaycastWall(from, to, NavMesh.AllAreas, out NavMeshHit hit))
                return true;

            return HorizontalSqrDistance(hit.position, to) <= LosEndMargin * LosEndMargin;
        }

        /// <summary>마법탄 상태가 시작될 때 다음 마법탄 시각을 정한다 (예비 동작부터 AttackInterval).</summary>
        public void StartBoltCooldown()
        {
            float attackSpeed = Mathf.Max(0.01f, _controller.Haste.AttackSpeedMultiplier);
            _nextBoltTime = Time.time + _controller.Data.AttackInterval / attackSpeed;
        }

        /// <summary>버프 시전이 끝나거나 끊기면 대기시간을 시작한다.</summary>
        public void StartBuffCooldown()
        {
            _nextBuffTime = Time.time + _controller.Data.SpecialCooldown;
        }

        /// <summary>마법탄이 나가는 위치. 지팡이 끝이 있으면 그 높이, 없으면 몸 앞.</summary>
        public Vector3 GetMuzzlePosition(Vector3 direction)
        {
            Vector3 position = _muzzle != null
                ? _muzzle.position
                : transform.position + direction.normalized * 0.5f;
            position.y = transform.position.y + _boltHeight;
            return position;
        }

        /// <summary>
        /// 바라보는 방향(direction, 수평)으로 쏜다. 높낮이는 대상 몸통 높이(발 + _boltHeight)에 맞춰 기울인다.
        /// 수평으로만 쏘면 오르막 위 대상은 바닥에 막히고 내리막 아래 대상은 머리 위로 지나간다. 좌우는 조준대로 두어 옆으로 피할 수 있다.
        /// </summary>
        public void FireBolt(Vector3 direction)
        {
            if (_boltPrefab == null)
                return;

            direction.y = 0f;
            direction.Normalize();
            Vector3 muzzle = GetMuzzlePosition(direction);
            Vector3 shot = direction;
            if (_controller.HasTarget)
            {
                Vector3 aim = _controller.Target.Object.transform.position + Vector3.up * _boltHeight;
                Vector3 toAim = aim - muzzle;
                float rise = toAim.y;
                toAim.y = 0f;
                shot = direction * toAim.magnitude + Vector3.up * rise;
            }

            EnemyData data = _controller.Data;
            WizardBolt bolt = GetIdleBolt();
            bolt.Launch(gameObject, muzzle, shot, data.ProjectileSpeed, data.AttackRange,
                        data.AttackDamage, _boltTargetMask);
        }

        /// <summary>버프를 받을 수 있는 다른 적: 살아 있고, 등장 연출이 끝났고, 마법사가 아니고, 반경 안.</summary>
        public int CountBuffTargets()
        {
            int count = 0;
            IReadOnlyList<EnemyController> enemies = ActiveEnemies;
            for (int i = 0; i < enemies.Count; i++)
            {
                if (IsBuffTarget(enemies[i]))
                    count++;
            }

            return count;
        }

        /// <summary>반경 안의 다른 적에게 가속 버프를 건다. 건 수를 돌려준다.</summary>
        public int CastHaste()
        {
            EnemyData data = _controller.Data;
            // 반경 안의 받을 적을 가까운 순으로 골라 최대 BuffMaxTargets까지만 건다
            _buffTargets.Clear();
            IReadOnlyList<EnemyController> enemies = ActiveEnemies;
            for (int i = 0; i < enemies.Count; i++)
            {
                if (IsBuffTarget(enemies[i]))
                    _buffTargets.Add(enemies[i]);
            }

            _buffTargets.Sort(_byDistance);
            int count = Mathf.Min(_buffTargets.Count, Mathf.Max(1, data.BuffMaxTargets));
            for (int i = 0; i < count; i++)
            {
                EnemyController ally = _buffTargets[i];
                // 버프 수치는 지금 바로 걸고, 보이는 연출은 혼령이 도착할 때 켠다 (게임플레이 타이밍은 시전 끝 그대로)
                ally.ApplyHaste(data.BuffAttackSpeedBonus, data.BuffMoveSpeedBonus, data.BuffSeconds);
                SendSpirit(ally, i * _spiritInterval);
            }

            _buffTargets.Clear();
            return count;
        }

        /// <summary>
        /// 아군 무리 가운데 (대상 둘레 DetectRange 안의 살아 있는 다른 적, 마법사 제외). 없으면 false.
        /// 마법사는 대상에서 이 무리 쪽으로 더 나간 자리(무리 뒤)에 선다.
        /// </summary>
        public bool TryGetAllyCenter(Vector3 targetPosition, out Vector3 center)
        {
            center = Vector3.zero;
            int count = 0;
            float range = _controller.Data.DetectRange;
            IReadOnlyList<EnemyController> enemies = ActiveEnemies;
            for (int i = 0; i < enemies.Count; i++)
            {
                EnemyController ally = enemies[i];
                if (ally == _controller || ally.Type == EnemyType.Wizard || !ally.Health.IsAlive)
                    continue;
                if (HorizontalSqrDistance(ally.transform.position, targetPosition) > range * range)
                    continue;

                center += ally.transform.position;
                count++;
            }

            if (count == 0)
                return false;

            center /= count;
            return true;
        }

        // 지금 나와 있는 적 목록 (EnemyPool.Active, 사망 연출 중 포함 → Health.IsAlive로 거른다). 풀 없이 만든 마법사는 빈 목록
        private IReadOnlyList<EnemyController> ActiveEnemies =>
            _controller.Pool != null ? _controller.Pool.Active : System.Array.Empty<EnemyController>();

        private bool IsBuffTarget(EnemyController ally)
        {
            // 등장 연출 중인 적은 아직 싸우지 않으니 버프가 낭비된다
            if (ally == _controller || ally.Type == EnemyType.Wizard || !ally.Health.IsAlive
                || ally.CurrentState == ally.SpawnState)
            {
                return false;
            }

            float radius = _controller.Data.SpecialRange;
            return HorizontalSqrDistance(ally.transform.position, transform.position) <= radius * radius;
        }

        /// <summary>시전 연출을 켜고 끈다. progress(0~1)만큼 지팡이 끝 빛이 커진다.</summary>
        public void SetCastVfx(bool visible, float progress)
        {
            if (_castGlow != null)
            {
                if (visible && !_castGlow.isPlaying)
                    _castGlow.Play(true);
                else if (!visible && _castGlow.isPlaying)
                    _castGlow.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                _castGlow.transform.localScale = Vector3.one * Mathf.Lerp(0.2f, 1f, Mathf.Clamp01(progress));
            }

            if (_castSmoke != null)
            {
                if (visible && !_castSmoke.isPlaying)
                    _castSmoke.Play(true);
                else if (!visible && _castSmoke.isPlaying)
                    _castSmoke.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        // 지팡이 끝에서 ally에게 혼령을 보낸다. 도착하면 빙의 연출. 혼령이 없으면 바로 연출
        private void SendSpirit(EnemyController ally, float delay)
        {
            if (_possessionVfx == null)
                return;

            if (_spiritPrefab == null)
            {
                ally.Haste.ShowPossession(_possessionVfx);
                return;
            }

            Vector3 from = _staffTip != null ? _staffTip.position : transform.position + Vector3.up * 2f;
            PossessionVfx vfx = _possessionVfx;
            GetIdleSpirit().Launch(from, ally.transform, delay, () => ally.Health.IsAlive,
                                   () => ally.Haste.ShowPossession(vfx));
        }

        private PossessionSpirit GetIdleSpirit()
        {
            foreach (PossessionSpirit spirit in _spirits)
            {
                if (spirit != null && !spirit.IsBusy)
                    return spirit;
            }

            // 마법탄처럼 부모 없이 만들어 다시 쓴다 (마법사가 죽어도 날아가던 혼령은 도착한다)
            PossessionSpirit created = Instantiate(_spiritPrefab);
            created.name = $"{_spiritPrefab.name} ({name})";
            created.gameObject.SetActive(false);
            _spirits.Add(created);
            return created;
        }

        private WizardBolt GetIdleBolt()
        {
            foreach (WizardBolt bolt in _bolts)
            {
                if (bolt != null && !bolt.IsFlying)
                    return bolt;
            }

            // 처음 쓸 때 만들고 다시 쓴다. 마법사가 풀로 돌아가도 날아가던 탄은 끝까지 가야 하므로 부모 없이 둔다
            WizardBolt created = Instantiate(_boltPrefab);
            created.name = $"{_boltPrefab.name} ({name})";
            created.gameObject.SetActive(false);
            _bolts.Add(created);
            return created;
        }

        private void OnDestroy()
        {
            foreach (WizardBolt bolt in _bolts)
            {
                if (bolt != null)
                    Destroy(bolt.gameObject);
            }

            foreach (PossessionSpirit spirit in _spirits)
            {
                if (spirit != null)
                    Destroy(spirit.gameObject);
            }
        }

        private int CompareDistance(EnemyController a, EnemyController b)
        {
            Vector3 self = transform.position;
            return HorizontalSqrDistance(a.transform.position, self).CompareTo(HorizontalSqrDistance(b.transform.position, self));
        }

        private static float HorizontalSqrDistance(Vector3 a, Vector3 b)
        {
            Vector3 offset = a - b;
            offset.y = 0f;
            return offset.sqrMagnitude;
        }
    }
}
