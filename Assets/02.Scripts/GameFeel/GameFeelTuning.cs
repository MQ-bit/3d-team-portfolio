using BoneBreaker;
using BoneBreaker.Enemy;
using UnityEngine;

/// <summary>
/// 게임필 보강 (features/GameFeelTest). GameFeel 프리팹에 하나 둔다. 수치는 GameFeelTuningData(가안)에서 읽는다.
/// HitFeedbackHub.Hit(적이 맞은 적중)을 받아 다음을 건다:
/// - 히트스톱: 조작 캐릭터의 적중에만. 시간 배율은 TimeControl로 요청하고 실제 시간으로 푼다. 다단히트가 화면을 계속 끊지 않게 쉬는 간격을 둔다.
/// - 넉백: 파티원의 평타·강공격·스킬 적중에 적을 맞은 방향으로 살짝 민다. EnemyMotor로 위치만 옮기고 상태·공격 슬롯은 건드리지 않는다
///   (경직은 EnemyHitReaction이 이미 건다). 넉백 면역, 밀 수 없는 상태(등장·사망), 이미 밀리는 중인 적은 건너뛴다.
/// - 흔들림·화면 펀치: 조작 캐릭터의 평타·강공격 적중과 처치.
/// - 마지막 처치: 파티원이 적을 처치했을 때 조작 캐릭터 주변에 살아 있는 적이 없으면 슬로모션 + 강한 흔들림·화면 펀치.
/// 저스트 회피(PerfectDodgeWatcher)도 여기의 SlowMotion·Punch를 쓴다.
/// </summary>
[DisallowMultipleComponent]
public class GameFeelTuning : MonoBehaviour
{
    [SerializeField] private GameFeelTuningData _data;
    [Tooltip("화면 펀치. 비어 있으면 같은 오브젝트에서 찾고, 없으면 펀치 없이 동작한다")]
    [SerializeField] private ScreenPunch _punch;

    private readonly object _hitStopKey = new object();
    private readonly object _slowKey = new object();
    private float _hitStopEnd;
    private float _hitStopReadyAt;
    private float _slowEnd;
    // 지금 걸어 둔 슬로모션 배율. 다른 감속(히트스톱·핑 휠)이 섞인 TimeControl.Scale과 따로 기억한다 (11/30)
    private float _slowScale = 1f;

    /// <summary>씬에 켜져 있는 인스턴스. 없으면 null (보강 연출 없이 동작).</summary>
    public static GameFeelTuning Instance { get; private set; }

    /// <summary>지금 쓰는 수치. 인스턴스가 없으면 null.</summary>
    public static GameFeelTuningData Data => Instance != null ? Instance._data : null;

    private void Awake()
    {
        if (_punch == null)
            TryGetComponent(out _punch);
    }

    private void OnEnable()
    {
        if (_data == null)
        {
            Debug.LogError($"[GameFeelTuning] {name}: GameFeelTuningData가 비어 있어 보강 연출을 끕니다.", this);
            enabled = false;
            return;
        }

        Instance = this;
        HitFeedbackHub.Hit += OnHit;
    }

    private void OnDisable()
    {
        HitFeedbackHub.Hit -= OnHit;
        if (Instance == this)
            Instance = null;

        TimeControl.Release(_hitStopKey);
        TimeControl.Release(_slowKey);
        _hitStopEnd = 0f;
        _slowEnd = 0f;
        _slowScale = 1f;
    }

    private void Update()
    {
        float now = Time.unscaledTime;
        if (_hitStopEnd > 0f && now >= _hitStopEnd)
        {
            TimeControl.Release(_hitStopKey);
            _hitStopEnd = 0f;
            _hitStopReadyAt = now + _data.HitStopCooldown;
        }

        if (_slowEnd > 0f && now >= _slowEnd)
        {
            TimeControl.Release(_slowKey);
            _slowEnd = 0f;
            _slowScale = 1f;
        }
    }

    /// <summary>히트스톱을 건다 (실제 시간 초). 이미 걸려 있으면 더 늦게 끝나는 쪽으로 늘리기만 한다. 쉬는 간격 중이면 무시한다.</summary>
    public void HitStop(float seconds)
    {
        if (seconds <= 0f || TimeControl.IsPaused)
            return;

        float now = Time.unscaledTime;
        if (_hitStopEnd <= 0f && now < _hitStopReadyAt)
            return;

        float end = now + seconds;
        if (end <= _hitStopEnd)
            return;

        _hitStopEnd = end;
        TimeControl.Set(_hitStopKey, _data.HitStopTimeScale);
    }

    /// <summary>슬로모션을 건다 (실제 시간 초). 여러 번 걸리면 가장 느린 배율·가장 늦은 끝을 쓴다.</summary>
    public void SlowMotion(float scale, float seconds)
    {
        if (seconds <= 0f || TimeControl.IsPaused)
            return;

        float end = Time.unscaledTime + seconds;
        // 겹치면 내 슬로모션끼리만 비교한다. TimeControl.Scale은 히트스톱(0.05) 등이 섞여 있어 그 값으로 굳을 수 있었다 (11/30)
        if (_slowEnd > 0f)
            scale = Mathf.Min(scale, _slowScale);
        _slowEnd = Mathf.Max(_slowEnd, end);
        _slowScale = scale;
        TimeControl.Set(_slowKey, scale);
    }

    public void Punch(float strength)
    {
        if (_punch != null)
            _punch.Play(strength, _data.PunchSeconds);
    }

    private void OnHit(HitReport report)
    {
        GameObject attacker = report.Info.Attacker;
        if (attacker == null || report.Target.Kind != TargetKind.Character)
            return;

        DamageKind kind = report.Info.Kind;
        bool killed = report.Result.IsKilled;
        bool finisher = kind == DamageKind.Heavy || IsBasicFinisher(attacker, kind);
        Vector3 hitDirection = FlatDirection(attacker.transform.position, report.Info.HitPoint);

        if (!killed && kind != DamageKind.SkillTick)
            Knockback(report.Target as Component, hitDirection, kind, finisher);

        GameObject controlled = PartyControl.Controlled;
        if (controlled != null && attacker == controlled)
            PlayAttackerFeel(report, kind, killed, finisher, hitDirection);

        if (killed && report.Info.AttackerTeam == Team.Player && IsLastEnemyNear(controlled, report.Info.HitPoint))
            PlayLastKill(report.Info.HitPoint, hitDirection, attacker);
    }

    private void PlayAttackerFeel(HitReport report, DamageKind kind, bool killed, bool finisher, Vector3 hitDirection)
    {
        float seconds = kind switch
        {
            DamageKind.Basic => finisher ? _data.HitStopHeavy : _data.HitStopBasic,
            DamageKind.Heavy => _data.HitStopHeavy,
            DamageKind.Skill => _data.HitStopSkill,
            _ => 0f,
        };
        if (killed)
            seconds = Mathf.Max(seconds, _data.HitStopKill);
        if (report.Result.ComboCount >= 3)
            seconds = Mathf.Max(seconds, _data.HitStopCombo);
        HitStop(seconds);

        GameObject attacker = report.Info.Attacker;
        Vector3 point = report.Info.HitPoint;
        if (killed)
        {
            CameraShake.Play(ShakeKind.Kill, attacker, point, hitDirection);
            Punch(_data.PunchKill);
        }
        else if (finisher)
        {
            CameraShake.Play(ShakeKind.HitHeavy, attacker, point, hitDirection);
            Punch(_data.PunchHeavy);
        }
        else if (kind == DamageKind.Basic)
        {
            CameraShake.Play(ShakeKind.HitLight, attacker, point, hitDirection);
        }
    }

    private void PlayLastKill(Vector3 point, Vector3 direction, GameObject attacker)
    {
        SlowMotion(_data.LastKillTimeScale, _data.LastKillSeconds);
        CameraShake.Play(ShakeKind.LastKill, attacker, point, direction);
        Punch(_data.PunchLastKill);
    }

    private void Knockback(Component target, Vector3 direction, DamageKind kind, bool finisher)
    {
        float distance = finisher ? _data.KnockbackHeavy
            : kind == DamageKind.Basic ? _data.KnockbackBasic
            : _data.KnockbackSkill;
        if (distance <= 0f || target == null || direction == Vector3.zero)
            return;
        if (!target.TryGetComponent(out EnemyController enemy))
            return;

        IEnemyState state = enemy.CurrentState;
        if (enemy.Data == null || enemy.Data.KnockbackImmune || state == null || !state.CanDisplace)
            return;
        // 스킬이 건 끌림·밀림을 덮어쓰지 않는다
        if (enemy.Motor == null || enemy.Motor.IsDisplaced)
            return;

        enemy.Motor.Displace(direction, distance, _data.KnockbackSeconds);
    }

    // 광전사 평타 3타처럼 연속 평타의 마지막 타는 강공격과 같은 무게로 친다
    private static bool IsBasicFinisher(GameObject attacker, DamageKind kind)
    {
        // 광폭화(R) 중에는 BerserkerAttack이 꺼져 있고 타수가 R 직전 값으로 남아 있다. 켜져 있을 때만 본다 (11/30)
        return kind == DamageKind.Basic && attacker.TryGetComponent(out BerserkerAttack berserker) && berserker.isActiveAndEnabled
            && berserker.SwingRank >= 3;
    }

    // 맞은 적은 이미 체력이 0이라 세지 않는다. 처치 지점도 조종 캐릭터 근처여야 한다 (11/30: 멀리서 동료·독이 잡아도 슬로모션이 걸렸다)
    private bool IsLastEnemyNear(GameObject controlled, Vector3 killPoint)
    {
        if (controlled == null)
            return false;

        Vector3 center = controlled.transform.position;
        Vector3 offset = killPoint - center;
        offset.y = 0f;
        return offset.sqrMagnitude <= _data.LastKillRadius * _data.LastKillRadius
            && CombatRegistry.CountNear(center, _data.LastKillRadius) == 0;
    }

    private static Vector3 FlatDirection(Vector3 from, Vector3 to)
    {
        Vector3 direction = to - from;
        direction.y = 0f;
        return direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.zero;
    }
}
