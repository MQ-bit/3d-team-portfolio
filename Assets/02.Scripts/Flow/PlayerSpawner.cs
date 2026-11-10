using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 던전 씬이 시작되면 선택한 직업을 시작 위치에 만든다.
    /// 아직 프리팹이 없는 직업은 임시 캡슐로 대신한다 (쌍석궁 MG02, 메이지 MG05에서 프리팹 연결).
    /// </summary>
    public class PlayerSpawner : MonoBehaviour
    {
        [SerializeField] private Transform _spawnPoint;
        [SerializeField] private GameObject _berserkerPrefab;
        [SerializeField] private GameObject _crossbowPrefab;
        [SerializeField] private GameObject _magePrefab;
        [SerializeField] private TempFollowCamera _followCamera;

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

            Debug.Log($"[PlayerSpawner] {classType}로 시작 (선택 화면 거침: {ClassSelection.HasSelection}, 임시 캡슐: {prefab == null})");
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
