using System;
using BoneBreaker;
using BoneBreaker.Enemy;
using UnityEngine;

/// <summary>
/// 플레이어 피격 연출의 창구. 씬에 하나 둔다 (GameFeel 프리팹).
/// 지금 조종 중인 캐릭터(Party의 플레이어)의 IHealth.Damaged를 구독해 카메라를 흔들고 Hit으로 다시 알린다 (붉은 가장자리 등).
/// Brute 돌진·Rogue 덮치기 같은 특수 몬스터 스킬 적중은 더 센 쉐이크를 쓴다. 적 코드는 건드리지 않고 피해 정보만 읽는다.
/// Rogue 덮치기는 피해 없이 붙잡기만 걸기 때문에, 피해가 아니라 붙잡힘(Grabbed) 상태가 걸리는 순간을 보고 흔든다.
/// 조종 캐릭터가 바뀌면 그 캐릭터로 다시 구독한다. Party에는 이벤트가 없어서 주기적으로 다시 읽는다.
/// </summary>
public class PlayerHitFeedback : MonoBehaviour
{
    private const float RefreshInterval = 0.25f;

    private IHealth _health;
    private IStatusReceiver _status;
    private GameObject _player;
    private float _nextRefreshTime;

    /// <summary>조종 중인 캐릭터가 피해를 입었다. true = 특수 몬스터 스킬에 맞은 강한 피격.</summary>
    public static event Action<bool> Hit;

    private void OnEnable()
    {
        _nextRefreshTime = 0f;
    }

    private void OnDisable()
    {
        Bind(null, null, null);
    }

    private void Update()
    {
        if (Time.unscaledTime < _nextRefreshTime)
        {
            return;
        }

        _nextRefreshTime = Time.unscaledTime + RefreshInterval;
        PartyMember player = Party.Player;
        if (player.Object != _player)
        {
            Bind(player.Object, player.Health, player.Status);
        }
    }

    private void Bind(GameObject player, IHealth health, IStatusReceiver status)
    {
        if (_health != null)
        {
            _health.Damaged -= OnDamaged;
        }

        if (_status != null)
        {
            _status.StatusChanged -= OnStatusChanged;
        }

        _player = player;
        _health = health;
        _status = status;
        if (_health != null)
        {
            _health.Damaged += OnDamaged;
        }

        if (_status != null)
        {
            _status.StatusChanged += OnStatusChanged;
        }
    }

    // Rogue 덮치기 적중: 붙잡힘이 새로 걸리는 순간 한 번 흔든다 (붙잡힌 동안의 지속 피해는 일반 피격 쉐이크다)
    private void OnStatusChanged(StatusType type, bool applied)
    {
        if (!applied || type != StatusType.Grabbed || _player == null || _status == null
            || !_status.TryGet(StatusType.Grabbed, out StatusEffect effect) || effect.Source == null
            || !effect.Source.TryGetComponent(out EnemyController enemy) || enemy.Type != EnemyType.Rogue)
        {
            return;
        }

        Vector3 position = _player.transform.position;
        Vector3 push = position - effect.Source.transform.position;
        push.y = 0f;
        CameraShake.Play(ShakeKind.RoguePounce, _player, position, push);
        Hit?.Invoke(true);
    }

    private void OnDamaged(DamageInfo info, DamageResult result)
    {
        if (!result.Accepted || result.FinalAmount <= 0f || _player == null)
        {
            return;
        }

        ShakeKind kind = PickShake(info);
        Vector3 position = _player.transform.position;
        Vector3 push = info.Attacker != null ? position - info.Attacker.transform.position : Vector3.zero;
        push.y = 0f;

        CameraShake.Play(kind, _player, position, push);
        Hit?.Invoke(kind != ShakeKind.PlayerHit);
    }

    /// <summary>특수 몬스터 스킬(Brute 돌진 등)에 맞은 강한 피격인가. 카메라 쉐이크와 플레이어 경직(PlayerReaction)이 같은 기준을 쓴다.</summary>
    public static bool IsStrongHit(in DamageInfo info)
    {
        return PickShake(info) != ShakeKind.PlayerHit;
    }

    // 특수 몬스터의 스킬 피해(돌진, 덮치기)만 전용 쉐이크를 쓴다. 평타와 붙잡힌 동안의 지속 피해는 일반 피격이다.
    private static ShakeKind PickShake(in DamageInfo info)
    {
        if (info.Kind != DamageKind.Skill || info.Attacker == null
                                          || !info.Attacker.TryGetComponent(out EnemyController enemy))
        {
            return ShakeKind.PlayerHit;
        }

        return enemy.Type switch
        {
            EnemyType.Brute => ShakeKind.BruteCharge,
            EnemyType.Rogue => ShakeKind.RoguePounce,
            _ => ShakeKind.PlayerHit,
        };
    }

    // 도메인 리로드를 꺼도 지난 플레이의 구독이 남지 않게 한다
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlayStart()
    {
        Hit = null;
    }
}
