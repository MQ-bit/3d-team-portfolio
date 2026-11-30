namespace BoneBreaker
{
    /// <summary>
    /// 조종 흐름에 속한 컴포넌트의 실행 순서(DefaultExecutionOrder). 숫자가 작을수록 먼저 돈다.
    /// 흐름: Intent 만들기 → 이동 → 조준 → 직업 행동 → (기본 0: CompanionBrain 등) → 동료의 몸.
    /// 순서를 바꾸면 Intent를 한 프레임 늦게 읽는 일이 생기므로, 여기서만 숫자를 정하고 각 컴포넌트는 이름으로 가져다 쓴다.
    /// </summary>
    public static class ControlOrder
    {
        /// <summary>CharacterControl: 이동·조준·공격이 같은 프레임의 Intent를 읽도록 가장 먼저 돈다.</summary>
        public const int Control = -300;

        /// <summary>PlayerMovement: Intent.Move를 읽어 이동한다.</summary>
        public const int Movement = -200;

        /// <summary>PlayerAim: 이동 뒤에 바라볼 방향과 조준점을 정한다.</summary>
        public const int Aim = -100;

        /// <summary>PlayerDodge: 회피(마법사는 순간이동). 공격보다 먼저 돌아야 같은 프레임에 공격 준비를 끊고 공격이 회피 중임을 안다.</summary>
        public const int Dodge = -75;

        /// <summary>MageAttack: 메이지 평타·충격파.</summary>
        public const int MageAttack = -50;

        /// <summary>CompanionBody: 기본 순서(0)인 CompanionBrain이 판단한 뒤에 그 결과를 Intent로 넣는다.</summary>
        public const int CompanionBody = 10;
    }
}
