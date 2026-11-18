namespace BoneBreaker
{
    /// <summary>소리 분류. 분류마다 볼륨과 줄이기 효과가 따로 걸린다 (SoundSettings).</summary>
    public enum SoundCategory
    {
        Warning = 0,
        /// <summary>플레이어·동료가 함께 쓰는 공격·스킬·피격 소리. 시전자가 동료면 매니저가 Companion으로 바꾼다.</summary>
        Character = 1,
        Companion = 2,
        Enemy = 3,
        World = 4,
        UI = 5,
        BGM = 6
    }

    /// <summary>재생 자리가 모자랄 때의 순서. 높을수록 남는다.</summary>
    public enum SoundPriority
    {
        Low = 0,
        Normal = 1,
        High = 2,
        /// <summary>절대 버리지 않는다. 다른 소리를 밀어내고라도 낸다.</summary>
        Essential = 3
    }

    /// <summary>이 소리가 날 때 다른 분류를 잠깐 줄이는 효과. 값은 SoundSettings.</summary>
    public enum DuckPreset
    {
        None = 0,
        Warning = 1,
        Impact = 2,
        Hurt = 3,
        Ultimate = 4,
        BigEvent = 5,
        Death = 6
    }
}
