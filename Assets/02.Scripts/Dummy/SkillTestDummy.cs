using System;
using System.Collections;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 스킬 확인용 적 더미 (적 체력 구현 전까지 임시). 받은 피해·경직·끌림을 세고 로그로 남긴다. 체력은 줄지 않는다.
/// </summary>
public class SkillTestDummy : MonoBehaviour, IDamageable, IStatusReceiver, IDisplaceable
{
    public int HitCount { get; private set; }
    public float TotalDamage { get; private set; }
    public int StaggerCount { get; private set; }
    public int DisplaceCount { get; private set; }

    public Team Team => Team.Enemy;
    public TargetKind Kind => TargetKind.Character;
    public bool IsAlive => true;
    public float MoveSpeedMultiplier => 1f;

    public event Action<StatusType, bool> StatusChanged;

    private void Awake()
    {
        gameObject.layer = GameLayers.Enemy;
    }

    public DamageResult TakeDamage(in DamageInfo info)
    {
        HitCount++;
        TotalDamage += info.Amount;
        Debug.Log($"[SkillTestDummy] {name} 피해 {info.Amount:F1} ({info.Slot}, {info.Kind}, cast {info.CastId})");
        return new DamageResult(info.Amount, info.Amount, 1, false);
    }

    public void Apply(in StatusEffect effect)
    {
        if (effect.Type == StatusType.Stagger)
        {
            StaggerCount++;
        }

        Debug.Log($"[SkillTestDummy] {name} 상태 {effect.Type} {effect.Duration:F2}초");
        StatusChanged?.Invoke(effect.Type, true);
    }

    public void Displace(Vector3 direction, float distance, float duration)
    {
        DisplaceCount++;
        Debug.Log($"[SkillTestDummy] {name} 밀림 {distance:F2}m / {duration:F2}초");
        StartCoroutine(MoveOverTime(direction * distance, duration));
    }

    public bool Has(StatusType type)
    {
        return false;
    }

    public bool TryGet(StatusType type, out StatusEffect effect)
    {
        effect = default;
        return false;
    }

    public void Remove(StatusType type, SkillData sourceSkill = null)
    {
    }

    private IEnumerator MoveOverTime(Vector3 offset, float duration)
    {
        Vector3 start = transform.position;
        for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
        {
            transform.position = start + offset * (elapsed / duration);
            yield return null;
        }

        transform.position = start + offset;
    }
}
