namespace BoneBreaker
{
    // 값 추가는 맨 끝에만 하고 번호를 직접 쓴다. 순서를 바꾸거나 지우지 않는다 (SO에 저장된 번호가 바뀐다).

    /// <summary>진영. 플레이어와 동료는 Player.</summary>
    public enum Team
    {
        Player = 0,
        Enemy = 1
    }

    /// <summary>직업: 광전사, 쌍석궁, 메이지.</summary>
    public enum ClassType
    {
        Berserker = 0,
        Crossbow = 1,
        Mage = 2
    }

    public enum EnemyType
    {
        Minion = 0,
        Brute = 1,
        Rogue = 2
    }

    /// <summary>좌클릭, 우클릭, Space, Q, E, R, 패시브. None = 적 공격이나 직업 공통 수치처럼 슬롯이 없는 경우.</summary>
    public enum SkillSlot
    {
        Basic = 0,
        Heavy = 1,
        Dodge = 2,
        Q = 3,
        E = 4,
        R = 5,
        Passive = 6,
        None = 7
    }

    /// <summary>
    /// 플레이어 공격은 Basic/Heavy/Skill/SkillTick. 적은 기본 공격 Basic, 특수 스킬 Skill, 붙잡은 뒤 초당 피해 SkillTick.
    /// </summary>
    public enum DamageKind
    {
        Basic = 0,
        Heavy = 1,
        Skill = 2,
        SkillTick = 3
    }

    public enum StatusType
    {
        Knockdown = 0,
        Grabbed = 1,
        Slow = 2,
        Stagger = 3,
        Marked = 4
    }

    /// <summary>기본 1포인트, 추가 2포인트, 궁극기 1포인트.</summary>
    public enum TraitTier
    {
        Basic = 0,
        Extra = 1,
        Ultimate = 2
    }

    public enum Tactic
    {
        Aggressive = 0,
        Neutral = 1,
        Defensive = 2
    }

    /// <summary>Prop = 통·상자. 투지·증오·여세 같은 전투 보상은 Character만.</summary>
    public enum TargetKind
    {
        Character = 0,
        Prop = 1
    }

    /// <summary>막힌 벽 열기, 탈출구 버티기.</summary>
    public enum GimmickKind
    {
        BlockedWall = 0,
        EscapeHold = 1
    }

    /// <summary>수치 수정 방식. 계산 순서: 기본값 → Add 모두 → Mul 모두 → Override가 있으면 그 값.</summary>
    public enum ModOp
    {
        Add = 0,
        Mul = 1,
        Override = 2
    }
}
