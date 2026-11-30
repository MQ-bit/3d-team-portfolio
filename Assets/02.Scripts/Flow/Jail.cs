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
        private const string RescuePrompt = "봉인 풀기";
        private static readonly Vector3 SealAreaSize = new(1.6f, 2f, 1.6f);   // 봉인석 둘레 상호작용 범위 (판정 여유값)

        /// <summary>F를 누른 뒤 봉인이 풀리고 창살이 열리기까지 (연출 간격). 문 앞 봉인석(JailSeal)의 수정이 이 시점에 깨진다.</summary>
        public const float UnlockSeconds = 0.58f;

        // 구출된 동료가 먼저 걸어 나갈 자리 (감옥 앞 = +X, 창살 문에서 이만큼 밖)와 최대 시간. 판정 여유값
        // (11/25: 길이 열린 뒤부터 센다. 넉넉히 3 → 6초)
        private const float ExitDistance = 2.5f;
        private const float ExitSeconds = 6f;
        // 창살이 열리기를 기다리는 최대 시간. 창살 연출이 끊겨도 동료가 감옥 안에 계속 서 있지 않게 한다 (판정 여유값)
        private const float MaxWaitSeconds = 5f;

        /// <summary>F를 눌러 구출을 시작한 감옥. 창살은 UnlockSeconds 뒤에 열린다 → 봉인석 깨짐 연출.</summary>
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
        private Bounds _gateBounds;   // 문틀 크기 (감옥 기준). 구출된 동료가 나올 자리를 여기서 정한다 (봉인석 자리는 창살에서 잰다)

        public Transform CellPoint => _cellPoint != null ? _cellPoint : transform;
        /// <summary>창살 (직업 선택 연출이 흔든다).</summary>
        public Transform Bars => _bars;
        /// <summary>F 안내 글자. 11/26: 뼈 재화를 되돌려 구출은 다시 무료다.</summary>
        public string Prompt => RescuePrompt;

        public float HoldSeconds => 0f;

        /// <summary>창살이 지나갈 만큼 올라가 길이 열렸는지 (직업 선택 연출이 이때부터 주인공을 걸어 나오게 한다, 11/29).</summary>
        public bool IsPathOpen { get; private set; }

        private void Awake()
        {
            SetPathOpen(false);
            _gateBounds = MeasureLocal(_gateFrame);
            JailSeal.Attach(this, _bars);
            MoveInteractAreaToSeal();
        }

        // 11/27: 문 앞 봉인석에 다가가 F를 눌러 연다. 상호작용 트리거를 봉인석 둘레로 옮긴다 (F 안내도 트리거 가운데에 뜬다)
        private void MoveInteractAreaToSeal()
        {
            if (_interactArea == null || _interactArea.transform.parent != transform)
            {
                return;
            }

            _interactArea.transform.localPosition = JailSeal.StoneLocal + Vector3.up * SealAreaSize.y * 0.5f;
            _interactArea.transform.localRotation = Quaternion.identity;
            if (_interactArea is BoxCollider box)
            {
                box.center = Vector3.zero;
                box.size = SealAreaSize;
            }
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

            _isOpened = true;
            if (_interactArea != null)
            {
                _interactArea.enabled = false;
            }

            // 11/30: 바로 깨지지 않고 플레이어가 직업에 맞는 동작으로 봉인석을 부순다 (그동안 다른 행동은 못 한다).
            // 타격 순간 봉인석이 바로 깨지고 창살이 열린다
            var seal = JailSeal.Of(this);
            if (seal == null)
            {
                Unlocking?.Invoke(this);
                StartCoroutine(OpenAfterUnlock(UnlockSeconds));
                return;
            }

            StartCoroutine(SealBreakAction.Play(user, seal, () =>
            {
                seal.Break(0f);
                Unlocking?.Invoke(this);   // 봉인은 이미 깨지는 중이라 다시 달아오르지 않는다
                StartCoroutine(OpenAfterUnlock(0f));
            }));
        }

        /// <summary>
        /// 동료 없이 봉인석 깨짐 → 창살 열림 연출만 한다 (직업 선택 화면에서 고른 감옥을 열 때).
        /// </summary>
        public void OpenForCutscene()
        {
            if (_isOpened)
            {
                return;
            }

            _isOpened = true;
            if (_interactArea != null)
            {
                _interactArea.enabled = false;
            }

            Unlocking?.Invoke(this);
            StartCoroutine(OpenAfterUnlock(UnlockSeconds));
        }

        // 봉인석이 깨지는 순간 창살이 열리고 동료가 합류한다. 봉인석 연출과 맞추려고 실제 시간으로 기다린다
        private IEnumerator OpenAfterUnlock(float wait)
        {
            if (wait > 0f)
            {
                yield return new WaitForSecondsRealtime(wait);
            }

            // 막힌 벽과 같은 연출로 창살만 위로 올린다. 지나갈 만큼 올라가면 길을 연다 (GateBars)
            // 감옥 벽은 안의 동료를 가리면 반투명해져서, 벽 꼭대기에서 자르면 벽 속으로 올라간 창살이 비쳐 보인다 (11/27).
            // 문 구멍 위쪽 선(창살 꼭대기)에서 잘라 창살이 문 위로 빨려 들어가 사라지게 한다
            StartCoroutine(GateBars.Raise(_bars, _gimmickData, SoundId.Gimmick_JailBars, OpenPath, true, GateBars.MeshTop(_bars)));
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
            IsPathOpen = true;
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
