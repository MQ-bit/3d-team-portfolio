using System.Collections.Generic;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 플레이어가 고르지 않은 직업 동료를 감옥에 갇힌 상태로 만든다 (JH10). GameFlow가 플레이어 다음에 부른다.
    /// 감옥이 어디 있는지는 모른다. 받은 감옥 목록에 직업만 배정하므로 고정 맵이든 절차적 맵이든 그대로다.
    /// </summary>
    public class CompanionSpawner : MonoBehaviour
    {
        // PlayerSwitcher(테스트용)가 이름이 Berserker·Rogue·Mage로 시작하는 캐릭터를 Tab으로 조종하므로 접두어를 앞에 붙인다
        private const string NamePrefix = "Companion_";

        private static readonly ClassType[] AllClasses = { ClassType.Berserker, ClassType.Crossbow, ClassType.Mage };

        [Tooltip("테스트용. 켜면 아래 직업을 첫 감옥에 넣는다 (시작 직업과 같으면 무시)")]
        [SerializeField] private bool _useDebugClass;
        [SerializeField] private ClassType _debugClass = ClassType.Mage;
        [Tooltip("동료 쓰러짐·부활 수치와 연출 (06.ScriptableObjects/Flow/CompanionReviveData). 비우면 쓰러진 채로 남는다")]
        [SerializeField] private CompanionReviveData _revive;
        [Tooltip("궁극기 지시 타이밍을 말풍선으로 요청하는 대사·기준 (06.ScriptableObjects/Companion/UltimateHintData). 비우면 요청하지 않는다")]
        [SerializeField] private UltimateHintData _ultimateHint;

        private readonly List<Companion> _spawned = new List<Companion>();

        public IReadOnlyList<Companion> Spawned => _spawned;

        public void Spawn(ClassType playerClass, IReadOnlyList<Jail> jails, PartyFactory factory)
        {
            if (jails == null || jails.Count == 0)
            {
                Debug.LogWarning($"[CompanionSpawner] {name}: 맵에 감옥이 없어 동료를 만들지 않습니다.", this);
                return;
            }

            List<ClassType> classes = PickClasses(playerClass);
            int classIndex = 0;
            // 감옥이 하나면 하나만 쓰고, 남은 직업은 두 번째 감옥(JH25) 몫이다
            foreach (Jail jail in jails)
            {
                if (jail == null)
                {
                    continue;
                }

                if (classIndex >= classes.Count)
                {
                    break;
                }

                ClassType classType = classes[classIndex++];
                Transform cell = jail.CellPoint;
                GameObject body = factory.CreateCompanion(classType, cell.position, cell.rotation, NamePrefix + classType);
                Companion companion = body.AddComponent<Companion>();
                companion.Init(classType);
                if (_revive != null)
                {
                    body.AddComponent<CompanionRevival>().Init(_revive, companion);
                }

                if (_ultimateHint != null)
                {
                    body.AddComponent<CompanionUltimateHint>().Init(_ultimateHint, companion);
                }

                jail.Hold(companion);
                _spawned.Add(companion);
                Debug.Log($"[CompanionSpawner] {jail.name}에 {classType} 배치", jail);
            }
        }

        // 시작 직업을 뺀 나머지 직업을 섞는다
        private List<ClassType> PickClasses(ClassType playerClass)
        {
            var classes = new List<ClassType>();
            foreach (ClassType classType in AllClasses)
            {
                if (classType != playerClass)
                {
                    classes.Add(classType);
                }
            }

            for (int i = classes.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (classes[i], classes[j]) = (classes[j], classes[i]);
            }

            if (_useDebugClass && classes.Remove(_debugClass))
            {
                classes.Insert(0, _debugClass);
            }

            return classes;
        }
    }
}
