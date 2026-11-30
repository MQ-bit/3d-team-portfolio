using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 폭탄병 자폭: 대상이 공격 거리(EnemyData.AttackRange) 안에 들어오면 그 자리에 멈춰 심지를 태우고(AttackWindup초 — 자폭이 이 적의 기본 공격),
    /// 끝나면 폭발해 반경 SpecialRange 안의 파티원과 다른 적(벽 너머 제외)에게 SpecialDamage를 주고 스스로 죽는다.
    /// 11/26 송재현: 심지가 타는 동안 FuseChaseSpeed로 대상을 따라가다가, 경고 원이 진하게 깜빡이기 시작하면(LockedProgress) 멈춘다
    /// (걸어서 반경 밖으로 나가기만 하면 피하던 것을, 달리거나 구르기로 피하게).
    /// 심지가 타는 동안은 경직·밀림으로 끊기지 않는다. 그 사이에 죽으면 폭탄이 떨어져 따로 터진다(BomberBehaviour, 심지 SpecialWarning초).
    /// </summary>
    public sealed class FuseState : IEnemyState
    {
        // 심지 시간 중 이 비율이 지나면 경고 원을 진하게 깜빡인다 (곧 터짐)
        private const float LockedProgress = 0.6f;
        // 심지 중 따라갈 때 대상과 이 거리(m) 안이면 더 다가가지 않는다 (판정 여유값)
        private const float FollowStopDistance = 1f;

        private readonly EnemyController _controller;
        private readonly BomberBehaviour _bomber;
        private readonly TelegraphView _telegraph;
        private readonly BomberFuseView _fuse;
        private readonly float _fuseSeconds;
        private readonly float _brakeSeconds;
        private float _elapsed;
        private bool _exploded;
        // 달려오던 속도로 미끄러지며 멈춘다 (ChaseState가 Exit에서 에이전트를 세우므로 BomberBehaviour가 전환 직전에 넘겨준다)
        private Vector3 _entryVelocity;
        private Vector3 _brakeVelocity;

        public FuseState(EnemyController controller, BomberBehaviour bomber, TelegraphView telegraph, BomberFuseView fuse,
                         float brakeSeconds)
        {
            _brakeSeconds = Mathf.Max(0f, brakeSeconds);
            _controller = controller;
            _bomber = bomber;
            _telegraph = telegraph;
            _fuse = fuse;
            _fuseSeconds = Mathf.Max(0f, controller.Data.AttackWindup);
        }

        public bool CanStagger => false;
        public bool CanDisplace => false;

        /// <summary>들어오기 직전의 이동 속도. Enter에서 이 속도로 미끄러지며 멈춘다(0이면 바로 멈춤).</summary>
        public void SetEntryVelocity(Vector3 velocity)
        {
            velocity.y = 0f;
            _entryVelocity = velocity;
        }

        public void Enter()
        {
            _elapsed = 0f;
            _exploded = false;
            _controller.ReleaseSlot();
            _controller.Motor.Stop();
            _brakeVelocity = _entryVelocity;
            _entryVelocity = Vector3.zero;
            _controller.Anim.PlayFuse(_fuseSeconds);
            ShowProgress();
        }

        public void Tick(float deltaTime)
        {
            if (_exploded)
                return;

            Brake(deltaTime);
            Follow(deltaTime);
            _elapsed += deltaTime;
            if (_elapsed < _fuseSeconds)
            {
                ShowProgress();
                return;
            }

            // Kill → Died → DeadState로 바뀌며 Exit가 불린다. 그 전에 다시 터지지 않게 먼저 표시한다
            _exploded = true;
            _bomber.Detonate();
        }

        public void Exit()
        {
            if (_telegraph != null)
                _telegraph.Hide();
            if (_fuse != null)
                _fuse.ResetView();
        }

        // 심지가 붙은 뒤 _brakeSeconds 동안 속도를 선형으로 줄이며 앞으로 미끄러진다 (7 m/s, 0.25초면 약 0.9m).
        // 벽(NavMesh 가장자리)에 닿으면 그 앞에서 멈춘다
        private void Brake(float deltaTime)
        {
            if (_brakeSeconds <= 0f || _elapsed >= _brakeSeconds || _brakeVelocity.sqrMagnitude < 0.01f)
                return;

            float from = 1f - _elapsed / _brakeSeconds;
            float to = 1f - Mathf.Min(_elapsed + deltaTime, _brakeSeconds) / _brakeSeconds;
            // 이번 프레임 동안 줄어드는 속도의 평균 × 시간
            float step = _brakeVelocity.magnitude * (from + to) * 0.5f * Mathf.Min(deltaTime, _brakeSeconds - _elapsed);
            if (!_controller.Motor.DashStep(_brakeVelocity, step, out _))
                _brakeVelocity = Vector3.zero;
        }

        // 미끄러지기가 끝난 뒤, 깜빡이기 전까지 대상 쪽으로 걷는다. 벽(NavMesh 가장자리)에서는 멈춘다
        private void Follow(float deltaTime)
        {
            float speed = _controller.Data.FuseChaseSpeed;
            if (speed <= 0f || !_controller.HasTarget || _elapsed < _brakeSeconds)
                return;
            if (_fuseSeconds > 0f && _elapsed / _fuseSeconds >= LockedProgress)
                return;

            Vector3 toTarget = _controller.Target.Object.transform.position - _controller.transform.position;
            toTarget.y = 0f;
            // 이미 붙어 있으면 더 다가가지 않는다 (대상을 밀어내지 않게)
            if (toTarget.sqrMagnitude < FollowStopDistance * FollowStopDistance)
                return;

            _controller.Motor.FaceTowards(_controller.transform.position + toTarget, _controller.Data.AimTurnSpeed);
            _controller.Motor.DashStep(toTarget.normalized, speed * deltaTime, out _);
        }

        private void ShowProgress()
        {
            float progress = _fuseSeconds > 0f ? Mathf.Clamp01(_elapsed / _fuseSeconds) : 1f;
            if (_fuse != null)
                _fuse.SetBurn(progress);
            if (_telegraph != null)
                _telegraph.ShowCircle(_controller.transform.position, _controller.Data.SpecialRange, progress, progress >= LockedProgress);
        }
    }
}
