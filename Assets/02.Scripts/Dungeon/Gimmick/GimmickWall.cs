using System.Collections;
using BoneBreaker.Generation;
using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker
{
    /// <summary>
    /// 막힌 벽 기믹 (JH27). 플레이어가 F를 CombatRulesData.WallHoldSeconds 동안 누르면 벽이 바닥으로 내려가 길이 열린다.
    /// F 입력·홀드 판정은 PlayerInteraction이 한다. 이 컴포넌트는 IInteractable과 열림 연출만 갖는다.
    /// 상호작용 트리거는 Interactable 레이어, 길을 막는 충돌체는 Environment 레이어 자식으로 둔다.
    /// DungeonKit.GimmickWall에 넣으면 생성기가 BlockedWallSlot 자리에 놓는다.
    /// </summary>
    public sealed class GimmickWall : MonoBehaviour, IInteractable
    {
        private const string PromptText = "벽 열기";

        [Tooltip("홀드 시간을 읽는다 (06.ScriptableObjects/Rules/CombatRules)")]
        [SerializeField] private CombatRulesData _rules;
        [Tooltip("벽이 내려가는 시간을 읽는다 (06.ScriptableObjects/Dungeon/GimmickData)")]
        [SerializeField] private GimmickData _data;
        [Tooltip("바닥으로 내려갈 벽 모델")]
        [SerializeField] private Transform _panel;
        [Tooltip("F 상호작용 탐지용 트리거 (Interactable 레이어). 열기 시작하면 끈다")]
        [SerializeField] private Collider _interactTrigger;
        [Tooltip("길을 막는 충돌체 (Environment 레이어). 다 내려가면 끈다")]
        [SerializeField] private Collider[] _blockers;
        [Tooltip("길을 막는 NavMeshObstacle(carve). 다 내려가면 끈다")]
        [SerializeField] private NavMeshObstacle _obstacle;
        [Tooltip("임시 홀드 진행 막대 (로컬 X로 늘린다). 공통 UI가 생기면 지운다")]
        [SerializeField] private Transform _progressFill;

        // 연출 값
        [Tooltip("벽이 내려가는 깊이 (m)")]
        [SerializeField] private float _sinkDepth = 4.2f;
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
            StartCoroutine(Sink());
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

        private IEnumerator Sink()
        {
            if (_panel != null)
            {
                Vector3 start = _panel.localPosition;
                Vector3 end = start + Vector3.down * _sinkDepth;
                float elapsed = 0f;
                while (elapsed < OpenSeconds)
                {
                    elapsed += Time.deltaTime;
                    float t = Mathf.Clamp01(elapsed / OpenSeconds);
                    _panel.localPosition = Vector3.Lerp(start, end, t * t);
                    yield return null;
                }

                _panel.localPosition = end;
                _panel.gameObject.SetActive(false);
            }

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
