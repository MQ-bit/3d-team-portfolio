using BoneBreaker;
using UnityEngine;

/// <summary>
/// HUD 플레이어 체력 바: 지금 조작 중인 캐릭터의 IHealth를 게이지에 연결한다. Tab으로 캐릭터가 바뀌면 그 캐릭터로 다시 연결한다.
/// </summary>
public class UI_PlayerHealth : MonoBehaviour
{
    private const float SearchInterval = 0.25f;

    [SerializeField] private UI_HealthGauge _gauge;

    private PlayerSkill _current;
    private float _nextSearchTime;

    private void Update()
    {
        if ((_current != null && _current.IsControlled) || Time.unscaledTime < _nextSearchTime)
        {
            return;
        }

        var controlled = PlayerSkill.FindControlled();
        if (controlled == null)
        {
            _nextSearchTime = Time.unscaledTime + SearchInterval;
            return;
        }

        _current = controlled;
        _gauge.Bind(controlled.GetComponent<IHealth>());
    }
}
