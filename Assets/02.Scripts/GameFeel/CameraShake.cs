using UnityEngine;

/// <summary>카메라 쉐이크 종류. 세기·주파수는 CameraShaker의 프리셋 표에서 종류별로 정한다.</summary>
public enum ShakeKind
{
    PlayerHit = 0,
    LeapSlam = 1,
    BerserkBurst = 2,
    BerserkBonusHit = 3,
    ArcaneOrb = 4,
    BruteCharge = 5,
    RoguePounce = 6,
    // 광폭화 중 모든 공격·행동에 들어가는 아주 약한 흔들림
    BerserkAction = 7,
    // 광전사 E 발도 베기가 시작되는 순간의 짧고 날카로운 흔들림
    BerserkSlash = 8,
    // 아래는 게임필 보강(GameFeelTuning)이 조작 캐릭터의 적중·처치에 거는 흔들림
    // 평타 적중: 아주 짧고 약하게
    HitLight = 9,
    // 강공격·평타 마무리 타 적중
    HitHeavy = 10,
    // 처치
    Kill = 11,
    // 주변의 마지막 적 처치 (슬로모션과 함께)
    LastKill = 12
}

/// <summary>
/// 카메라 쉐이크 요청 창구. 스킬·피격 코드는 여기의 Play만 부르고, 실제 흔들림은 씬의 CameraShaker(GameFeel 프리팹)가 낸다.
/// 씬에 CameraShaker가 없으면 아무 일도 하지 않는다.
/// </summary>
public static class CameraShake
{
    private static CameraShaker _shaker;

    /// <summary>
    /// 카메라를 흔든다.
    /// source: 흔들림을 일으킨 캐릭터. 조작 중인 캐릭터가 아니면(동료) 약하게, 멀수록 더 약하게 흔든다. null이면 감쇠 없음.
    /// position: 충격이 일어난 지점 (동료 감쇠 거리의 기준).
    /// direction: 첫 순간 화면이 밀리는 월드 방향. Vector3.zero면 방향 없이 떨기만 한다.
    /// </summary>
    public static void Play(ShakeKind kind, GameObject source, Vector3 position, Vector3 direction)
    {
        if (_shaker != null)
        {
            _shaker.Play(kind, source, position, direction);
        }
    }

    public static void Register(CameraShaker shaker)
    {
        _shaker = shaker;
    }

    public static void Unregister(CameraShaker shaker)
    {
        if (_shaker == shaker)
        {
            _shaker = null;
        }
    }

    // 도메인 리로드를 꺼도 지난 플레이의 참조가 남지 않게 한다
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlayStart()
    {
        _shaker = null;
    }
}
