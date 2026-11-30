namespace BoneBreaker
{
    public interface ICommandable
    {
        ClassType Class { get; }
        /// <summary>합류했고 쓰러지지 않았는지.</summary>
        bool IsAvailable { get; }
        /// <summary>조준은 동료가 스스로 계산.</summary>
        bool TryUseCompanionSkill();

        [System.Obsolete("전술은 11/11 폐지됐다. 동료 지휘는 Pings.Board.Issue로 핑을 찍는다. 구현할 때는 빈 메서드로 둔다")]
        void SetTactic(Tactic tactic);
    }
}
