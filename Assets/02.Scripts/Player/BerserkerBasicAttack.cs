using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 광전사 좌클릭 연속 베기 (MG07, 기획서 광전사 4.1).
/// 좌클릭을 누르고 있으면 3타 콤보를 반복하고, 각 타의 판정 시점에 전방 부채꼴 안의 대상마다 TargetHit을 한 번씩 알린다.
/// 피해 처리는 이 이벤트를 받는 쪽에서 한다.
/// </summary>
[RequireComponent(typeof(PlayerAnimator), typeof(PlayerMovement))]
public class BerserkerBasicAttack : MonoBehaviour
{
    // shortcut: 수치를 코드 상수로 둔다. MG17에서 ClassStatsData를 읽도록 바꾼다.
    // 각 타의 시작 간격(초). 양손 도끼 모션 길이를 재생 속도로 나눈 값이다:
    // 1타 1H Slice_Diagonal 1.00(x1.0), 2타 Chop 1.63을 1.4배속한 1.16, 3타 Spin 2.40을 1.5배속한 1.60
    // (기획서의 0.35/0.40/0.55초는 모션 길이를 고려하지 않은 값이라 따르지 않는다)
    private static readonly float[] ComboIntervals = { 1.00f, 1.16f, 1.60f };

    // 각 타의 판정 시점: 손이 가장 빠르게 움직이는 지점의 시작 간격 대비 비율 (모션 속도 분석 값)
    private static readonly float[] HitTimeRatios = { 0.45f, 0.45f, 0.50f };

    private const float Range = 2.6f;
    private const float AngleDegrees = 110f;
    private const float AttackMoveSpeedScale = 0.75f;

    // 직전 타가 끝난 뒤 이 시간 안에 다시 누르지 않으면 콤보가 처음(1타)으로 돌아간다
    private const float ComboResetSeconds = 0.8f;

    private const int MaxOverlapCount = 32;

    private readonly Collider[] _overlaps = new Collider[MaxOverlapCount];
    private readonly HashSet<Transform> _hitOwners = new();

    private PlayerAnimator _animator;
    private PlayerMovement _movement;
    private int _comboIndex;
    private float _nextAttackTime;
    private float _hitTime;
    private bool _isHitPending;

    /// <summary>한 번의 베기에서 대상 하나당 한 번 호출된다. 바닥과 벽도 포함하므로 받는 쪽에서 거른다.</summary>
    public event Action<Collider> TargetHit;

    private void Awake()
    {
        _animator = GetComponent<PlayerAnimator>();
        _movement = GetComponent<PlayerMovement>();
    }

    private void Update()
    {
        if (_isHitPending && Time.time >= _hitTime)
        {
            _isHitPending = false;
            DetectTargets();
        }

        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.isPressed && Time.time >= _nextAttackTime)
            StartAttack();

        if (Time.time < _nextAttackTime)
            _movement.SetSpeedScale(this, AttackMoveSpeedScale);
        else
            _movement.ClearSpeedScale(this);
    }

    private void OnDisable()
    {
        _movement.ClearSpeedScale(this);
    }

    private void StartAttack()
    {
        // _nextAttackTime은 직전 타가 끝난 시각이다
        if (Time.time - _nextAttackTime > ComboResetSeconds)
            _comboIndex = 0;

        float interval = ComboIntervals[_comboIndex];
        _animator.PlayAttack(_comboIndex);

        _hitTime = Time.time + interval * HitTimeRatios[_comboIndex];
        _isHitPending = true;
        _nextAttackTime = Time.time + interval;
        _comboIndex = (_comboIndex + 1) % ComboIntervals.Length;
    }

    private void DetectTargets()
    {
        _hitOwners.Clear();
        Vector3 origin = transform.position;
        int count = Physics.OverlapSphereNonAlloc(origin, Range, _overlaps, ~0, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            Collider target = _overlaps[i];
            if (target.transform.IsChildOf(transform))
                continue;

            Vector3 toTarget = target.ClosestPoint(origin) - origin;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude > 0.0001f && Vector3.Angle(transform.forward, toTarget) > AngleDegrees * 0.5f)
                continue;

            // 한 대상의 콜라이더가 여러 개여도 한 번만 알린다
            Transform owner = target.attachedRigidbody != null ? target.attachedRigidbody.transform : target.transform;
            if (_hitOwners.Add(owner))
                TargetHit?.Invoke(target);
        }
    }
}
