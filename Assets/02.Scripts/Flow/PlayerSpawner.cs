using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 던전 씬이 시작되면 선택한 직업을 입구 방의 시작 위치에 만들고 파티에 등록한다 (JH09-1).
    /// 적의 대상 선택(TargetSelector)과 동료 따라오기는 Party.Player를 기준으로 하므로 등록이 꼭 필요하다.
    /// 프리팹이 연결되지 않은 직업은 임시 캡슐로 대신한다.
    /// </summary>
    public class PlayerSpawner : MonoBehaviour
    {
        [SerializeField] private Transform _spawnPoint;
        [SerializeField] private GameObject _berserkerPrefab;
        [SerializeField] private GameObject _crossbowPrefab;
        [SerializeField] private GameObject _magePrefab;
        [SerializeField] private TempFollowCamera _followCamera;
        [Tooltip("직업별 최대 체력(ClassStatsData)을 읽는다")]
        [SerializeField] private GameConfig _config;

        public GameObject Player { get; private set; }

        private void Start()
        {
            ClassType classType = ClassSelection.Selected;
            Vector3 position = _spawnPoint != null ? _spawnPoint.position : transform.position;
            Quaternion rotation = _spawnPoint != null ? _spawnPoint.rotation : transform.rotation;

            GameObject prefab = GetPrefab(classType);
            Player = prefab != null ? Instantiate(prefab, position, rotation) : CreatePlaceholder(classType, position, rotation);
            Player.name = classType.ToString();

            if (_followCamera != null)
            {
                _followCamera.SetTarget(Player.transform);
            }

            RegisterPlayer(classType);
            Debug.Log($"[PlayerSpawner] {classType}로 시작 (선택 화면 거침: {ClassSelection.HasSelection}, 임시 캡슐: {prefab == null})");
        }

        // 씬을 다시 불러오면 플레이어가 이 컴포넌트보다 먼저 파괴될 수 있다.
        // 파괴된 오브젝트도 같은 참조로 지워야 하므로 null 검사 없이 해제한다 (남으면 Party.Player가 파괴된 대상을 가리킨다)
        private void OnDestroy()
        {
            Party.Unregister(Player);
        }

        /// <summary>
        /// 체력을 직업 데이터로 채우고 파티에 플레이어로 등록한다.
        /// 체력 컴포넌트가 없는 프리팹도 등록은 하지만, 적이 살아 있는 대상만 노리므로 체력이 붙기 전까지는 공격받지 않는다.
        /// </summary>
        private void RegisterPlayer(ClassType classType)
        {
            Health health = Player.GetComponent<Health>();
            ClassStatsData stats = _config != null ? _config.GetClass(classType) : null;
            if (health != null && stats != null)
            {
                health.Init(stats.MaxHp);
            }

            if (health == null)
            {
                Debug.LogWarning($"[PlayerSpawner] {classType} 프리팹에 Health가 없어 적의 공격 대상이 되지 않는다 (플레이어 피격 작업에서 추가 예정)");
            }

            Party.Register(new PartyMember(Player, classType, true, health,
                Player.GetComponent<IStatusReceiver>(), Player.GetComponent<ILeveling>()));
        }

        private GameObject GetPrefab(ClassType classType)
        {
            switch (classType)
            {
                case ClassType.Berserker: return _berserkerPrefab;
                case ClassType.Crossbow: return _crossbowPrefab;
                case ClassType.Mage: return _magePrefab;
                default: return null;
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
