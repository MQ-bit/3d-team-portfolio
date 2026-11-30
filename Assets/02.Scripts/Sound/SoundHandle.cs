namespace BoneBreaker
{
    /// <summary>재생한 소리 하나를 가리킨다. 반복 소리를 끌 때 쓴다. 재생되지 않았으면 IsValid가 false.</summary>
    public readonly struct SoundHandle
    {
        public readonly int Id;

        public SoundHandle(int id)
        {
            Id = id;
        }

        public bool IsValid => Id != 0;

        /// <summary>줄여서 끈다. 이미 끝났거나 재생되지 않은 핸들이어도 된다.</summary>
        public void Stop()
        {
            SoundManager.Stop(this);
        }
    }
}
