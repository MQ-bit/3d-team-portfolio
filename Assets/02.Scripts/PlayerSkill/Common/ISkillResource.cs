using System;

/// <summary>
/// 쿨타임 대신 자원(예: 마법사의 마법 구슬)으로 시전을 막는 방식.
/// 같은 오브젝트에 이 컴포넌트가 있으면 SkillCooldowns는 SkillData에 CostKey 값이 있는 슬롯을 쿨타임 대신 여기에 맡긴다.
/// 그래서 UI·동료 AI·CanCast는 지금처럼 SkillCooldowns만 보면 된다 (남은 시간 = 비용만큼 모일 때까지 남은 시간).
/// </summary>
public interface ISkillResource
{
    /// <summary>스킬 비용을 읽을 SkillData 키.</summary>
    string CostKey { get; }

    /// <summary>cost짜리 스킬을 지금 몇 번 쓸 수 있는지 (0이면 못 쓴다).</summary>
    int GetUses(int cost, int manaCost);

    /// <summary>cost만큼 모일 때까지 남은 시간(초). 이미 있으면 0.</summary>
    float GetRemaining(int cost, int manaCost);

    /// <summary>UI 진행률의 분모: 빈 상태에서 cost만큼 모이는 시간.</summary>
    float GetDuration(int cost, int manaCost);

    void Spend(int cost, int manaCost);

    /// <summary>회복을 seconds만큼 앞당긴다 (쿨타임 감소 효과가 여기로 온다). 실제로 앞당긴 초.</summary>
    float Advance(float seconds);

    /// <summary>가득 채운다 (쿨타임 초기화가 여기로 온다).</summary>
    void Refill();

    event Action Changed;
}
