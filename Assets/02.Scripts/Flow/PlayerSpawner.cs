using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 선택한 직업을 시작 위치에 만들고 파티에 등록한다 (JH09-1). 언제 만들지는 GameFlow가 정한다.
    /// 적의 대상 선택(TargetSelector)과 동료 따라오기는 Party.Player를 기준으로 하므로 등록이 꼭 필요하다.
    /// 플레이어 체력이 0이 되면 GameEvents.PlayerDied를 올린다 (JH14). 피격(MG08)은 체력만 깎고 이 이벤트는 올리지 않는다.
    /// 카메라 추적은 카메라 쪽(CameraMove, JU01)이 조작 중인 캐릭터를 스스로 찾아서 한다.
    /// 여기서는 판 시작 때 카메라가 멀리서 미끄러져 오지 않도록 메인 카메라를 플레이어가 화면 가운데 오게 옮겨만 둔다.
    /// </summary>
    public class PlayerSpawner : MonoBehaviour
    {
        [Header("뼈 재화 (11/23 성장 개편)")]
        [Tooltip("스킬 해금·특성·구출 가격과 난이도 (06.ScriptableObjects/Flow/BoneEconomy). 플레이어에 BoneWallet을 붙여 넘긴다")]
        [SerializeField] private BoneEconomyData _economy;

        [Header("예전 레벨 (11/23 성장 개편으로 쓰지 않음)")]
        [Tooltip("예전 레벨별 필요 경험치. 뼈 재화로 바뀌어 쓰지 않는다")]
        [SerializeField] private ExperienceData _experience;
        [Tooltip("예전 레벨업 이펙트. 쓰지 않는다")]
        [SerializeField] private GameObject _levelUpVfx;

        private Health _playerHealth;

        public GameObject Player { get; private set; }

        /// <summary>GameFlow가 판을 시작할 때 맨 먼저 부른다. 프리팹과 체력은 PartyFactory가 맡는다.</summary>
        public GameObject Spawn(ClassType classType, Transform startPoint, PartyFactory factory)
        {
            Transform point = startPoint != null ? startPoint : transform;
            Player = factory.Create(classType, point.position, point.rotation, classType.ToString());

            CenterMainCamera(Player.transform.position);
            // 플레이어 프리팹을 고치지 않고 뼈 지갑을 붙인다. 지갑은 ILeveling이라 Join이 파티에 넣는다
            if (!Player.TryGetComponent(out BoneWallet wallet))
            {
                wallet = Player.AddComponent<BoneWallet>();
            }

            wallet.Init(_economy);
            PartyFactory.Join(Player, classType, true);

            _playerHealth = Player.GetComponent<Health>();
            if (_playerHealth != null)
            {
                _playerHealth.Died += OnPlayerDied;
            }

            Debug.Log($"[PlayerSpawner] {classType}로 시작 (선택 화면 거침: {ClassSelection.HasSelection})");
            return Player;
        }

        // 카메라가 바라보는 지점(플레이어 높이의 바닥면)이 플레이어에 오도록 카메라를 평행 이동한다. 각도는 건드리지 않는다
        private static void CenterMainCamera(Vector3 target)
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                return;
            }

            Transform view = cam.transform;
            var ground = new Plane(Vector3.up, target);
            if (ground.Raycast(new Ray(view.position, view.forward), out float distance))
            {
                view.position += target - (view.position + view.forward * distance);
            }
        }

        private void OnPlayerDied()
        {
            // 부활 기능이 생겨도 한 판에 한 번만 올린다
            _playerHealth.Died -= OnPlayerDied;
            GameEvents.RaisePlayerDied();
        }

        // 씬을 다시 불러오면 플레이어가 이 컴포넌트보다 먼저 파괴될 수 있다.
        // 파괴된 오브젝트도 같은 참조로 지워야 하므로 null 검사 없이 해제한다 (남으면 Party.Player가 파괴된 대상을 가리킨다)
        private void OnDestroy()
        {
            if (_playerHealth != null)
            {
                _playerHealth.Died -= OnPlayerDied;
            }

            Party.Unregister(Player);
        }
    }
}
