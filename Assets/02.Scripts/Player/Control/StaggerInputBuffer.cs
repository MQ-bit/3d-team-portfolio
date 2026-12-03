namespace BoneBreaker
{
    /// <summary>
    /// 맞은 뒤의 짧은 경직 동안 평타·강공격·Q·E·R을 막고, 마지막으로 누른 행동 하나를 기억했다가 경직이 끝나는 프레임에 내보낸다
    /// (눌렀는데 씹힌 느낌이 없게). 강한 피격이면 이동도 막는다. Space 회피와 조준은 막지 않는다(회피를 누르면 기억한 행동은 버린다).
    /// CharacterControl이 조작 값을 공개하기 전에 거친다.
    /// </summary>
    internal sealed class StaggerInputBuffer
    {
        private enum Buffered
        {
            None,
            Heavy,
            SkillQ,
            SkillE,
            SkillR,
        }

        private Buffered _buffered;

        /// <summary>기억해 둔 행동을 버린다 (사망, 넘어짐·붙잡힘, 조종 전환).</summary>
        public void Clear()
        {
            _buffered = Buffered.None;
        }

        public void Apply(ref ControlIntent intent, PlayerReaction.StaggerKind stagger)
        {
            if (stagger == PlayerReaction.StaggerKind.None)
            {
                switch (_buffered)
                {
                    case Buffered.Heavy: intent.HeavyPressed = true; break;
                    case Buffered.SkillQ: intent.SkillQPressed = true; break;
                    case Buffered.SkillE: intent.SkillEPressed = true; break;
                    case Buffered.SkillR: intent.SkillRPressed = true; break;
                }

                _buffered = Buffered.None;
                return;
            }

            if (intent.HeavyPressed) _buffered = Buffered.Heavy;
            if (intent.SkillQPressed) _buffered = Buffered.SkillQ;
            if (intent.SkillEPressed) _buffered = Buffered.SkillE;
            if (intent.SkillRPressed) _buffered = Buffered.SkillR;
            if (intent.DodgePressed) _buffered = Buffered.None;

            intent.BasicHeld = false;
            intent.HeavyPressed = false;
            intent.SkillQPressed = false;
            intent.SkillEPressed = false;
            intent.SkillRPressed = false;
            if (stagger == PlayerReaction.StaggerKind.Strong)
                intent.Move = default;
        }
    }
}
