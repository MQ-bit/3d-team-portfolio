using BoneBreaker;
using UnityEngine;

/// <summary>
/// 공격 확인용 임시 대상 (MG07). 맞으면 피해를 받아들이고 마지막으로 받은 정보를 남긴다.
/// 실제 체력 컴포넌트(Health)가 올라오면 이 컴포넌트는 지운다.
/// </summary>
public class TrainingDummy : MonoBehaviour, IDamageable
{
    public Team Team => Team.Enemy;

    public TargetKind Kind => TargetKind.Character;

    private void Awake()
    {
        gameObject.layer = GameLayers.Enemy;
    }

    public bool IsAlive => true;

    public int HitCount { get; private set; }

    public DamageInfo LastInfo { get; private set; }

    public DamageResult TakeDamage(in DamageInfo info)
    {
        if (info.AttackerTeam == Team)
            return DamageResult.Rejected;

        HitCount++;
        LastInfo = info;
        return new DamageResult(info.Amount, info.Amount, 1, false);
    }
}
