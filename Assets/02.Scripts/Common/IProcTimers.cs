namespace BoneBreaker
{
    /// <summary>"6초에 한 번" 같은 특성 발동 간격. 선택지를 바꿔도 이어진다.</summary>
    public interface IProcTimers
    {
        /// <summary>간격이 지났으면 true를 돌려주고 타이머를 다시 시작한다.</summary>
        bool TryProc(TraitData trait, float interval);
    }
}
