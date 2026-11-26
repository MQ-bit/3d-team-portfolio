using System;
using System.Collections;
using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker
{
    /// <summary>
    /// 감옥 (JH10·JH11). CompanionSpawner가 동료를 넣고(Hold), 플레이어가 앞에서 F를 누르면(PlayerInteraction) 창살이 열리고 동료가 합류한다.
    /// 문틀은 바닥까지 뚫린 출입문(wall_doorway)이고, 그 문 구멍을 창살(Gate_DoorBars)과 길막이 충돌체가 막는다.
    /// 열리면 창살만 위로 올라가고(GateBars, 문틀 위로 나가는 부분은 잘림) 길막이·NavMesh 장애물을 끈다. 문틀은 그대로 남아 문 양옆을 계속 막는다 (11/25).
    /// 상호작용 영역은 Interactable 레이어 트리거 콜라이더로 둔다 (PlayerInteraction은 GetComponentInParent로 찾는다).
    /// </summary>
    public class Jail : MonoBehaviour, IInteractable
    {
        private const string RescuePrompt = "구출";

        /// <summary>F를 누른 뒤 자물쇠가 부서지고 창살이 열리기까지 (연출 간격). 창살에 걸린 자물쇠(JailPadlock)가 이 시점에 터진다.</summary>
        public const float UnlockSeconds = 0.58f;

        // 구출된 동료가 먼저 걸어 나갈 자리 (감옥 앞 = +X, 창살 문에서 이만큼 밖)와 최대 시간. 판정 여유값
        // (11/25: 길이 열린 뒤부터 센다. 넉넉히 3 → 6초)
        private const float ExitDistance = 2.5f;
        private const float ExitSeconds = 6f;
        // 창살이 열리기를 기다리는 최대 시간. 창살 연출이 끊겨도 동료가 감옥 안에 계속 서 있지 않게 한다 (판정 여유값)
        private const float MaxWaitSeconds = 5f;

        /// <summary>F를 눌러 구출을 시작한 감옥. 창살은 UnlockSeconds 뒤에 열린다 → 자물쇠 파괴 연출.</summary>
        public static event Action<Jail> Unlocking;

        [Tooltip("동료가 서는 자리 (감옥 안쪽). 앞쪽(파란 축)이 창살을 본다")]
        [SerializeField] private Transform _cellPoint;
        [Tooltip("창살이 올라가는 연출 수치 (막힌 벽과 같은 06.ScriptableObjects/Dungeon/GimmickData)")]
        [SerializeField] private GimmickData _gimmickData;
        [Tooltip("문틀 (wall_doorway, 바닥까지 뚫린 출입문). 열어도 그대로 남는다. 구출된 동료가 나올 자리를 이 모델 크기로 정한다")]
        [SerializeField] private GameObject _gateFrame;
        [Tooltip("위로 올라갈 창살 (Gate_DoorBars, _gateFrame의 자식). 막힌 벽과 같은 연출 (GateBars)")]
        [SerializeField] private Transform _bars;
        [Tooltip("창살 충돌체. 열리면 끈다")]
        [SerializeField] private Collider _gateBlocker;
        [Tooltip("창살 자리의 NavMesh 구멍. 열리면 꺼서 동료가 문으로 걸어 나올 수 있게 한다 (JH12)")]
        [SerializeField] private NavMeshObstacle _gateObstacle;
        [Tooltip("Interactable 레이어 트리거. 구출 후 꺼서 F 안내가 다시 뜨지 않게 한다")]
        [SerializeField] private Collider _interactArea;
        [Tooltip("합류 이펙트 (VFX_Game_CompanionJoin)")]
        [SerializeField] private GameObject _joinVfx;

        private Companion _prisoner;
        private bool _isOpened;
        private Bounds _gateBounds;   // 문틀 크기 (감옥 기준). 구출된 동료가 나올 자리를 여기서 정한다 (자물쇠 자리는 창살에서 잰다)

        public Transform CellPoint => _cellPoint != null ? _cellPoint : transform;
        /// <summary>F 안내 글자. 뼈 지갑이 있으면 가격을 붙이고, 모자라면 얼마나 모자란지 보여 준다 (11/23 성장 개편).</summary>
        public string Prompt
        {
            get
            {
                // 연 뒤에는 뼈를 이미 냈으므로 가격을 다시 따지지 않는다. 안내 UI는 대상이 바뀌기 전 한 프레임 더 이 글자를 읽는다
                if (_isOpened)
                {
                    return RescuePrompt;
                }

                BoneWallet wallet = BoneWallet.Current;
                int cost = RescueCost;
                if (wallet == null || cost <= 0)
                {
                    return RescuePrompt;
                }

                return wallet.CanAfford(cost) ? $"{RescuePrompt} · 뼈 {cost}" : $"뼈가 모자라다 ({wallet.Bones} / {cost})";
            }
        }

        // 이번 구출 가격: 이미 구한 동료 수(파티 인원 - 플레이어)에 따라 BoneEconomyData에서 읽는다
        private static int RescueCost
        {
            get
            {
                BoneWallet wallet = BoneWallet.Current;
                if (wallet == null || wallet.Economy == null)
                {
                    return 0;
                }

                return wallet.Economy.GetRescueCost(Mathf.Max(0, Party.Members.Count - 1));
            }
        }
        public float HoldSeconds => 0f;

        private void Awake()
        {
            SetPathOpen(false);
            _gateBounds = MeasureLocal(_gateFrame);
            JailPadlock.Attach(this, _bars);
        }

        public void Hold(Companion companion)
        {
            _prisoner = companion;
        }

        public bool CanInteract(GameObject user)
        {
            return !_isOpened && _prisoner != null && Party.HasPlayer && user == Party.Player.Object;
        }

        public void Interact(GameObject user)
        {
            if (!CanInteract(user))
            {
                return;
            }

            // 뼈가 모자라면 열리지 않는다 (안내 글자가 모자란 양을 보여 준다)
            BoneWallet wallet = BoneWallet.Current;
            if (wallet != null && !wallet.TrySpend(RescueCost))
            {
                SoundManager.Play(SoundId.UI_Denied, transform.position);
                return;
            }

            _isOpened = true;
            SoundManager.Play(SoundId.Gimmick_JailChain, transform.position);
            if (_interactArea != null)
            {
                _interactArea.enabled = false;
            }

            Unlocking?.Invoke(this);
            StartCoroutine(OpenAfterUnlock());
        }

        /// <summary>
        /// 동료 없이 자물쇠 파괴 → 창살 열림 연출만 한다 (직업 선택 화면에서 고른 감옥을 열 때).
        /// </summary>
        public void OpenForCutscene()
        {
            if (_isOpened)
            {
                return;
            }

            _isOpened = true;
            SoundManager.Play(SoundId.Gimmick_JailChain, transform.position);
            if (_interactArea != null)
            {
                _interactArea.enabled = false;
            }

            Unlocking?.Invoke(this);
            StartCoroutine(OpenAfterUnlock());
        }

        // 자물쇠가 부서지는 순간 창살이 열리고 동료가 합류한다. 자물쇠 연출과 맞추려고 실제 시간으로 기다린다
        private IEnumerator OpenAfterUnlock()
        {
            yield return new WaitForSecondsRealtime(UnlockSeconds);
            // 막힌 벽과 같은 연출로 창살만 위로 올린다. 지나갈 만큼 올라가면 길을 연다 (GateBars)
            StartCoroutine(GateBars.Raise(_bars, _gimmickData, SoundId.Gimmick_JailBars, OpenPath, true));
            if (_prisoner != null)
            {
                _prisoner.Rescue(_joinVfx);

                // 창살이 올라가 길이 열릴 때까지는 감옥 안에서 기다린다 (11/25). 길이 열리면 OpenPath에서 나오게 한다
                if (_prisoner.TryGetComponent(out CompanionBrain brain))
                {
                    brain.WaitInCell(MaxWaitSeconds);
                }
            }
        }

        // 창살이 지나갈 만큼 올라가면 길막이와 NavMesh 구멍을 끄고, 기다리던 동료를 문 밖으로 내보낸다 (문틀은 그대로 둔다).
        // 주변에 적이 있어도 감옥 안에 머물지 않고 먼저 문 밖으로 나온다 (11/24)
        private void OpenPath()
        {
            SetPathOpen(true);
            if (_prisoner != null && _prisoner.TryGetComponent(out CompanionBrain brain))
            {
                var exit = new Vector3(_gateBounds.center.x + ExitDistance, 0f, _gateBounds.center.z);
                brain.LeaveCell(transform.TransformPoint(exit), ExitSeconds);
            }
        }

        // target 메시의 크기를 감옥 기준으로 잰다. 없으면 크기 0
        private Bounds MeasureLocal(GameObject target)
        {
            var bounds = new Bounds();
            bool found = false;
            if (target == null)
            {
                return bounds;
            }

            foreach (MeshFilter filter in target.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null)
                {
                    continue;
                }

                Bounds local = filter.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3(i % 2 == 0 ? local.min.x : local.max.x, i / 2 % 2 == 0 ? local.min.y : local.max.y, i / 4 == 0 ? local.min.z : local.max.z);
                    Vector3 point = transform.InverseTransformPoint(filter.transform.TransformPoint(corner));
                    if (found)
                    {
                        bounds.Encapsulate(point);
                    }
                    else
                    {
                        bounds = new Bounds(point, Vector3.zero);
                        found = true;
                    }
                }
            }

            return bounds;
        }

        private void SetPathOpen(bool isOpen)
        {
            if (_gateBlocker != null)
            {
                _gateBlocker.enabled = !isOpen;
            }

            if (_gateObstacle != null)
            {
                _gateObstacle.enabled = !isOpen;
            }
        }
    }
}
