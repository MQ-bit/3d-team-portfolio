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
        [Tooltip("동료 몸 테두리 빛 재질 (04.Art/VFX/Materials/M_CompanionOutline, 11/26). 비우면 테두리 없음")]
        [SerializeField] private Material _outlineMaterial;
        [Tooltip("연출 값. 테두리 직업색 밝기 배율 (1보다 크면 블룸으로 빛난다)")]
        [SerializeField, Min(0f)] private float _outlineIntensity = 1.3f;   // 11/29: 0.45 → 1.3 (무리 속에서 더 잘 보이게)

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

                // 11/26 회의: 동료 궁극기 지시를 빼서 궁극기 요청 말풍선(CompanionUltimateHint)은 붙이지 않는다

                if (_outlineMaterial != null)
                {
                    body.AddComponent<CompanionOutline>().Init(_outlineMaterial, OutlineColor(body, classType));
                }

                jail.Hold(companion);
                _spawned.Add(companion);
                Debug.Log($"[CompanionSpawner] {jail.name}에 {classType} 배치", jail);
            }
        }

        // 동료 설정(GameConfig)의 직업색 × 밝기. 못 찾으면 금색
        private Color OutlineColor(GameObject body, ClassType classType)
        {
            var tint = new Color(1f, 0.8f, 0.4f, 1f);
            if (body.TryGetComponent(out CompanionBrain brain) && brain.Config != null && brain.Config.Companion != null
                && brain.Config.Companion.TryGetProfile(classType, out CompanionClassProfile profile))
            {
                tint = profile.Tint;
            }

            return new Color(tint.r * _outlineIntensity, tint.g * _outlineIntensity, tint.b * _outlineIntensity, 1f);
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
