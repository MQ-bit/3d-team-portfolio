/// <summary>
/// 스킬 비용으로 쓰는 직업 자원을 화면이 읽는 창구. 광전사·쌍석궁의 ClassResource와 마법사의 MageOrbMana(마나)가 구현한다.
/// 자원 구슬·캐릭터 책·레벨업 카드는 직업을 가리지 않고 이 값만 읽는다.
/// </summary>
public interface IClassResource
{
    string DisplayName { get; }
    float Current { get; }
    float Max { get; }
    float Ratio { get; }
    float RegenPerSecond { get; }
}
