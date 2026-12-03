namespace BoneBreaker
{
    /// <summary>
    /// 받는 피해를 바꾸거나 막는 창구: 피해 수정자 등록과 시간 무적. Health가 구현한다.
    /// 회피처럼 체력 값은 필요 없고 피해만 막으면 되는 코드가 Health 클래스 대신 이것에 의존한다.
    /// </summary>
    public interface IDamageGate
    {
        bool IsInvulnerable { get; }

        void SetInvulnerable(float seconds);

        void AddModifier(IDamageModifier modifier);

        void RemoveModifier(IDamageModifier modifier);
    }
}
