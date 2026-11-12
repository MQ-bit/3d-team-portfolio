using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 직업 → 캐릭터 프리팹. 플레이어와 동료가 같은 에셋을 본다 (PartyFactory가 읽는다).
    /// 나중에 직업 데이터(ClassStatsData)에 프리팹 칸을 넣기로 팀이 합의하면 그쪽으로 옮기고 이 에셋은 지운다.
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Class Prefabs", fileName = "ClassPrefabs")]
    public class ClassPrefabs : ScriptableObject
    {
        [SerializeField] private GameObject _berserker;
        [SerializeField] private GameObject _crossbow;
        [SerializeField] private GameObject _mage;

        /// <summary>연결 안 된 직업은 null (PartyFactory가 임시 캡슐로 대신한다).</summary>
        public GameObject Get(ClassType classType)
        {
            switch (classType)
            {
                case ClassType.Berserker: return _berserker;
                case ClassType.Crossbow: return _crossbow;
                case ClassType.Mage: return _mage;
                default: return null;
            }
        }
    }
}
