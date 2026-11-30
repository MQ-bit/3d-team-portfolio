namespace BoneBreaker
{
    /// <summary>
    /// 상태 이상을 받는 쪽의 거부·감쇄 규칙 (적의 경직 내성, 지금 경직 불가 등).
    /// StatusReceiver와 같은 GameObject에 있으면 Apply 때 모두 물어본다 (하나라도 거부하면 받지 않는다). 없으면 그대로 받는다.
    /// 버프(StatusDef.Category == Buff)는 묻지 않는다. 상태 이상 면역이 버프까지 막지 않게 하기 위해서다.
    /// </summary>
    public interface IStatusFilter
    {
        /// <summary>
        /// false = 받지 않는다. duration을 줄여 내성을 적용할 수 있고, 0 이하로 만들면 받지 않는다.
        /// effect.Duration이 0(풀릴 때까지 유지)인 효과는 duration을 바꿔도 무기한으로 남는다.
        /// </summary>
        bool Filter(in StatusEffect effect, ref float duration);
    }
}
