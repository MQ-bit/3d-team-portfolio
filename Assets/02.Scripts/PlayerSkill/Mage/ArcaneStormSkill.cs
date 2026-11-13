using System.Collections;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 메이지 E 마력 폭풍: Windup 뒤 조준 지점(메이지 기준 최대 Range)에 Radius 폭풍을 만든다.
/// 폭풍이 남아 있는 동안 E를 다시 누르면(Recast) 메이지 기준 Range 안의 새 지점으로 옮긴다.
/// 폭풍의 피해·추적·이동은 ArcaneStormArea가 맡고, 이 스킬은 시전과 재지정만 한다.
/// 폭풍이 있는 동안에도 다른 스킬은 쓸 수 있다 (시전 상태는 Windup에서 끝난다).
/// </summary>
public class ArcaneStormSkill : SkillBehaviour
{
    // 폭풍 프리팹은 루트가 바닥 위 0.6m에 있다
    private const float EffectHeight = 0.6f;
    // 재지정한 지점으로 옮겨 가는 속도 (기획서에 값이 없음)
    private const float DefaultMoveSpeed = 6f;

    [SerializeField] private GameObject _stormPrefab;

    private ArcaneStormArea _storm;
    private float _range;
    private SpellPreparation _preparation;

    // 마법 준비가 있으면 발사 모션은 준비를 마친 뒤에 재생한다
    protected override bool DeferMotion => _preparation != null;

    protected override void Awake()
    {
        base.Awake();
        _preparation = GetComponent<SpellPreparation>();
    }

    protected override void OnFinished()
    {
        if (_preparation != null)
        {
            _preparation.Abort();
        }
    }

    public override bool IsChanneling => _storm != null && _storm.IsActive;

    public override void Recast(Vector3 aimPoint)
    {
        if (IsChanneling)
        {
            _storm.MoveTo(ClampToRange(aimPoint, _range));
        }
    }

    protected override IEnumerator Run(SkillCastContext context)
    {
        _range = context.Value(SkillKeys.Range);
        Vector3 center = ClampToRange(context.AimPoint, _range);

        yield return SpellPreparation.Wait(_preparation, this, context.Value(SkillKeys.Windup),
                                           () => PlayCastMotion(context));

        GameObject go = _stormPrefab != null
            ? Instantiate(_stormPrefab, center + Vector3.up * EffectHeight, Quaternion.identity)
            : new GameObject(nameof(ArcaneStormArea));
        _storm = go.AddComponent<ArcaneStormArea>();
        _storm.Begin(context, center, context.Value(SkillKeys.MoveSpeed, DefaultMoveSpeed), EffectHeight);
    }

    // 메이지 기준 range 안으로 자르고 메이지 발 높이에 둔다
    private Vector3 ClampToRange(Vector3 aimPoint, float range)
    {
        Vector3 offset = aimPoint - transform.position;
        offset.y = 0f;
        return transform.position + Vector3.ClampMagnitude(offset, range);
    }
}
