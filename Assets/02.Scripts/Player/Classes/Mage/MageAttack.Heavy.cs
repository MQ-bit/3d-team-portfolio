using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 마법사 우클릭 충격파(MG15): 조준 지면 점 구 판정·밀어내기, 쿨타임 감소(여세), 경사면에 붙는 이펙트. 동료도 TryShockwave로 같은 충격파를 쓴다. 공통 상태·입력·취소는 MageAttack.cs.
    /// </summary>
    public partial class MageAttack
    {
        // shortcut: 충격파 범위 안 콜라이더가 이 수를 넘으면 넘친 만큼은 맞지 않는다. 적이 이만큼 몰릴 일이 생기면 늘린다.
        private const int MaxOverlapCount = 64;

        // 충격파 이펙트를 놓을 지면을 찾는 레이(조준 지면 점 위 VisualProbeUp에서 VisualProbeLength만큼 아래로)와 걸을 수 있는 면의 최소 법선 y(약 60도까지)
        private const float VisualProbeUp = 2.5f;
        private const float VisualProbeLength = 6f;
        private const float VisualMinNormalY = 0.5f;

        private SkillData _heavy;
        private bool _heavyPending;
        private float _heavyTime;
        private float _nextHeavy;
        private Vector3 _heavyTarget;
        private readonly HashSet<IDamageable> _heavyHits = new();
        private readonly Collider[] _heavyOverlaps = new Collider[MaxOverlapCount];
        private MageShockwaveEffect _shockwaveEffect;

        public float HeavyCooldownRemaining => Mathf.Max(0f, _nextHeavy - Time.time);

        /// <summary>충격파 쿨은 ISkillCooldowns에 등록되지 않고 여기서 센다. 여세가 쓴다. 실제로 줄어든 초를 돌려준다.</summary>
        public float ReduceHeavyCooldown(float seconds)
        {
            float amount = Mathf.Min(seconds, HeavyCooldownRemaining);
            if (amount <= 0f)
                return 0f;
            _nextHeavy -= amount;
            return amount;
        }

        // 입력은 조종 의도(Intent)에서만 읽는다: 플레이어(PlayerControl)든 AI(AIControl)든 같은 경로
        private bool HeavyPressed => _control.Intent.HeavyPressed;

        /// <summary>입력과 분리된 실행 진입점. 동료도 지점만 넘겨 같은 충격파를 사용한다.</summary>
        public bool TryShockwave(Vector3 point)
        {
            if (!isActiveAndEnabled || _heavy == null || Blocked || _animator.IsDodging ||
                _animator.IsCastingSkill || _heavyPending || Time.time < _nextHeavy)
            {
                return false;
            }

            // 사거리에서 잘리면 높이도 같은 비율로 줄여 조준점이 경사를 따르게 한다 (입력의 조준점 y는 커서가 가리킨 실제 지면 높이다).
            // 지면을 다시 쏴서 찾으면 위 1.5m·아래 1m 밖의 경사에서 놓치므로, 찾았을 때만 그 높이로 맞추고 못 찾아도 시전을 포기하지 않는다
            Vector3 delta = point - transform.position;
            float flat = new Vector2(delta.x, delta.z).magnitude;
            float range = _heavy.Get(Stat.Range, 1);
            point = transform.position + (flat > range ? delta * (range / flat) : delta);
            if (_aim.TryGroundHeight(point, out float ground))
                point.y = ground;

            CancelAttack();
            _animator.CancelAttackAnimation();
            _heavyTarget = point;
            _heavyTime = Time.time + _heavy.Get(Stat.Windup, 1);
            _nextHeavy = Time.time + _heavy.Get(Stat.Cooldown, 1);
            _heavyPending = true;
            CreateShockwaveVisual();
            return true;
        }

        private void StrikeShockwave()
        {
            int castId = AttackIds.Next();
            int attackId = AttackIds.Next();
            _heavyHits.Clear();
            int count = Physics.OverlapSphereNonAlloc(_heavyTarget, _heavy.Get(Stat.Radius, 1), _heavyOverlaps,
                GameLayers.TargetMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider overlap = _heavyOverlaps[i];
                IDamageable target = overlap.GetComponentInParent<IDamageable>();
                if (target == null || target.Team == Team.Player || !target.IsAlive || !_heavyHits.Add(target))
                    continue;
                var info = new DamageInfo(_heavy.Get(Stat.Damage, 1), gameObject, Team.Player,
                    overlap.ClosestPoint(_heavyTarget), DamageKind.Heavy, SkillSlot.Heavy, attackId, castId);
                DamageResult result = _combat != null ? _combat.Deal(target, info) : target.TakeDamage(info);
                if (!result.Accepted || result.IsKilled)
                    continue;
                var victim = target as Component;
                if (victim == null) continue;
                var direction = Vector3.ProjectOnPlane(victim.transform.position - _heavyTarget, Vector3.up);
                if (direction.sqrMagnitude < 0.0001f) direction = _aim.AttackDirection;
                direction.Normalize();
                float distance = _heavy.Get(Stat.PushDistance, 1);
                IDisplaceable receiver = victim.GetComponentInParent<IDisplaceable>();
                if (receiver != null)
                    receiver.Displace(direction, distance, _heavy.Get("PushDuration", 1, 0.25f));
                else
                    MageShockwavePush.Begin(victim, direction, distance, _heavy.Get("PushDuration", 1, 0.25f));
            }
        }

        // 충격파는 조준 지면 점을 중심으로 한 구로 판정하므로 경사면에서는 경사면 위의 원이다. 이펙트도 지면 법선에 맞춰 기울여 판정과 같은 모양으로 보이게 한다.
        // 걸을 수 없는 면이거나 지면이 없으면 수평으로 둔다
        private void CreateShockwaveVisual()
        {
            Vector3 point = _heavyTarget;
            Vector3 normal = Vector3.up;
            if (Physics.Raycast(point + Vector3.up * VisualProbeUp, Vector3.down, out RaycastHit hit, VisualProbeLength, GameLayers.TerrainMask,
                    QueryTriggerInteraction.Ignore) && hit.normal.y >= VisualMinNormalY)
            {
                point = hit.point;
                normal = hit.normal;
            }

            _shockwaveEffect = MageShockwaveEffect.Create(point, _heavy.Get(Stat.Radius, 1),
                _heavy.Get(Stat.Windup, 1), _shockwaveEffectMaterial, normal);
        }

        private void ClearShockwaveVisual()
        {
            if (_shockwaveEffect != null) Destroy(_shockwaveEffect.gameObject);
            _shockwaveEffect = null;
        }
    }
}
