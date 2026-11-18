namespace BoneBreaker
{
    /// <summary>
    /// 소리 이름표. 코드에서는 큐 에셋 대신 이것으로 부른다: SoundManager.Play(SoundId.Enemy_BruteCharge, 위치).
    /// 이름은 「사운드 큐 설계표」의 키에서 SFX_를 뗀 것이다. 이름표와 큐의 짝은 SoundLibrary 에셋에 있다.
    /// 숫자 값은 에셋에 저장되므로 이미 있는 이름표의 숫자는 바꾸지 않는다. 새 소리는 같은 묶음의 빈 번호를 쓴다.
    /// </summary>
    public enum SoundId
    {
        None = 0,

        // 플레이어 (김문규)
        Player_BasicSwing = 100,
        Player_BasicHit = 101,
        Player_HeavySwing = 102,
        Player_HeavyHit = 103,
        Player_Dodge = 104,
        Player_Hurt = 105,
        Player_GrabStart = 106,
        Player_GrabLoop = 107,
        Player_Footstep = 108,
        Player_Death = 109,

        // 스킬 (송재욱)
        Skill_LeapSlam_Jump = 200,
        Skill_LeapSlam_Land = 201,
        Skill_Whirlwind_Loop = 202,
        Skill_Whirlwind_Hit = 203,
        Skill_Berserk = 204,
        Skill_HungeringBolt_Fire = 205,
        Skill_HungeringBolt_Hit = 206,
        Skill_ArrowRain_Cast = 207,
        Skill_ArrowRain_Loop = 208,
        Skill_ArrowRain_Hit = 209,
        Skill_Strafe_Loop = 210,
        Skill_Strafe_Hit = 211,
        Skill_Beam_Charge = 212,
        Skill_Beam_Loop = 213,
        Skill_Beam_Hit = 214,
        Skill_Storm_Cast = 215,
        Skill_Storm_Loop = 216,
        Skill_Storm_Hit = 217,
        Skill_Orb_Cast = 218,
        Skill_Orb_Pull = 219,
        Skill_Orb_Explode = 220,
        Combo_Hit = 221,

        // UI (송재욱, 핑은 송재현)
        UI_Command = 300,
        UI_SkillReady = 301,
        UI_Denied = 302,
        UI_LevelUp = 303,
        UI_ExpPickup = 304,
        UI_Click = 305,
        UI_PingWheel = 306,
        UI_Ping = 307,

        // 배경음악
        BGM_Explore = 400,
        BGM_Combat = 401,
        BGM_Holdout = 402,

        // 적 (김호준)
        Enemy_Hurt = 500,
        Enemy_Death = 501,
        Enemy_BruteCharge = 502,
        Enemy_RoguePounce = 503,
        Enemy_BombDrop = 504,
        Enemy_BombFuse = 505,
        Enemy_BombBlast = 506,
        World_Break = 507,

        // 맵·기믹·동료 (송재현)
        Gimmick_JailChain = 600,
        Gimmick_JailBars = 601,
        Gimmick_CompanionJoin = 602,
        Gimmick_WallActivate = 603,
        Gimmick_WallOpen = 604,
        Gimmick_ExitOpen = 605,
        Gimmick_TrapWarn = 606,
        Gimmick_TrapSpike = 607,
        Gimmick_Lever = 608,
        Gimmick_HoldoutStart = 609,
        Companion_Downed = 610,
        Companion_Revive = 611
    }
}
