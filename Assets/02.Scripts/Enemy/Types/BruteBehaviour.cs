namespace BoneBreaker.Enemy
{
    /// <summary>
    /// Brute: 느리고 단단한 특수 몬스터. 공격 슬롯을 쓰지 않고 대상에게 곧장 간다 (EnemyData.UsesAttackSlot = false).
    /// 등장 1.2초, 공격 각도 100°는 프리팹(Brute Variant) 인스펙터 값이다.
    /// TODO(HJ13): 돌진(ChargeState: 조준 → 고정 → 돌진 → 숨 고르기)과 벽 충돌 기절(WallStunState)을 BuildSpecialStates·PickSpecialState에 추가한다.
    /// </summary>
    public sealed class BruteBehaviour : EnemyBehaviour
    {
    }
}
