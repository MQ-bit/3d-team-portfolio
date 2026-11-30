using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 적이 피해를 주는 유일한 창구. 한 번의 공격 = AttackId 하나이고, 한 대상은 한 공격에 한 번만 맞는다.
    /// 부채꼴 판정은 벽·기둥 너머 대상을 거른다.
    /// 모양 검사(부채꼴, 나중에 돌진 SphereCast)만 다르고, 대상 검증·중복 제거·피해 전달은 TryResolveTarget / TryHitOnce를 공유한다.
    /// 판정 버퍼는 모든 적이 공유한다 (메인 스레드에서만 부르므로 안전하다. TakeDamage 이벤트 안에서 다시 HitCone을 부르지 않는다).
    /// </summary>
    public static class EnemyHitbox
    {
        private const int MaxOverlapCount = 32;
        // 벽 가림 검사 높이(m). 발에서 이만큼 올려 대상까지 선을 긋는다. 물리 판정 여유값 (MeleeFanQuery와 같음)
        private const float SightHeight = 1f;

        private static readonly Collider[] Overlaps = new Collider[MaxOverlapCount];
        private static readonly HashSet<IDamageable> HitThisAttack = new HashSet<IDamageable>();

        private static bool _warnedBufferFull;

        // Domain Reload를 꺼도 Play마다 경고가 다시 나오게 한다
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _warnedBufferFull = false;
        }

        /// <summary>
        /// 한 번에 끝나는 부채꼴 공격 (기본 공격). AttackId를 새로 만들고 중복 제거 목록도 안에서 관리한다.
        /// origin에서 forward 기준 angle도, range m 부채꼴 안의 대상에게 피해를 준다. 실제로 피해를 입은 대상 수를 돌려준다(회피·무적은 빼고).
        /// </summary>
        /// bonusTarget(그 오브젝트나 자식)에게만 피해에 bonusMultiplier를 곱한다: 넘어진 대상·등 뒤처럼 노린 대상 한 명 기준 배율이
        /// 부채꼴 안의 다른 파티원에게 번지지 않게 한다 (11/27).
        public static int HitCone(GameObject attacker, Vector3 origin, Vector3 forward, float range, float angle,
                                  float damage, DamageKind kind, LayerMask targetMask,
                                  GameObject bonusTarget = null, float bonusMultiplier = 1f)
        {
            // 적 공격은 시전과 판정이 하나라 CastId = AttackId, Slot = None
            int attackId = AttackIds.Next();
            HitThisAttack.Clear();
            int hits = HitCone(attacker, origin, forward, range, angle, damage, kind, targetMask, attackId, HitThisAttack,
                               bonusTarget, bonusMultiplier);
            // 다음 판정까지 대상 참조를 붙잡아 두지 않는다
            HitThisAttack.Clear();
            return hits;
        }

        /// <summary>
        /// 같은 공격(attackId)이 여러 번 판정할 때 쓴다. 호출자가 attackId와 alreadyHit을 들고 있다가 매번 넘기고,
        /// 공격이 끝나면 alreadyHit을 비운다. 이미 맞은 대상은 다시 맞지 않는다.
        /// </summary>
        public static int HitCone(GameObject attacker, Vector3 origin, Vector3 forward, float range, float angle,
                                  float damage, DamageKind kind, LayerMask targetMask,
                                  int attackId, HashSet<IDamageable> alreadyHit,
                                  GameObject bonusTarget = null, float bonusMultiplier = 1f)
        {
            forward.y = 0f;
            forward.Normalize();
            float halfAngle = angle * 0.5f;

            // 공격할지는 수평 거리로 정하므로(ChaseState) 판정도 수평 거리로 본다. 발 기준 구는 오르막 대상까지의 거리가 높이만큼 늘어
            // 사거리 끝에서 빗나간다 (30도 경사에서 미니언 1.5m가 안 닿음). 플레이어 근접 판정(MeleeFanQuery)처럼
            // 후보만 경사 여유만큼 넓게 모으고 거리·각도는 수평으로 다시 검사한다
            int count = Physics.OverlapSphereNonAlloc(origin, range * PlayerAim.SlopeReachScale, Overlaps, targetMask,
                                                      QueryTriggerInteraction.Ignore);
            // shortcut: 버퍼 32칸 상한. 대상(플레이어·동료)은 최대 3명이지만 마스크가 Everything인 동안은 바닥·소품·다른 적도 걸린다.
            // 가득 차면 재조회하지 않고 경고만 한다(누락 가능). 레이어 배정 후 마스크를 Player·Companion으로 좁히면 넘칠 일이 없다
            if (count >= Overlaps.Length && !_warnedBufferFull)
            {
                _warnedBufferFull = true;
                Debug.LogWarning($"[EnemyHitbox] 판정 버퍼({Overlaps.Length}칸)가 가득 찼습니다. 대상이 누락될 수 있습니다. 레이어 마스크를 좁히세요.");
            }

            int hits = 0;
            for (int i = 0; i < count; i++)
            {
                Collider overlap = Overlaps[i];
                if (!TryResolveTarget(attacker, overlap, out IDamageable target))
                    continue;

                Vector3 hitPoint = overlap.ClosestPoint(origin);
                Vector3 toTarget = hitPoint - origin;
                toTarget.y = 0f;
                if (toTarget.sqrMagnitude > range * range)
                    continue;

                // 몸이 겹칠 만큼 붙어 있으면 방향을 따지지 않는다
                if (toTarget.sqrMagnitude > 0.0001f && Vector3.Angle(forward, toTarget) > halfAngle)
                    continue;

                // 얇은 벽·기둥 너머 대상은 맞지 않는다 (플레이어 MeleeFanQuery.IsBehindWall과 같은 방식)
                if (IsBehindWall(origin, hitPoint))
                    continue;

                // 모양 검사를 통과한 뒤에 중복 제거한다 (한 대상의 다른 콜라이더가 기회를 잃지 않게)
                float amount = bonusTarget != null && target is Component component && component.transform.IsChildOf(bonusTarget.transform)
                    ? damage * bonusMultiplier
                    : damage;
                // 회피(무적)로 피해가 0이면 맞은 것으로 세지 않는다 (Rogue 등 뒤 베기 연출·소리가 회피에 나지 않게)
                if (TryHitOnce(attacker, target, hitPoint, amount, kind, attackId, alreadyHit, out DamageResult result)
                    && result.FinalAmount > 0f)
                {
                    hits++;
                }
            }

            return hits;
        }

        /// <summary>
        /// 공격자 발(origin)에서 대상 위 점까지 가슴 높이로 선을 그어 벽·바닥(Ground·Environment)에 막히면 가려진 것으로 본다.
        /// 두 끝을 같은 높이만큼 올리므로 경사로 위아래 대상은 가려지지 않는다.
        /// </summary>
        private static bool IsBehindWall(Vector3 origin, Vector3 targetPoint)
        {
            Vector3 height = Vector3.up * SightHeight;
            return Physics.Linecast(origin + height, targetPoint + height, GameLayers.TerrainMask, QueryTriggerInteraction.Ignore);
        }

        /// <summary>
        /// 콜라이더에서 피해를 줄 수 있는 대상을 찾는다. 자기 자신, 같은 편(Team.Enemy: 통·상자 포함), 죽은 대상은 거른다.
        /// 콜라이더가 자식에 있어도 루트의 Health를 찾는다. 바닥·벽은 여기서 걸러진다.
        /// </summary>
        public static bool TryResolveTarget(GameObject attacker, Collider collider, out IDamageable target)
        {
            target = null;
            if (collider.transform.IsChildOf(attacker.transform))
                return false;

            IDamageable found = collider.GetComponentInParent<IDamageable>();
            if (found == null || found.Team == Team.Enemy || !found.IsAlive)
                return false;

            target = found;
            return true;
        }

        /// <summary>
        /// 이 공격에서 아직 맞지 않은 대상이면 피해를 준다. 받아들여졌으면 true.
        /// 돌진처럼 여러 프레임에 걸치는 공격은 같은 attackId와 alreadyHit을 계속 넘긴다.
        /// </summary>
        public static bool TryHitOnce(GameObject attacker, IDamageable target, Vector3 hitPoint, float damage,
                                      DamageKind kind, int attackId, HashSet<IDamageable> alreadyHit)
        {
            return TryHitOnce(attacker, target, hitPoint, damage, kind, attackId, alreadyHit, out _);
        }

        /// <summary>
        /// 피해 결과까지 받는 판. 돌진처럼 ‘실제로 맞았는지(Accepted && FinalAmount > 0)’로 다음 행동을 정할 때 쓴다.
        /// 이미 맞은 대상이면 false이고 result는 Rejected다.
        /// </summary>
        public static bool TryHitOnce(GameObject attacker, IDamageable target, Vector3 hitPoint, float damage,
                                      DamageKind kind, int attackId, HashSet<IDamageable> alreadyHit,
                                      out DamageResult result)
        {
            result = DamageResult.Rejected;
            if (!alreadyHit.Add(target))
                return false;

            var info = new DamageInfo(damage, attacker, Team.Enemy, hitPoint, kind, SkillSlot.None, attackId, attackId);
            result = target.TakeDamage(in info);
            return result.Accepted;
        }
    }
}