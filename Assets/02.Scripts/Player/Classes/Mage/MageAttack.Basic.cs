using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 마법사 좌클릭 마력탄(MG11): 3발 수렴 조준점(경사를 따라 높이 결정), 발사 예약, 발사. 공통 상태·입력·취소는 MageAttack.cs.
    /// </summary>
    public partial class MageAttack
    {
        private const float MinConvergeDistance = 1f;   // 조준점이 총구 앞 이 거리보다 가까우면 탄을 모으지 않는다(쌍석궁과 같은 값)
        // 특성 "빠른 마력탄"처럼 탄속이 기본보다 빠르면 꼬리를 그 비율만큼 길게(시간 × 비율), 가늘게(폭 ÷ 비율^TrailThinPower) 늘여 속도감을 준다 (연출 파라미터)
        private const float TrailThinPower = 1.5f;

        private SkillData _basic;
        private Vector3 _target;
        private float _nextShot;
        private bool _turning;
        private bool _pending;
        private float _fireTime;
        private int _stroke;

        internal FocusedFireTrait FocusedFire { get; set; }
        internal IAmbushShot AmbushShot { get; set; }

        public float BasicProjectileSpeed => TraitValue(SkillSlot.Basic, "ProjectileSpeed", _basic.Get("ProjectileSpeed", 1));

        private bool BasicHeld => _control.Intent.BasicHeld;

        // 평타 입력 순간의 조준점(세 발이 모이는 곳): 커서 방향으로 사거리까지, 높이는 경사를 따른다.
        // 사거리 안이면 커서가 가리킨 실제 지면 높이를 쓴다. 사거리 끝에서 잘렸거나 커서가 없으면 입력 순간의 조준 각도(AimPitch)로 이어서 올린다.
        // 지면을 다시 쏴서 찾으면 위 1.5m·아래 1m 밖의 경사에서 놓쳐 볼트가 수평으로 나간다(사거리 8m 기준 오르막 약 12°, 내리막 약 8°부터. 사거리가 길수록 더 완만한 경사에서 놓친다).
        private Vector3 AimTarget()
        {
            float range = _basic.Get(Stat.Range, 1);
            Vector3 offset = _aim.HasAimInput ? _aim.AimPoint - transform.position : _aim.AttackDirection * range;
            float cursorHeight = offset.y;   // 커서가 가리킨 지면이 내 발보다 높은(낮은) 만큼
            offset.y = 0f;
            bool beyondRange = offset.magnitude > range;
            offset = Vector3.ClampMagnitude(offset, range);

            float pitch = _aim.HasAimInput ? _aim.AimPitch : 0f;
            float height = _aim.HasAimInput && !beyondRange ? cursorHeight : offset.magnitude * Mathf.Tan(pitch * Mathf.Deg2Rad);
            return transform.position + offset + Vector3.up * (height + _basic.Get("MuzzleHeight", 1));
        }

        private void StartAttack()
        {
            _turning = false;
            if (Blocked || _animator.IsDodging || _animator.IsCastingSkill || !BasicHeld)
            {
                return;
            }

            float interval = _basic.Get("Interval", 1);
            _nextShot = Time.time + interval;
            _fireTime = Time.time + _basic.Get(Stat.Windup, 1);
            _pending = true;
            _animator.PlayAttack(_stroke); // 안쪽 베기(0)와 바깥쪽 베기(1)를 번갈아 쓴다.
            _stroke ^= 1;
            _aim.Hold(interval);
            _movement.SetSpeedScale(this, _basic.Get(Stat.MoveSpeedMul, 1, 1f));
        }

        // 탄속 비율(이번 ÷ 기본)만큼 꼬리를 길고 가늘게 한다. 기본 속도 이하면 프리팹 그대로 둔다
        private void StretchTrail(CrossbowBolt projectile, float speed)
        {
            float baseSpeed = _basic.Get("ProjectileSpeed", 1);
            if (baseSpeed <= 0f || speed <= baseSpeed * 1.01f)
                return;

            float ratio = speed / baseSpeed;
            foreach (TrailRenderer trail in projectile.GetComponentsInChildren<TrailRenderer>())
            {
                trail.time *= ratio;
                trail.widthMultiplier /= Mathf.Pow(ratio, TrailThinPower);
            }
        }

        private void Fire()
        {
            SoundManager.Play(SoundId.Player_BasicSwing, transform.position, gameObject);
            int castId = AttackIds.Next();
            int count = Mathf.RoundToInt(_basic.Get("Projectiles", 1));
            IBoltHitModifier modifier = count == 3 && FocusedFire != null ? FocusedFire.CreateVolley(gameObject) : null;
            float speed = BasicProjectileSpeed;
            float damage = _basic.Get(Stat.Damage, 1);
            int maxTargets = Mathf.RoundToInt(_basic.Get("MaxTargets", 1, 1f));
            bool fired = false;
            float range = _basic.Get(Stat.Range, 1);
            // 몸에서 조준점으로 가는 방향: 조준점이 총구 바로 앞이면 모으지 않고 이 방향으로 평행하게 쏜다
            Vector3 forward = _target - (transform.position + Vector3.up * _basic.Get("MuzzleHeight", 1));
            if (forward.sqrMagnitude <= 0.0001f)
                forward = transform.forward;
            for (int i = 0; i < count; i++)
            {
                float side = i - (count - 1) * 0.5f;
                Vector3 origin = _muzzle != null
                    ? _muzzle.position + transform.right * (side * _basic.Get("MuzzleSpacing", 1))
                    : transform.position + Vector3.up * _basic.Get("MuzzleHeight", 1) + transform.forward * _basic.Get("MuzzleForward", 1) +
                      transform.right * (side * _basic.Get("MuzzleSpacing", 1));
                if (_aim.TryGroundHeight(origin, out float ground))
                    origin.y = Mathf.Max(origin.y, ground + _basic.Get("GroundClearance", 1));
                Vector3 delta = _target - origin;
                if (Vector3.Dot(delta, forward.normalized) < MinConvergeDistance)
                    delta = forward;
                if (delta.sqrMagnitude <= Mathf.Epsilon)
                    continue;
                if (!fired)
                {
                    fired = true;
                    damage += AmbushShot?.ConsumeBonus() ?? 0f;
                }
                Vector3 direction = delta.normalized;
                if (direction == Vector3.zero)
                    direction = forward.normalized;
                CrossbowBolt projectile = Instantiate(_projectilePrefab, origin, Quaternion.LookRotation(direction));
                // 조준점에서 사라지지 않고 쌍석궁처럼 총구에서 수평으로 사거리만큼 날아간다(경사면 길이로 환산). 조준점까지는 최소한 간다
                // shortcut: 가파른 방향(60° 이상)은 환산을 막아 비행 거리가 사거리의 2배를 넘지 않게 한다, 위·아래로 크게 쏘는 기능이 생기면 다시 본다
                float horizontal = Mathf.Max(new Vector2(direction.x, direction.z).magnitude, 0.5f);
                projectile.Launch(_combat, gameObject, direction, speed,
                    Mathf.Max(delta.magnitude, range / horizontal) + _basic.Get("DespawnAllowance", 1),
                    damage, AttackIds.Next(), castId, hitModifier: modifier, maxTargets: maxTargets);
                StretchTrail(projectile, speed);
            }
        }
    }
}
