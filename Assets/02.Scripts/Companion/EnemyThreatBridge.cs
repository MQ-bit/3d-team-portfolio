using System.Collections.Generic;
using BoneBreaker.Enemy;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 적 풀(EnemyPool)에서 나온 적에게 EnemyThreat를 붙여 동료 AI가 실제 적을 보고 때리게 한다.
    /// 씬에 하나 둔다. 풀을 연결하지 않으면 씬에서 찾는다.
    /// 풀이 적을 재사용하므로 적마다 처음 한 번만 붙이고, 이후 등록·해제는 EnemyThreat가 켜짐·꺼짐에 맞춰 한다.
    /// </summary>
    public class EnemyThreatBridge : MonoBehaviour
    {
        private const float ScanInterval = 0.2f;

        [Tooltip("비워 두면 씬에서 찾는다")]
        [SerializeField] private EnemyPool _pool;

        private float _nextScan;

        private void Start()
        {
            if (_pool == null)
            {
                _pool = FindFirstObjectByType<EnemyPool>();
            }

            if (_pool == null)
            {
                Debug.LogWarning($"[EnemyThreatBridge] {name}: 씬에 EnemyPool이 없어 동료가 실제 적을 보지 못합니다.", this);
                enabled = false;
            }
        }

        private void Update()
        {
            if (Time.time < _nextScan)
            {
                return;
            }

            _nextScan = Time.time + ScanInterval;
            IReadOnlyList<EnemyController> active = _pool.Active;
            for (int i = 0; i < active.Count; i++)
            {
                EnemyController enemy = active[i];
                if (enemy != null && !enemy.TryGetComponent(out EnemyThreat _))
                {
                    enemy.gameObject.AddComponent<EnemyThreat>();
                    enemy.gameObject.AddComponent<EnemyStateSounds>();   // 경고음·특수 행동 소리
                }
            }
        }
    }
}
