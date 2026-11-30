using BoneBreaker;
using UnityEngine;

/// <summary>
/// 쌍석궁 좌클릭 연사: 좌우 석궁 번갈아 발사, 입력 순간 고정한 조준점·경사 각도로 모이는 볼트. 공통 상태·입력·취소는 RogueAttack.cs.
/// </summary>
public partial class RogueAttack
{
    private const string IntervalKey = "Interval";
    // 평타 공격 속도 배율. 실제 간격 = Interval / 배율. 에셋 값만 바꿔 밸런스를 조절한다 (없으면 1배)
    private const string AttackSpeedMulKey = "AttackSpeedMul";

    // 평타 모션 한 주기(Shoot 상태 속도 1일 때): 사격 클립 1.6초의 1/4. 공속이 빨라져 간격이 이보다 짧아지면 그 비율만큼 모션을 빠르게 재생한다.
    // shortcut: 간격 하한을 두지 않았다. 0.2초 아래로는 모션이 뭉개지므로 공속 특성이 들어올 때 하한을 정한다.
    private const float ClipCycleSeconds = 0.4f;

    private const string ProjectileSpeedKey = "ProjectileSpeed";

    // 조준점이 발사 위치에서 이보다 가까우면 조준점 대신 입력 순간의 방향으로 쏜다 (방향이 뒤집히는 것을 막는다)
    private const float MinConvergeDistance = 1f;

    private const int Right = 0;
    private const int Left = 1;

    // 특성 "사냥꾼의 연사"처럼 평타 간격이 기본보다 짧으면, 끊김 없이 이 발 수만큼 쏠 때마다 발밑에 금빛 리듬 고리를 퍼뜨린다 (연출 파라미터)
    private const int RhythmShots = 4;
    // 다음 발이 간격의 이 배수 안에 나가야 연속으로 본다 (연출 파라미터)
    private const float RhythmGapScale = 2f;

    private float _moveScale;
    private float _damage;
    private float _range;
    private float _boltSpeed;
    private float _boltSpawnDelay;   // 모션 시작부터 볼트가 나가기까지. 공속이 빨라지면 모션과 같은 비율로 짧아진다
    private int _shotIndex;
    private bool _hasPendingBolt;
    private float _boltTime;
    private int _boltSide;
    private Vector3 _shotDirection;
    private Vector3 _shotAimPoint;
    private bool _hasShotAimPoint;
    private float _shotPitch;   // 입력 순간의 경사 각도 (오르막이면 +). 볼트가 지형을 따라 날아가게 한다
    private float _shotRange;
    private int _rhythmCount;
    private float _rhythmDeadline;
    internal LongRangeVolleyTrait LongRangeVolley { get; set; }

    public float BasicRange => _range * (LongRangeVolley != null ? LongRangeVolley.RangeMultiplier(_hatred) : 1f);

    public float BasicInterval
    {
        get
        {
            float interval = _basic.Get(IntervalKey, 1);
            interval = _traits?.Stats.Resolve(SkillSlot.Basic, IntervalKey, interval) ?? interval;
            return interval / Mathf.Max(_basic.Get(AttackSpeedMulKey, 1, 1f), 0.01f);
        }
    }

    private void StartBasic()
    {
        if (_animator.IsCastingSkill)   // 방향을 도는 사이에 스킬이 시작됐으면 버린다
            return;

        float interval = BasicInterval;
        _shotRange = BasicRange;

        // 공속이 빨라 간격이 모션 한 주기보다 짧아지면 그만큼 빠르게 재생한다 (모션을 새로 굽지 않는다)
        float speed = ClipCycleSeconds / interval;
        if (_hasAttackSpeed)
            _model.SetFloat(AttackSpeedHash, speed);

        // 0은 오른손, 1은 왼손: 쏠 때마다 번갈아 쏜다 (애니메이터가 ComboIndex로 팔을 고른다)
        int side = _shotIndex;
        _animator.PlayAttack(side);
        if (_arms != null)
            _arms.Kick(side == Right ? RogueMotionBake.Right : RogueMotionBake.Left, speed);

        _hasPendingBolt = true;
        _boltSide = side;
        _boltTime = Time.time + _boltSpawnDelay / speed;

        _shotIndex = 1 - _shotIndex;
        _actionEndTime = Time.time + interval;
        _aim.Hold(interval);
        SetSlowed(true, _moveScale);
        PlayRhythm(interval);
    }

    // 평타 간격이 기본보다 짧을 때만(공속 특성) 연속 RhythmShots발마다 발밑 펄스 (TraitFeedbackPlayer가 직업 색으로 칠한다)
    private void PlayRhythm(float interval)
    {
        float baseInterval = _basic.Get(IntervalKey, 1) / Mathf.Max(_basic.Get(AttackSpeedMulKey, 1, 1f), 0.01f);
        if (interval >= baseInterval - 0.001f)
        {
            _rhythmCount = 0;
            return;
        }

        _rhythmCount = Time.time <= _rhythmDeadline ? _rhythmCount + 1 : 1;
        _rhythmDeadline = Time.time + interval * RhythmGapScale;
        if (_rhythmCount % RhythmShots == 0)
        {
            TraitFeedback.Pulse(gameObject);
        }
    }

    private void FireBolt(int side)
    {
        Vector3 origin = MuzzlePosition(side == Right ? _rightMuzzle : _leftMuzzle);
        SoundManager.Play(SoundId.Player_BasicSwing, origin, gameObject);

        // 좌우 발사 위치에서 평행하게 쏘면 정면 적을 놓치므로, 입력 순간에 고정한 조준점 쪽으로 수평 방향을 모은다.
        Vector3 direction = _shotDirection;
        if (_hasShotAimPoint)
        {
            Vector3 toAim = _shotAimPoint - origin;
            toAim.y = 0f;
            if (toAim.magnitude >= MinConvergeDistance)
                direction = toAim.normalized;
        }

        // 경사에서는 볼트가 경사면과 평행하게 날아간다 (수평으로 쏘면 오르막에서 몇 m 앞 경사면에 박힌다)
        direction = _aim.WithPitch(direction, _shotPitch);

        CrossbowBolt bolt = Instantiate(_boltPrefab, origin, Quaternion.LookRotation(direction));
        if (_muzzleFlashPrefab != null)
            Instantiate(_muzzleFlashPrefab, origin, Quaternion.LookRotation(direction));

        // 한 발은 시전 하나이자 판정 하나다
        int castId = AttackIds.Next();
        int attackId = AttackIds.Next();
        // 경사에서는 볼트가 경사 방향으로 날아가므로, 수평으로 사거리만큼 가도록 경사면 길이로 늘린다
        bolt.Launch(_combatEvents, gameObject, direction, _boltSpeed, _shotRange / Mathf.Cos(_shotPitch * Mathf.Deg2Rad), _damage, attackId, castId);
    }
}
