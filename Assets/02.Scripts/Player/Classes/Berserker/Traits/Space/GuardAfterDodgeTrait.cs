using System;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 조건 특성: 회피가 끝난 뒤 일정 시간 안에 처음 받는 적의 공격(지정한 종류) 피해를 줄인다. 발동 간격이 있다.
/// 예) 광전사 Space 기본 특성 "철갑 구르기" (구르기 뒤 1초 안 첫 일반 공격 −30%, 6초에 한 번).
/// 회피가 끝난 시각은 DodgeEndWatcher가 PlayerAnimator를 보고 기록한다 (회피 코드는 고치지 않는다).
/// </summary>
[CreateAssetMenu(menuName = "BoneBreaker/Trait Effects/Guard After Dodge", fileName = "TraitFx_")]
public class GuardAfterDodgeTrait : TraitBehaviour
{
    // 회피가 끝났다는 알림을 못 받아도 보호 연출이 남아 있지 않게 하는 최대 시간, 보호 연출을 보여 주는 최소 시간(초) (연출 파라미터)
    private const float DodgeSafetySeconds = 3f;
    private const float MinShownSeconds = 0.1f;

    [Tooltip("회피가 끝난 뒤 효과가 유지되는 시간(초)")]
    [SerializeField, Min(0f)] private float _windowSeconds;
    [Tooltip("줄이는 공격의 종류 (적의 일반 공격은 Basic)")]
    [SerializeField] private DamageKind _kind = DamageKind.Basic;
    [Tooltip("받는 피해에 곱하는 배율 (0.7 = 30% 감소)")]
    [SerializeField, Range(0f, 1f)] private float _damageMultiplier = 1f;
    [Tooltip("다시 발동하기까지의 간격(초)")]
    [SerializeField, Min(0f)] private float _interval;
    [Tooltip("회피 중·보호 시간 동안 거는 보호 버프 효과 (연출: 흑철 재질, 겹침 Overwrite). 비우면 연출 없음")]
    [SerializeField] private StatusDef _status;

    /// <summary>받는 피해에 곱하는 배율. 확인 화면이 기댓값으로 읽는다.</summary>
    public float DamageMultiplier => _damageMultiplier;

    public override IDisposable Bind(TraitHost host)
    {
        return host.Owner.TryGetComponent(out Health health) && host.Owner.TryGetComponent(out PlayerAnimator animator)
            ? new Binding(this, host, health, animator)
            : null;
    }

    private sealed class Binding : IDisposable, IDamageModifier
    {
        private readonly GuardAfterDodgeTrait _trait;
        private readonly TraitHost _host;
        private readonly Health _health;
        private readonly DodgeEndWatcher _watcher;
        private float _readyTime;   // 연출용: 이 시각부터 다시 막을 수 있다 (발동 간격은 host.Timers가 따로 센다)

        public Binding(GuardAfterDodgeTrait trait, TraitHost host, Health health, PlayerAnimator animator)
        {
            _trait = trait;
            _host = host;
            _health = health;
            _watcher = host.Owner.AddComponent<DodgeEndWatcher>();
            _watcher.Watch(animator);
            _watcher.Started += OnDodgeStarted;
            _watcher.Ended += OnDodgeEnded;
            _health.AddModifier(this);
        }

        // 회피하는 동안 보호 버프 효과를 걸어 몸이 서서히 흑철로 변하고(연출), 회피가 끝나면 보호 시간만큼으로 덮어쓴다.
        // 효과는 Overwrite 겹침이라 회피 끝에서 시간이 줄어도 그대로 바뀐다. 발동 간격 중이라 막지 못할 때는 걸지 않는다
        private void OnDodgeStarted()
        {
            if (Time.time >= _readyTime)
            {
                TraitFeedback.Buff(_host.Owner, _trait._status, DodgeSafetySeconds);
            }
        }

        private void OnDodgeEnded()
        {
            if (Time.time >= _readyTime)
            {
                TraitFeedback.Buff(_host.Owner, _trait._status, Mathf.Max(MinShownSeconds, _trait._windowSeconds));
            }
        }

        public void Dispose()
        {
            if (_watcher != null)
            {
                _watcher.Started -= OnDodgeStarted;
                _watcher.Ended -= OnDodgeEnded;
            }

            if (_health != null)
            {
                _health.RemoveModifier(this);
            }

            TraitFeedback.Unbuff(_host.Owner, _trait._status);

            if (_watcher != null)
            {
                UnityEngine.Object.Destroy(_watcher);
            }
        }

        public float Modify(in DamageInfo info, float amount)
        {
            if (amount <= 0f || info.Kind != _trait._kind || info.AttackerTeam == _health.Team || _watcher == null)
            {
                return amount;
            }

            float sinceDodge = Time.time - _watcher.LastEndTime;
            if (sinceDodge < 0f || sinceDodge > _trait._windowSeconds || !_host.Timers.TryProc(_host.Trait, _trait._interval))
            {
                return amount;
            }

            _readyTime = Time.time + _trait._interval;
            return amount * _trait._damageMultiplier;
        }
    }
}
