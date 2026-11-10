// Assets/02.Scripts/Enemy/Debug/EnemyAnimatorTester.cs  (HJ04 전까지만 사용)
using UnityEngine;

namespace BoneBreaker.Enemy
{
    public class EnemyAnimatorTester : MonoBehaviour
    {
        [SerializeField] private EnemyAnimator _anim;
        [SerializeField, Range(0f, 6f)] private float _moveSpeed;
        [SerializeField] private float _attackSeconds = 1.0f;
        [SerializeField] private float _spawnSeconds = 0.8f;

        private void Update()
        {
            _anim.SetMoveSpeed(_moveSpeed);

            if (Input.GetKeyDown(KeyCode.Alpha1)) { _anim.PlayAttack(_attackSeconds); }
            if (Input.GetKeyDown(KeyCode.Alpha2)) { _anim.PlayHit(); }
            if (Input.GetKeyDown(KeyCode.Alpha3)) { _anim.PlayDeath(); }
            if (Input.GetKeyDown(KeyCode.Alpha4)) { _anim.PlaySpawn(_spawnSeconds); }
            if (Input.GetKeyDown(KeyCode.R)) { _anim.ResetForReuse(); }
        }
    }
}
