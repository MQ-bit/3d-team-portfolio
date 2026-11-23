using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 마법사 좌클릭 마력탄(MG11): 3발 수렴 조준점(경사를 따라 높이 결정), 발사 예약, 발사. 공통 상태·입력·취소는 MageAttack.cs.
    /// </summary>
    public partial class MageAttack
    {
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
        // 지면을 다시 쏴서 찾으면 위 1.5m·아래 1m 밖의 경사에서 놓쳐 볼트가 수평으로 나간다(사거리 8m에서 오르막 약 12°, 내리막 약 8°부터).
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

        private void Fire()
        {
            SoundManager.Play(SoundId.Player_BasicSwing, transform.position, gameObject);
            int castId = AttackIds.Next();
            int count = Mathf.RoundToInt(_basic.Get("Projectiles", 1));
            IBoltHitModifier modifier = count == 3 && FocusedFire != null ? FocusedFire.CreateVolley() : null;
            float speed = BasicProjectileSpeed;
            float damage = _basic.Get(Stat.Damage, 1);
            bool fired = false;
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
                if (delta.sqrMagnitude <= Mathf.Epsilon)
                    continue;
                if (!fired)
                {
                    fired = true;
                    damage += AmbushShot?.ConsumeBonus() ?? 0f;
                }
                CrossbowBolt projectile = Instantiate(_projectilePrefab, origin, Quaternion.LookRotation(delta));
                projectile.Launch(_combat, gameObject, delta.normalized, speed,
                    delta.magnitude + _basic.Get("DespawnAllowance", 1), damage, AttackIds.Next(), castId, hitModifier: modifier);
            }
        }
    }
}
