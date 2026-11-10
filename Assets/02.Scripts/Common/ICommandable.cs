namespace BoneBreaker
{
    public interface ICommandable
    {
        ClassType Class { get; }
        /// <summary>합류했고 쓰러지지 않았는지.</summary>
        bool IsAvailable { get; }
        /// <summary>조준은 동료가 스스로 계산.</summary>
        bool TryUseCompanionSkill();
        void SetTactic(Tactic tactic);
    }
}
