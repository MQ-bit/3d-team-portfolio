using System;

namespace BoneBreaker
{
    // 값 추가는 맨 끝에만 하고 번호를 직접 쓴다. 순서를 바꾸거나 지우지 않는다 (SO에 저장된 번호가 바뀐다).

    /// <summary>
    /// 진영. 플레이어와 동료는 Player.
    /// Neutral은 공격하는 쪽(DamageInfo.AttackerTeam)에만 쓴다: 편을 가리지 않는 공격(폭탄병 폭발 등)이라 Player·Enemy 모두 맞는다.
    /// Health 등 맞는 쪽의 팀으로 두지 않는다.
    /// </summary>
    public enum Team
    {
        Player = 0,
        Enemy = 1,
        Neutral = 2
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
        Rogue = 2,
        Bomber = 3,
        Wizard = 4
    }

    public static class EnemyTypes
    {
        /// <summary>특수 몬스터인가. 잡몹(미니언·폭탄병)이 아닌 적. 등장음·체력 바·동료 AI·특성이 모두 이 기준을 쓴다.</summary>
        public static bool IsSpecial(this EnemyType type)
        {
            return type != EnemyType.Minion && type != EnemyType.Bomber;
        }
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

    [Obsolete("전술은 11/11 폐지됐다. 동료 지휘는 PingType 핑으로 한다 (동료 AI·핑 상세 기획서)")]
    public enum Tactic
    {
        Aggressive = 0,
        Neutral = 1,
        Defensive = 2
    }

    /// <summary>
    /// 동료 지휘 핑 (동료 AI·핑 상세 기획서 4.1). G 휠: 왼쪽 공격, 위 회피, 오른쪽 이동, 아래 방어, 가운데 취소. G 톡은 공격.
    /// </summary>
    public enum PingType
    {
        Attack = 0,
        Move = 1,
        Defend = 2,
        Avoid = 3
    }

    /// <summary>말풍선 종류 (상세 기획서 4.3). 말풍선 UI가 색과 모양을 고르는 데 쓴다.</summary>
    public enum SpeechKind
    {
        /// <summary>플레이어가 핑으로 내린 지시 ("Brute 잡아!"). 핑 색</summary>
        Player = 0,
        /// <summary>핑대로 따름 (흰색)</summary>
        Accept = 1,
        /// <summary>직업 방식으로 바꿔 따름: 원거리는 밖에서 (흰색)</summary>
        Adapted = 2,
        /// <summary>생존 때문에 지금은 못 하지만 곧 따름 (노란색)</summary>
        Hold = 3,
        /// <summary>넘어짐·붙잡힘으로 못 따름 (회색)</summary>
        Unable = 4,
        /// <summary>의미 없는 핑에 되묻기, 핑 대기 (회색)</summary>
        Question = 5,
        /// <summary>목표를 이뤄 핑이 끝남 (작은 흰색)</summary>
        Done = 6,
        /// <summary>핑 없이 먼저 하는 상황 알림 "도와줘!" (주황색)</summary>
        Alert = 7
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
