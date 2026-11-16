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
        [Tooltip("감옥 동료 몸. 비워 두면 위의 직업 프리팹(CompanionBody로 동료 AI가 움직임)을 쓴다. " +
                 "직업 스킬이 없는 캡슐 몸으로 시험할 때만 Proto_Companion(CompanionBrain + NavAgentMotor)을 넣는다")]
        [SerializeField] private GameObject _companionBody;

        /// <summary>감옥 동료로 만들 몸. 동료 몸 칸이 비어 있으면 직업 프리팹.</summary>
        public GameObject GetCompanion(ClassType classType) => _companionBody != null ? _companionBody : Get(classType);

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
