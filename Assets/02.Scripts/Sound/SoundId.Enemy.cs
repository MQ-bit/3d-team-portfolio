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
        // 11/30 추가 (소리 파일은 기존 소리를 재료로 합성한 가안, 05.Audio/Enemy)
        public const string Enemy_Spawn = nameof(Enemy_Spawn);                           // 잡몹이 땅에서 솟아오름
        public const string Enemy_SpecialSpawn = nameof(Enemy_SpecialSpawn);             // 특수 몬스터(Brute·Rogue·마법사) 등장
        public const string Enemy_RogueStealth = nameof(Enemy_RogueStealth);             // Rogue 은신 시작
        public const string Enemy_RogueReveal = nameof(Enemy_RogueReveal);               // Rogue 은신 풀림
        public const string Enemy_RogueBackstabGlint = nameof(Enemy_RogueBackstabGlint); // 등 뒤 공격 예고 (칼 반짝임 시작)
        public const string Enemy_RogueBackstab = nameof(Enemy_RogueBackstab);           // 등 뒤 공격 적중
        public const string Enemy_BruteDash = nameof(Enemy_BruteDash);                   // Brute 돌진 출발
        public const string Enemy_BruteChargeHit = nameof(Enemy_BruteChargeHit);         // Brute 돌진이 대상에 부딪힘
        public const string Enemy_RescueKick = nameof(Enemy_RescueKick);                 // F 구출 발차기가 Rogue에 닿음
        public const string Enemy_GrabRelease = nameof(Enemy_GrabRelease);               // 붙잡기가 풀려 Rogue가 튕겨 나감
        public const string Enemy_WizardBoltImpact = nameof(Enemy_WizardBoltImpact);     // 마법탄이 벽·대상에 맞아 터짐
        public const string Enemy_MinionChatter = nameof(Enemy_MinionChatter);   // 11/30 잡몹 불평 말풍선: 해골 턱 딱딱 + 투덜 (직접 만든 것)
        public const string Enemy_WizardPossess = nameof(Enemy_WizardPossess);           // 버프 혼령이 적에게 스며듦
        public const string World_Break = nameof(World_Break);
    }
}
