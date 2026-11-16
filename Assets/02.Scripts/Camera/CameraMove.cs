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

    // 조종 캐릭터는 파티가 안다(PartyControl). 조종 구조에서는 조작하지 않는 캐릭터도 PlayerMovement가 켜져 있으므로 먼저 본다.
    // 파티에 조종 캐릭터가 없으면 PlayerMovement가 켜진 캐릭터를 따라간다.
    private void FollowControlledPlayer()
    {
        GameObject controlled = BoneBreaker.PartyControl.Controlled;
        if (controlled != null)
        {
            if (_playerTransform != controlled.transform)
            {
                _followed = controlled.GetComponent<PlayerMovement>();
                _playerTransform = controlled.transform;
            }

            return;
        }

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
        // 스킬이 잠시 다른 대상(마력 구체 등)을 보여 주는 중이면 그쪽을 따라간다
        Transform target = CameraFocus.Target != null ? CameraFocus.Target : _playerTransform;
        if (target == null)
            return;

        Vector3 targetPosition = target.position + _offset;
        transform.position = Vector3.Lerp(
            transform.position,
            targetPosition,
            _smoothSpeed * Time.deltaTime
        );
    }
}
