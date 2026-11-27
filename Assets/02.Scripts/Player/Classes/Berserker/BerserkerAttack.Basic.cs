using BoneBreaker;
using UnityEngine;

/// <summary>
/// 광전사 좌클릭 연속 베기(MG07): 콤보 3타, 타수별 판정 시점·모션 배속, 평타 판정. 공통 상태·입력·취소는 BerserkerAttack.cs.
/// </summary>
public partial class BerserkerAttack
{
    // 평타 스킬 데이터의 Values 순서가 콤보 번호다 (1타, 2타, 3타)
    private const int ComboCount = 3;
    private const string IntervalKey = "Interval";

    // 직전 행동이 끝난 뒤 이 시간(초) 안에 다시 누르지 않으면 콤보가 처음(1타)으로 돌아간다
    private const string ComboResetKey = "ComboResetTime";

    // 각 타의 판정 시점: 도끼날이 가장 빠르게 움직이는 지점의 시작 간격 대비 비율 (모션 속도 분석 값, 모션에 묶여 있어 코드에 둔다)
    // 1타 대각선 베기, 2타 반대 대각선 베기(X), 3타 회전 (BZ_Combo1~3)
    private static readonly float[] BasicHitTimeRatios = { 0.70f, 0.59f, 0.33f };

    // 각 타 모션 클립의 원래 길이(초, 배속 1). 평타 간격(Interval)에 맞춰 모션을 줄이는 배속 = 클립 길이 / 간격 (애니메이션 클립 길이라 코드에 둔다)
    private static readonly float[] BasicClipSeconds = { 0.62f, 0.54f, 1.90f };

    // 다음 타는 지금 타 모션의 이 비율 지점부터 이어 칠 수 있다. 각 타는 앞 타가 끝난 자세에서 시작하므로 끝까지 기다리지 않고 넘겨도 손 궤적이 이어진다 (연출 파라미터)
    private const float ComboAdvanceRatio = 0.7f;
    // 앞 타가 FullBody(3타 회전·내려찍기)였을 때 그 모션을 걷어 내는 시간
    private const float FullBodyToBasicBlend = 0.12f;
    // 3타 도끼 빛 밝기 (대지 베기를 1로 본 비율, 연출 파라미터)
    private const float FinisherGlowStrength = 0.6f;

    private float _nextBasicTime;   // 이 시각부터 다음 평타를 시작할 수 있다

    // 타마다 다른 휘두름 소리(1·2타 베기, 3타 회전 베기)
    private static readonly string[] BasicSwingSounds = { SoundId.Player_BasicSwing, SoundId.Player_BasicSwing2, SoundId.Player_BasicSwing3 };

    private float _basicMoveScale;
    private float _comboResetSeconds;
    private int _comboIndex;
    private int _swingIndex;

    /// <summary>가장 최근에 시작한 평타의 타수(1~3). 평타 적중(HitLanded)은 베는 순간 안에서 올라오므로, 특성이 그 안에서 읽으면 방금 맞힌 타수다.</summary>
    public int SwingRank => _swingIndex + 1;

    private void StartBasic()
    {
        if (_animator.IsCastingSkill)   // 방향을 도는 사이에 스킬이 시작됐으면 버린다
            return;

        // 타이머를 따로 돌리지 않는다: 다음 타를 시작하는 순간에만 직전 행동이 끝난 시각과 비교한다
        if (Time.time - _actionEndTime > _comboResetSeconds)
            _comboIndex = 0;

        // 앞 동작이 끝나기 전에 이어 치면, FullBody에서 돌던 모션(내려찍기·3타 회전)을 걷어 내며 아래 평타가 드러나게 한다
        if (Time.time < _actionEndTime)
            _animator.FadeOutFullBodyAttack(_isHeavy ? HeavyToBasicBlend : FullBodyToBasicBlend);

        _isHeavy = false;
        _swingIndex = _comboIndex;
        float interval = _basic.Get(IntervalKey, _swingIndex + 1) / Mathf.Max(_basic.Get(AttackSpeedMulKey, 1, 1f), 0.01f);
        _animator.PlayAttack(_swingIndex, BasicClipSeconds[_swingIndex] / Mathf.Max(interval, 0.01f));

        _pendingHit = PendingHit.Basic;
        _hitTime = Time.time + interval * BasicHitTimeRatios[_swingIndex];
        _actionEndTime = Time.time + interval;
        _nextBasicTime = Time.time + interval * ComboAdvanceRatio;
        // 1·2타는 준비·복귀 동작을 제외하고 도끼가 타격하는 구간에만 잔상을 남긴다.
        if (_swingIndex < 2)
        {
            _swingTrail.Begin(_hitTime - interval * 0.16f, _hitTime, _hitTime + interval * 0.14f, heavy: false, _swingIndex);
        }
        else
        {
            // 3타(마무리 회전 베기)는 궤적을 굵고 밝게 그리고, 베는 순간 도끼가 살짝 달아올라 번쩍인다 (대지 베기 빛보다 약하게, 불씨 없이)
            _swingTrail.Begin(_hitTime - interval * 0.22f, _hitTime, _hitTime + interval * 0.22f, heavy: false, _swingIndex);
            if (_axeGlow != null)
            {
                _axeGlow.Play(_hitTime, FinisherGlowStrength, false);
            }
        }
        // 휘두름 소리는 잔상이 시작하는 시점에 내서 타격(적중음)보다 앞서 들리게 한다. 같은 순간에 내면 두 소리가 겹쳐 뭉개진다
        float swingAt = _hitTime - interval * (_swingIndex < 2 ? 0.16f : 0.22f);
        SoundManager.PlayTuned(BasicSwingSounds[_swingIndex], transform.position, gameObject, 1f, 1f, Mathf.Max(0f, swingAt - Time.time));
        _comboIndex = (_comboIndex + 1) % ComboCount;
        SetSlowed(true, _basicMoveScale);
        _aim.Hold(interval);   // 베는 동안 그 방향을 유지하고, 끝나면 이동 방향으로 돌아간다
    }

    private void StrikeBasic()
    {
        // shortcut: 레벨 성장·특성 배율은 아직 적용하지 않는다. 데이터의 기본 피해에 투지 배율만 곱한다.
        int rank = _swingIndex + 1;
        float damage = _basic.Get(Stat.Damage, rank) * (_fury != null ? _fury.DamageMultiplier : 1f);
        float range = _basic.Get(Stat.Range, rank);
        float angle = _basic.Get(Stat.Angle, rank);

        // 한 번의 베기는 시전 하나이자 판정 하나다
        int castId = AttackIds.Next();
        int attackId = AttackIds.Next();

        Vector3 origin = transform.position;
        Vector3 forward = FlatForward();
        int count = _fan.Gather(origin, range);
        for (int i = 0; i < count; i++)
        {
            if (_fan.TryGetTarget(i, origin, out IDamageable target, out Vector3 toTarget, out Vector3 hitPoint)
                && MeleeFanQuery.IsInFan(toTarget, forward, range, angle) && _fan.TryMarkHit(target))
            {
                Deal(target, damage, hitPoint, DamageKind.Basic, SkillSlot.Basic, attackId, castId);
            }
        }
    }
}
