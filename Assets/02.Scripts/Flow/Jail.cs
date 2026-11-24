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

        // 구출된 동료가 먼저 걸어 나갈 자리 (감옥 앞 = +X, 문틀에서 2.5m 밖)와 최대 시간. 판정 여유값
        private static readonly Vector3 ExitLocalPoint = new Vector3(4.5f, 0f, 0f);
        private const float ExitSeconds = 3f;

        /// <summary>F를 눌러 구출을 시작한 감옥. 창살은 UnlockSeconds 뒤에 열린다 → 자물쇠 파괴 연출.</summary>
        public static event Action<Jail> Unlocking;

        [Tooltip("동료가 서는 자리 (감옥 안쪽). 앞쪽(파란 축)이 창살을 본다")]
        [SerializeField] private Transform _cellPoint;
        [Tooltip("닫힌 창살 (wall_gated). 열리면 숨긴다")]
        [SerializeField] private GameObject _closedGate;
        [Tooltip("열린 문틀 (wall_doorway). 열리면 보인다")]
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
        private JailPortcullis _portcullis;   // 문틀 + 올라가는 쇠창살 (11/24)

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
            _portcullis = JailPortcullis.Attach(this, _closedGate, _openGate);
            JailPadlock.Attach(this);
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
            SetOpenVisual(true);
            if (_portcullis != null)
            {
                _portcullis.Raise();   // 창살이 끌려 올라간다 (소리 포함)
            }
            else
            {
                SoundManager.Play(SoundId.Gimmick_JailBars, transform.position);
            }
            if (_prisoner != null)
            {
                _prisoner.Rescue(_joinVfx);

                // 주변에 적이 있어도 감옥 안에 머물지 않고 먼저 문 밖으로 나온다 (11/24)
                if (_prisoner.TryGetComponent(out CompanionBrain brain))
                {
                    brain.LeaveCell(transform.TransformPoint(ExitLocalPoint), ExitSeconds);
                }
            }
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
