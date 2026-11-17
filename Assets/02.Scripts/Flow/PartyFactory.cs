using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 플레이어·동료 몸을 직업에 맞게 만들고, 파티에 넣는 일을 한 곳에서 한다.
    /// 동료 피해 배율·레벨 성장처럼 체력·파티 규칙이 바뀌면 여기만 고친다.
    /// MonoBehaviour가 아니라서 씬에 놓지 않고, GameFlow가 판마다 하나 만든다.
    /// </summary>
    public sealed class PartyFactory
    {
        private readonly ClassPrefabs _prefabs;
        private readonly GameConfig _config;

        public PartyFactory(ClassPrefabs prefabs, GameConfig config)
        {
            _prefabs = prefabs;
            _config = config;
        }

        /// <summary>레벨 표 (특성 포인트·체력 성장). PlayerSpawner가 PlayerLeveling에 넘긴다.</summary>
        public LevelTableData LevelTable => _config != null ? _config.LevelTable : null;

        /// <summary>
        /// 직업 프리팹을 생성하고(없으면 임시 캡슐), Health가 있으면 직업 최대 체력으로 Init한다.
        /// 파티 등록은 하지 않는다 (동료는 구출될 때 등록).
        /// </summary>
        public GameObject Create(ClassType classType, Vector3 position, Quaternion rotation, string name)
        {
            return Spawn(_prefabs != null ? _prefabs.Get(classType) : null, classType, position, rotation, name);
        }

        /// <summary>
        /// 감옥 동료 몸을 만든다 (ClassPrefabs의 동료 몸, 없으면 직업 프리팹). 체력은 Create와 같이 직업 최대 체력.
        /// 동료 뇌(CompanionBrain)가 있으면 직업을 알려 준다. 파티 등록과 뇌 켜기는 구출 때 Companion이 한다.
        /// </summary>
        public GameObject CreateCompanion(ClassType classType, Vector3 position, Quaternion rotation, string name)
        {
            GameObject body = Spawn(_prefabs != null ? _prefabs.GetCompanion(classType) : null, classType, position, rotation, name);
            if (body.TryGetComponent(out CompanionBrain brain))
            {
                brain.Setup(classType);
            }

            return body;
        }

        private GameObject Spawn(GameObject prefab, ClassType classType, Vector3 position, Quaternion rotation, string name)
        {
            GameObject body = prefab != null
                ? Object.Instantiate(prefab, position, rotation)
                : CreatePlaceholder(classType, position, rotation);
            body.name = name;

            Health health = body.GetComponent<Health>();
            ClassStatsData stats = _config != null ? _config.GetClass(classType) : null;
            if (health != null && stats != null)
            {
                health.Init(stats.MaxHp);
            }

            if (prefab == null)
            {
                Debug.LogWarning($"[PartyFactory] {classType} 프리팹이 ClassPrefabs에 없어 임시 캡슐로 만듭니다.");
            }

            return body;
        }

        /// <summary>
        /// 파티에 넣는다. Health·IStatusReceiver·ILeveling을 몸에서 찾아 PartyMember로 만든다 (ILeveling은 플레이어만).
        /// Health가 없으면 적이 살아 있는 대상만 노리므로 공격받지 않는다.
        /// </summary>
        public static void Join(GameObject body, ClassType classType, bool isPlayer)
        {
            Health health = body.GetComponent<Health>();
            if (health == null)
            {
                Debug.LogWarning($"[PartyFactory] {body.name}에 Health가 없어 적의 공격 대상이 되지 않습니다.", body);
            }

            ILeveling leveling = isPlayer ? body.GetComponent<ILeveling>() : null;
            Party.Register(new PartyMember(body, classType, isPlayer, health,
                body.GetComponent<IStatusReceiver>(), leveling));

            // 동료가 플레이어에게 공격 핑(같이 치기)을 받을 수 있게 플레이어를 핑 대상으로 만든다
            if (isPlayer)
            {
                PlayerPingTarget.For(body);
            }
        }

        private static GameObject CreatePlaceholder(ClassType classType, Vector3 position, Quaternion rotation)
        {
            var placeholder = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            placeholder.transform.SetPositionAndRotation(position + Vector3.up, rotation);
            Color tint = classType == ClassType.Crossbow ? new Color(0.3f, 0.8f, 0.3f) : new Color(0.55f, 0.35f, 0.9f);
            placeholder.GetComponent<Renderer>().material.color = tint;
            return placeholder;
        }
    }
}
