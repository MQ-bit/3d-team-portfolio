using UnityEngine;
using UnityEngine.Serialization;

public class CameraMove : MonoBehaviour
{
    [SerializeField] private Transform _playerTransform;
    [SerializeField] private Vector3 _offset = new Vector3(0, 2, -10);
    [SerializeField] private float _smoothSpeed = 5f;

    private PlayerMovement _followed;

    private void LateUpdate()
    {
        FollowControlledPlayer();
        Move();
    }

    // Tab으로 캐릭터를 바꾸면(PlayerSwitcher) 조작하지 않는 캐릭터의 PlayerMovement가 꺼진다.
    // 지금 따라가는 캐릭터가 꺼지면 켜져 있는(조작 중인) 캐릭터로 대상을 바꾼다.
    private void FollowControlledPlayer()
    {
        if (_followed != null && _followed.enabled)
            return;

        foreach (PlayerMovement player in FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None))
        {
            if (player.enabled)
            {
                _followed = player;
                _playerTransform = player.transform;
                return;
            }
        }
    }

    private void Move()
    {
        if (_playerTransform == null)
            return;

        Vector3 targetPosition = _playerTransform.position + _offset;
        transform.position = Vector3.Lerp(
            transform.position,
            targetPosition,
            _smoothSpeed * Time.deltaTime
        );
    }
}
