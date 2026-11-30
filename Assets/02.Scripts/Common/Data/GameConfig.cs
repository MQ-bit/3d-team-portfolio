using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 모든 규칙·수치 SO를 모아 둔 루트 에셋. 컴포넌트가 SO를 여러 개 연결하지 않고 이것 하나만 받으면 되고,
    /// 새 SO를 추가해도 연결 작업이 늘지 않는다. 싱글톤으로 찾지 않고 [SerializeField]로 받는다.
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Game Config", fileName = "GameConfig")]
    public class GameConfig : ScriptableObject
    {
        [SerializeField] private ClassStatsData[] _classes;
        [SerializeField] private EnemyData[] _enemies;
        [SerializeField] private LevelTableData _levelTable;
        [SerializeField] private CombatRulesData _combatRules;
        [SerializeField] private CompanionData _companion;
        [SerializeField] private SpawnTableData _spawnTable;
        [SerializeField] private GameFeelData _gameFeel;

        [Header("판 진행")]
        [Tooltip("사망 후 결과 화면까지 기다리는 시간(초, 실제 시간) (가안)")]
        [SerializeField, Min(0f)] private float _gameOverDelay = 1.5f;

        public IReadOnlyList<ClassStatsData> Classes => _classes ?? System.Array.Empty<ClassStatsData>();
        public IReadOnlyList<EnemyData> Enemies => _enemies ?? System.Array.Empty<EnemyData>();
        public LevelTableData LevelTable => _levelTable;
        public CombatRulesData CombatRules => _combatRules;
        public CompanionData Companion => _companion;
        public SpawnTableData SpawnTable => _spawnTable;
        public GameFeelData GameFeel => _gameFeel;
        public float GameOverDelay => _gameOverDelay;

        /// <summary>직업의 수치. 없으면 null.</summary>
        public ClassStatsData GetClass(ClassType classType)
        {
            if (_classes == null)
            {
                return null;
            }

            foreach (ClassStatsData data in _classes)
            {
                if (data != null && data.ClassType == classType)
                {
                    return data;
                }
            }

            return null;
        }

        /// <summary>적의 수치. 없으면 null.</summary>
        public EnemyData GetEnemy(EnemyType enemyType)
        {
            if (_enemies == null)
            {
                return null;
            }

            foreach (EnemyData data in _enemies)
            {
                if (data != null && data.EnemyType == enemyType)
                {
                    return data;
                }
            }

            return null;
        }
    }
}
