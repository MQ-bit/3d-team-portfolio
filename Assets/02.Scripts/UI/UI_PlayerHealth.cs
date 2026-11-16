using BoneBreaker;
using UnityEngine;

/// <summary>
/// HUD 플레이어 체력 바: 지금 조종 중인 캐릭터(Party의 플레이어)의 IHealth를 게이지에 연결한다.
/// 조종 캐릭터가 바뀌면 그 캐릭터로 다시 연결한다. Party에는 이벤트가 없어서 주기적으로 다시 읽는다.
/// Party에 플레이어가 아직 없으면(등록 전) PlayerMovement가 켜진 캐릭터를 대신 쓴다.
/// </summary>
public class UI_PlayerHealth : MonoBehaviour
{
    private const float RefreshInterval = 0.25f;

    [SerializeField] private UI_HealthGauge _gauge;

    private GameObject _current;
    private float _nextRefreshTime;

    private void OnEnable()
    {
        _nextRefreshTime = 0f;
    }

    private void Update()
    {
        if (Time.unscaledTime < _nextRefreshTime)
        {
            return;
        }

        _nextRefreshTime = Time.unscaledTime + RefreshInterval;
        GameObject controlled = FindControlled();
        if (controlled == null || controlled == _current)
        {
            return;
        }

        _current = controlled;
        _gauge.Bind(controlled.GetComponent<IHealth>());
    }

    private static GameObject FindControlled()
    {
        if (Party.HasPlayer && Party.Player.Object != null)
        {
            return Party.Player.Object;
        }

        foreach (PlayerMovement movement in FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None))
        {
            if (movement.isActiveAndEnabled)
            {
                return movement.gameObject;
            }
        }

        return null;
    }
}
