using UnityEngine;

public class PlayerDummyMove : MonoBehaviour
{
    [SerializeField] private float _moveSpeed;

    private void Update()
    {
        Move();
    }

    private void Move()
    {
        float x = Input.GetAxis("Horizontal");
        float z = Input.GetAxis("Vertical");

        var move = new Vector3(x, 0, z);
        transform.position += move * (_moveSpeed * Time.deltaTime);
    }
}