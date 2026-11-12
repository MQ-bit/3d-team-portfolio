namespace BoneBreaker.Enemy
{
    /// <summary>
    /// Rogue: 빠른 특수 몬스터. 공격 슬롯을 쓰지 않고 대상에게 곧장 간다 (EnemyData.UsesAttackSlot = false).
    /// 공격 각도 90°는 프리팹(Rogue Variant) 인스펙터 값이다.
    /// TODO(HJ15~17): 옆으로 돌아 접근(FlankState, CreateChaseState로 교체), 덮치기(PounceState), 붙잡기(GrabState)를 추가한다.
    /// </summary>
    public sealed class RogueBehaviour : EnemyBehaviour
    {
    }
}
