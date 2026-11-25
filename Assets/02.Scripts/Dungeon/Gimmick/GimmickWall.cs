using System.Collections;
using BoneBreaker.Generation;
using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker
{
    /// <summary>
    /// 막힌 벽 기믹 (JH27). 플레이어가 F를 CombatRulesData.WallHoldSeconds 동안 누르면 창살이 위로 올라가 길이 열린다 (감옥 문과 같은 연출, GateBars).
    /// F 입력·홀드 판정은 PlayerInteraction이 한다. 이 컴포넌트는 IInteractable과 열림 연출만 갖는다.
    /// 상호작용 트리거는 Interactable 레이어, 길을 막는 충돌체는 Environment 레이어 자식으로 둔다.
    /// DungeonKit.GimmickWall에 넣으면 생성기가 BlockedWallSlot 자리에 놓는다.
    /// </summary>
    public sealed class GimmickWall : MonoBehaviour, IInteractable
    {
        private const string PromptText = "벽 열기";

        [Tooltip("홀드 시간을 읽는다 (06.ScriptableObjects/Rules/CombatRules)")]
        [SerializeField] private CombatRulesData _rules;
        [Tooltip("창살이 올라가는 시간·덜컹거림을 읽는다 (06.ScriptableObjects/Dungeon/GimmickData)")]
        [SerializeField] private GimmickData _data;
        [Tooltip("위로 올라갈 창살 (Gate_DoorBars 메시, 문틀의 자식). 문틀(wall_doorway)은 그대로 남는다")]
        [SerializeField] private Transform _bars;
        [Tooltip("F 상호작용 탐지용 트리거 (Interactable 레이어). 열기 시작하면 끈다")]
        [SerializeField] private Collider _interactTrigger;
        [Tooltip("길을 막는 충돌체 (Environment 레이어). 창살이 지나갈 만큼 올라가면 끈다")]
        [SerializeField] private Collider[] _blockers;
        [Tooltip("길을 막는 NavMeshObstacle(carve). 창살이 지나갈 만큼 올라가면 끈다")]
        [SerializeField] private NavMeshObstacle _obstacle;
        [Tooltip("다 열린 뒤 문 위쪽 벽(창살 꼭대기보다 위)만 덮도록 줄여서 다시 켤 상자 충돌체. 카메라가 가리는 벽틀을 반투명하게 할 때 쓴다")]
        [SerializeField] private Collider[] _overheadColliders = System.Array.Empty<Collider>();
        [Tooltip("임시 홀드 진행 막대 (로컬 X로 늘린다). 11/23: F 안내 링 게이지(UI_InteractionPrompt)가 대신해 프리팹에서 뺐다. 비워 두면 그리지 않는다")]
        [SerializeField] private Transform _progressFill;

        // 연출 값
        [Tooltip("프리팹 기준 벽 폭 (m). 슬롯 폭에 맞춰 늘릴 때 쓴다")]
        [SerializeField] private float _baseWidth = 4f;

        private PlayerInteraction _interaction;
        private Vector3 _fillScale;
        private bool _opened;

        public string Prompt => PromptText;
        public float HoldSeconds => _rules != null ? _rules.WallHoldSeconds : 0f;
        public bool IsOpened => _opened;

        private float OpenSeconds => _data != null ? _data.WallOpenSeconds : 0f;

        private void Awake()
        {
            if (_rules == null || _data == null)
            {
                Debug.LogError($"[GimmickWall] {name}: CombatRulesData/GimmickData가 연결되지 않았습니다.", this);
            }

            if (_progressFill != null)
            {
                _fillScale = _progressFill.localScale;
                _progressFill.gameObject.SetActive(false);
            }

            // shortcut: 슬롯이 여러 칸 폭이면 벽 하나를 가로로 늘린다. 모델이 늘어나 보이면 칸마다 나눠 놓는 방식으로 바꾼다
            BlockedWallSlot slot = GetComponentInParent<BlockedWallSlot>();
            if (slot != null && slot.Width > 0f && _baseWidth > 0f)
            {
                Vector3 scale = transform.localScale;
                scale.x *= slot.Width / _baseWidth;
                transform.localScale = scale;
            }
        }

        public bool CanInteract(GameObject user) => !_opened && isActiveAndEnabled && user != null;

        public void Interact(GameObject user)
        {
            if (!CanInteract(user))
            {
                return;
            }

            _opened = true;
            if (_interactTrigger != null)
            {
                _interactTrigger.enabled = false;
            }

            ShowProgress(0f);
            SoundManager.Play(SoundId.Gimmick_WallActivate, transform.position);
            StartCoroutine(Lift());
        }

        private void Update()
        {
            if (_opened || _progressFill == null)
            {
                return;
            }

            ShowProgress(CurrentProgress());
        }

        // PlayerInteraction의 공개 상태만 읽는다 (플레이어 코드 수정 없음)
        private float CurrentProgress()
        {
            if (!Party.HasPlayer)
            {
                return 0f;
            }

            if (_interaction == null || _interaction.gameObject != Party.Player.Object)
            {
                GameObject player = Party.Player.Object;
                if (player == null || !player.TryGetComponent(out _interaction))
                {
                    return 0f;
                }
            }

            return ReferenceEquals(_interaction.CurrentTarget, this) ? _interaction.HoldProgress : 0f;
        }

        private void ShowProgress(float progress)
        {
            if (_progressFill == null)
            {
                return;
            }

            bool visible = progress > 0f;
            if (_progressFill.gameObject.activeSelf != visible)
            {
                _progressFill.gameObject.SetActive(visible);
            }

            if (visible)
            {
                _progressFill.localScale = new Vector3(_fillScale.x * progress, _fillScale.y, _fillScale.z);
            }
        }

        // 창살을 위로 올린다 (감옥 문과 같은 연출·수치, GateBars). 지나갈 만큼 올라가면 길을 연다
        private IEnumerator Lift()
        {
            float openingTop = OpeningTopWorld();
            yield return GateBars.Raise(_bars, _data, SoundId.Gimmick_JailBars, OpenPath, false);

            // 벽틀은 그대로 남으니, 문 위쪽 벽만 덮도록 상자를 줄여 다시 켠다:
            // 지나가는 데는 걸리지 않고, 카메라(OcclusionFader)가 이 충돌체로 가리는 벽틀을 찾아 반투명하게 만든다
            foreach (Collider overhead in _overheadColliders)
            {
                if (overhead is BoxCollider box && ShrinkAbove(box, openingTop))
                {
                    box.enabled = true;
                }
            }
        }

        // 창살 꼭대기 높이 (월드). 창살이 올라가기 전에 잰다
        private float OpeningTopWorld()
        {
            return _bars != null && _bars.TryGetComponent(out Renderer renderer) ? renderer.bounds.max.y : float.NaN;
        }

        // 상자 충돌체를 주어진 높이(월드)부터 원래 꼭대기까지만 덮게 줄인다. 덮을 곳이 없으면 false
        private static bool ShrinkAbove(BoxCollider box, float bottomWorld)
        {
            if (float.IsNaN(bottomWorld))
            {
                return false;
            }

            float bottom = box.transform.InverseTransformPoint(new Vector3(0f, bottomWorld, 0f)).y;
            float top = box.center.y + box.size.y * 0.5f;
            if (top <= bottom)
            {
                return false;
            }

            Vector3 size = box.size;
            size.y = top - bottom;
            box.size = size;
            box.center = new Vector3(box.center.x, (top + bottom) * 0.5f, box.center.z);
            return true;
        }

        private void OpenPath()
        {
            foreach (Collider blocker in _blockers)
            {
                if (blocker != null)
                {
                    blocker.enabled = false;
                }
            }

            if (_obstacle != null)
            {
                _obstacle.enabled = false;
            }
        }
    }
}
