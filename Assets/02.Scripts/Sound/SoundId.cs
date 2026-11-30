namespace BoneBreaker
{
    /// <summary>
    /// 소리 이름표. 코드에서는 SoundManager.Play(SoundId.Enemy_BruteCharge, 위치)처럼 부른다.
    /// 이름표 값 = 큐 에셋 이름에서 SFX_를 뗀 것 (SFX_Enemy_BruteCharge → "Enemy_BruteCharge", BGM_은 그대로).
    /// 파트별 파일(SoundId.Player.cs 등)에 나눠 두어 각자 자기 파일만 고친다. 큐를 만들고 같은 이름의 상수를 한 줄 추가하면 끝이다.
    /// 소리 목록(SoundLibrary)은 에디터가 큐 에셋을 모아 자동으로 만든다. 메뉴 BoneBreaker/Sound/이름표 점검으로 짝이 맞는지 본다.
    /// </summary>
    public static partial class SoundId
    {
        /// <summary>소리 없음.</summary>
        public const string None = "";

        /// <summary>결과 화면의 ESCAPED! 글자가 찍힐 때. 가안: 자물쇠 부서지는 소리를 임시로 쓴다.</summary>
        public const string UI_ResultStamp = nameof(UI_ResultStamp);

        /// <summary>결과 화면의 GAME OVER 글자가 찍힐 때. 예전 플레이어 사망 소리를 옮겨 왔다.</summary>
        public const string UI_GameOver = nameof(UI_GameOver);
    }
}
