namespace BoneBreaker
{
    /// <summary>적·부서지는 물건 소리 이름표 (김호준). 큐: 06.ScriptableObjects/Sound/Enemy/</summary>
    public static partial class SoundId
    {
        public const string Enemy_Hurt = nameof(Enemy_Hurt);
        public const string Enemy_Death = nameof(Enemy_Death);
        public const string Enemy_BruteCharge = nameof(Enemy_BruteCharge);
        public const string Enemy_RoguePounce = nameof(Enemy_RoguePounce);
        public const string Enemy_BombDrop = nameof(Enemy_BombDrop);
        public const string Enemy_BombFuse = nameof(Enemy_BombFuse);
        public const string Enemy_BombBlast = nameof(Enemy_BombBlast);
        public const string Enemy_WizardBolt = nameof(Enemy_WizardBolt);   // 적 마법사 마법탄 발사
        public const string Enemy_WizardBuff = nameof(Enemy_WizardBuff);   // 적 마법사 버프 시전 시작
        public const string Enemy_AttackSwing = nameof(Enemy_AttackSwing);         // 적 기본 공격 휘두름 (판정 순간, Brute 2연타는 두 번, 종류별 음높이) 11/25
        public const string Enemy_BruteArmorBreak = nameof(Enemy_BruteArmorBreak); // Brute 갑옷이 깨지는 순간 11/25
        public const string Enemy_BruteWallStun = nameof(Enemy_BruteWallStun);     // Brute 돌진이 벽(또는 광폭화 광전사)에 부딪혀 기절 11/25
        public const string Enemy_RoguePounceLand = nameof(Enemy_RoguePounceLand); // Rogue 덮치기 착지 (붙잡든 빗나가든) 11/25
        public const string World_Break = nameof(World_Break);
    }
}
