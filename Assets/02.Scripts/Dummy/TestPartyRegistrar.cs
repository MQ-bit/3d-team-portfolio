using System.Collections.Generic;
using BoneBreaker;
using UnityEngine;

/// <summary>
/// 테스트 전용: 씬에 있는 플레이어 캐릭터(PlayerSkill이 붙은 것)를 Party에 등록하고, 지금 조작 중인 캐릭터를 플레이어로 표시한다.
/// 적(SpawnDirector·TargetSelector)은 Party만 보므로, 이것이 없으면 Party가 비어 적이 스폰되지 않는다.
/// 조작 캐릭터가 Tab으로 바뀌면 플레이어 표시도 따라 바뀌어, 적이 그 캐릭터 주변에 나온다. 조작하지 않는 캐릭터는 동료로 남아 적의 대상이 된다.
/// 정식 흐름(PlayerSpawner가 등록)이 쓰이는 씬에는 넣지 않는다. Health가 없는 캐릭터는 등록하지 않는다.
/// </summary>
public class TestPartyRegistrar : MonoBehaviour
{
    private const float RefreshInterval = 0.2f;

    private readonly Dictionary<PlayerSkill, bool> _registered = new();
    private float _nextRefreshTime;

    private void Update()
    {
        if (Time.unscaledTime < _nextRefreshTime)
        {
            return;
        }

        _nextRefreshTime = Time.unscaledTime + RefreshInterval;
        foreach (PlayerSkill skill in FindObjectsByType<PlayerSkill>(FindObjectsSortMode.None))
        {
            bool isPlayer = skill.IsControlled;
            if ((_registered.TryGetValue(skill, out bool wasPlayer) && wasPlayer == isPlayer)
                || !skill.TryGetComponent(out IHealth health))
            {
                continue;
            }

            Party.Register(new PartyMember(skill.gameObject, skill.ClassType, isPlayer, health,
                                           skill.GetComponent<IStatusReceiver>()));
            _registered[skill] = isPlayer;
        }
    }

    private void OnDisable()
    {
        foreach (PlayerSkill skill in _registered.Keys)
        {
            if (skill != null)
            {
                Party.Unregister(skill.gameObject);
            }
        }

        _registered.Clear();
    }
}
