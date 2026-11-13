using BoneBreaker;
using UnityEngine;

/// <summary>
/// HUD 플레이어 체력 바: 지금 조작 중인 캐릭터의 IHealth를 게이지에 연결한다. Tab으로 캐릭터가 바뀌면 그 캐릭터로 다시 연결한다.
/// 조작 중인 캐릭터는 PlayerMovement가 켜진 캐릭터다 (PlayerSwitcher가 조작하지 않는 캐릭터의 PlayerMovement를 끈다).
/// 스킬 컴포넌트(PlayerSkill)가 없는 캐릭터로 바꿔도 체력 바는 따라가도록 PlayerSkill이 아니라 PlayerMovement로 찾는다.
/// </summary>
public class UI_PlayerHealth : MonoBehaviour
{
    private const float SearchInterval = 0.25f;

    [SerializeField] private UI_HealthGauge _gauge;

    private PlayerMovement _current;
    private float _nextSearchTime;

    private void Update()
    {
        if ((_current != null && _current.isActiveAndEnabled) || Time.unscaledTime < _nextSearchTime)
        {
            return;
        }

        PlayerMovement controlled = FindControlled();
        if (controlled == null)
        {
            _nextSearchTime = Time.unscaledTime + SearchInterval;
            return;
        }

        _current = controlled;
        _gauge.Bind(controlled.GetComponent<IHealth>());
    }

    private static PlayerMovement FindControlled()
    {
        foreach (PlayerMovement movement in FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None))
        {
            if (movement.isActiveAndEnabled)
            {
                return movement;
            }
        }

        return null;
    }
}
