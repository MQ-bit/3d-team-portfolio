using System;
using System.Collections;
using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker
{
    /// <summary>
    /// 감옥 (JH10·JH11). CompanionSpawner가 동료를 넣고(Hold), 플레이어가 앞에서 F를 누르면(PlayerInteraction) 창살이 열리고 동료가 합류한다.
    /// 창살 충돌체가 막고 있어서 동료도 플레이어도 드나들 수 없다. 열리면 닫힌 창살을 숨기고 열린 문틀을 보이며 충돌체·NavMesh 장애물을 끈다.
    /// 상호작용 영역은 Interactable 레이어 트리거 콜라이더로 둔다 (PlayerInteraction은 GetComponentInParent로 찾는다).
    /// </summary>
    public class Jail : MonoBehaviour, IInteractable
    {
        private const string RescuePrompt = "구출";

        /// <summary>F를 누른 뒤 자물쇠가 부서지고 창살이 열리기까지 (연출 간격). 창살에 걸린 자물쇠(JailPadlock)가 이 시점에 터진다.</summary>
        public const float UnlockSeconds = 0.58f;

        // 구출된 동료가 먼저 걸어 나갈 자리 (감옥 앞 = +X, 창살 문에서 이만큼 밖)와 최대 시간. 판정 여유값
        private const float ExitDistance = 2.5f;
        private const float ExitSeconds = 3f;

        /// <summary>F를 눌러 구출을 시작한 감옥. 창살은 UnlockSeconds 뒤에 열린다 → 자물쇠 파괴 연출.</summary>
        public static event Action<Jail> Unlocking;

        [Tooltip("동료가 서는 자리 (감옥 안쪽). 앞쪽(파란 축)이 창살을 본다")]
        [SerializeField] private Transform _cellPoint;
        [Tooltip("창살이 내려가는 연출 수치 (막힌 벽과 같은 06.ScriptableObjects/Dungeon/GimmickData)")]
        [SerializeField] private GimmickData _gimmickData;
        [Tooltip("창살 벽 (벽틀 Gate_Frame + 창살 Gate_Bars). 열어도 벽틀은 남는다")]
        [SerializeField] private GameObject _closedGate;
        [Tooltip("바닥으로 내려갈 창살 (Gate_Bars, _closedGate의 자식). 막힌 벽과 같은 연출 (GateBars)")]
        [SerializeField] private Transform _bars;
        [Tooltip("열린 문틀 (wall_doorway). 11/24부터 창살만 내려서 쓰지 않는다 (예전 바꿔 끼우기용)")]
        [SerializeField] private GameObject _openGate;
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
        private Bounds _gateBounds;   // 닫힌 창살의 크기 (감옥 기준). 자물쇠 자리·나올 자리를 여기서 정한다

        public Transform CellPoint => _cellPoint != null ? _cellPoint : transform;
        /// <summary>F 안내 글자. 뼈 지갑이 있으면 가격을 붙이고, 모자라면 얼마나 모자란지 보여 준다 (11/23 성장 개편).</summary>
        public string Prompt
        {
            get
            {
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
            SetOpenVisual(false);
            _gateBounds = MeasureLocal(_closedGate);
            JailPadlock.Attach(this, _gateBounds);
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
            // 막힌 벽과 같은 연출로 창살만 바닥으로 내린다. 지나갈 만큼 내려가면 길을 연다 (GateBars)
            StartCoroutine(GateBars.Lower(_bars, _gimmickData, SoundId.Gimmick_JailBars, OpenPath, true));
            if (_prisoner != null)
            {
                _prisoner.Rescue(_joinVfx);

                // 주변에 적이 있어도 감옥 안에 머물지 않고 먼저 문 밖으로 나온다 (11/24)
                if (_prisoner.TryGetComponent(out CompanionBrain brain))
                {
                    var exit = new Vector3(_gateBounds.center.x + ExitDistance, 0f, _gateBounds.center.z);
                    brain.LeaveCell(transform.TransformPoint(exit), ExitSeconds);
                }
            }
        }

        // 창살이 지나갈 만큼 내려가면 길막이와 NavMesh 구멍을 끈다 (벽틀은 그대로 둔다)
        private void OpenPath()
        {
            if (_gateBlocker != null)
            {
                _gateBlocker.enabled = false;
            }

            if (_gateObstacle != null)
            {
                _gateObstacle.enabled = false;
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

        private void SetOpenVisual(bool isOpen)
        {
            if (_closedGate != null)
            {
                _closedGate.SetActive(!isOpen);
            }

            if (_openGate != null)
            {
                _openGate.SetActive(isOpen);
            }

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
