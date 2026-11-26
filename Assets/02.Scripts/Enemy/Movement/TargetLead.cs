using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 대상의 수평 이동 속도를 매 프레임 위치로 어림해, 몇 초 뒤 있을 자리를 내다본다 (11/26 송재현, 예측 조준).
    /// 특수 몬스터의 핵심 스킬(돌진·덮치기·마법탄)이 경고 시작 때 자리를 노려서 걷기만 해도 빗나가던 문제를 막는다.
    /// 구르기·순간이동처럼 한 프레임에 크게 움직이면 속도가 튀므로 MaxSpeed로 자르고, 부드럽게 따라가게 섞는다.
    /// 스킬 상태가 하나씩 갖고, 조준하는 동안 Sample을 부른다.
    /// </summary>
    public sealed class TargetLead
    {
        // 속도를 섞는 빠르기(1/초). 클수록 방향 전환에 빨리 반응한다 (연출·판정 여유값)
        private const float Smoothing = 10f;
        // 이보다 빠른 속도는 구르기·순간이동으로 보고 자른다 (m/s, 판정 여유값)
        private const float MaxSpeed = 7f;
        // 조준점(바닥 경고)이 새 예측 자리로 따라가는 빠르기(1/초). 방향을 틀어 예측이 바뀌어도 순간이동하지 않고 미끄러지듯 옮긴다 (연출 값)
        private const float AimFollow = 6f;

        private Vector3 _last;
        private bool _hasLast;
        private Vector3 _velocity;
        private Vector3 _aim;
        private bool _hasAim;

        public Vector3 Velocity => _velocity;

        public void Reset()
        {
            _hasLast = false;
            _velocity = Vector3.zero;
            _hasAim = false;
        }

        public void Sample(Vector3 position, float deltaTime)
        {
            if (_hasLast && deltaTime > 0f)
            {
                Vector3 velocity = (position - _last) / deltaTime;
                velocity.y = 0f;
                velocity = Vector3.ClampMagnitude(velocity, MaxSpeed);
                _velocity = Vector3.Lerp(_velocity, velocity, 1f - Mathf.Exp(-Smoothing * deltaTime));
            }

            _last = position;
            _hasLast = true;
        }

        /// <summary>
        /// 바닥 경고가 가리킬 조준점. desired(예측 자리)로 바로 옮기지 않고 부드럽게 따라간다. 처음 부르면 desired에서 시작한다.
        /// 스킬은 이 점을 노리므로 경고에 보이는 자리와 실제로 노리는 자리가 같다.
        /// </summary>
        public Vector3 Track(Vector3 desired, float deltaTime)
        {
            if (!_hasAim)
            {
                _aim = desired;
                _hasAim = true;
                return _aim;
            }

            _aim = Vector3.Lerp(_aim, desired, 1f - Mathf.Exp(-AimFollow * Mathf.Max(0f, deltaTime)));
            return _aim;
        }

        /// <summary>seconds초 뒤 예상 자리. ratio(EnemyData.AimLeadRatio) 0이면 지금 자리, 1이면 지금 속도 그대로 간다고 본다.</summary>
        public Vector3 Predict(Vector3 position, float seconds, float ratio)
        {
            return position + _velocity * (Mathf.Max(0f, seconds) * Mathf.Max(0f, ratio));
        }
    }
}
