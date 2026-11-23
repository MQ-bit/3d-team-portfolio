using System.Collections;
using BoneBreaker.Generation;
using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker
{
    /// <summary>
    /// 막힌 벽 기믹 (JH27). 플레이어가 F를 CombatRulesData.WallHoldSeconds 동안 누르면 철창이 위로 올라가 길이 열린다.
    /// F 입력·홀드 판정은 PlayerInteraction이 한다. 이 컴포넌트는 IInteractable과 열림 연출만 갖는다.
    /// 상호작용 트리거는 Interactable 레이어, 길을 막는 충돌체는 Environment 레이어 자식으로 둔다.
    /// DungeonKit.GimmickWall에 넣으면 생성기가 BlockedWallSlot 자리에 놓는다.
    /// </summary>
    public sealed class GimmickWall : MonoBehaviour, IInteractable
    {
        private const string PromptText = "벽 열기";

        [Tooltip("홀드 시간을 읽는다 (06.ScriptableObjects/Rules/CombatRules)")]
        [SerializeField] private CombatRulesData _rules;
        [Tooltip("철창이 올라가는 시간을 읽는다 (06.ScriptableObjects/Dungeon/GimmickData)")]
        [SerializeField] private GimmickData _data;
        [Tooltip("위로 올라갈 철창 모델")]
        [SerializeField] private Transform _panel;
        [Tooltip("F 상호작용 탐지용 트리거 (Interactable 레이어). 열기 시작하면 끈다")]
        [SerializeField] private Collider _interactTrigger;
        [Tooltip("길을 막는 충돌체 (Environment 레이어). 지나갈 높이까지 올라가면 끈다")]
        [SerializeField] private Collider[] _blockers;
        [Tooltip("길을 막는 NavMeshObstacle(carve). 지나갈 높이까지 올라가면 끈다")]
        [SerializeField] private NavMeshObstacle _obstacle;
        [Tooltip("다 올라간 뒤 다시 켤 충돌체 (철창과 함께 머리 위로 올라간 것). 카메라가 가리는 철창을 반투명하게 할 때 쓴다")]
        [SerializeField] private Collider[] _overheadColliders = System.Array.Empty<Collider>();
        [Tooltip("임시 홀드 진행 막대 (로컬 X로 늘린다). 11/23: F 안내 링 게이지(UI_InteractionPrompt)가 대신해 프리팹에서 뺐다. 비워 두면 그리지 않는다")]
        [SerializeField] private Transform _progressFill;

        // 연출 값
        [Tooltip("철창이 올라가는 높이 (m)")]
        [SerializeField] private float _liftHeight = 3.6f;
        [Tooltip("이 높이(m)를 넘으면 지나갈 수 있게 길을 연다 (캐릭터 키보다 조금 높게)")]
        [SerializeField] private float _passHeight = 2.2f;
        [Tooltip("올라가기 전 덜컹거리는 시간 (초)")]
        [SerializeField] private float _rattleSeconds = 0.25f;
        [Tooltip("덜컹거리는 폭 (m)")]
        [SerializeField] private float _rattle = 0.05f;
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

        // 성문 철창처럼: 잠깐 덜컹거린 뒤 천천히 출발해 끌려 올라간다. 사람이 지나갈 높이를 넘으면 길을 연다
        private IEnumerator Lift()
        {
            if (_panel != null)
            {
                Vector3 start = _panel.localPosition;
                float elapsed = 0f;
                while (elapsed < _rattleSeconds)
                {
                    elapsed += Time.deltaTime;
                    _panel.localPosition = start + new Vector3(Random.Range(-_rattle, _rattle), Random.Range(0f, _rattle), 0f);
                    yield return null;
                }

                elapsed = 0f;
                SoundManager.Play(SoundId.Gimmick_WallOpen, transform.position);
                while (elapsed < OpenSeconds)
                {
                    elapsed += Time.deltaTime;
                    float t = Mathf.Clamp01(elapsed / OpenSeconds);
                    float height = Mathf.SmoothStep(0f, _liftHeight, t);
                    _panel.localPosition = start + Vector3.up * height;
                    if (height >= _passHeight)
                    {
                        OpenPath();
                    }

                    yield return null;
                }

                _panel.localPosition = start + Vector3.up * _liftHeight;
            }

            OpenPath();
            // 철창과 함께 머리 위로 올라간 충돌체는 다시 켠다: 지나가는 데는 걸리지 않고,
            // 카메라(OcclusionFader)가 이 충돌체로 가리는 철창을 찾아 벽처럼 반투명하게 만든다
            foreach (Collider overhead in _overheadColliders)
            {
                if (overhead != null)
                {
                    overhead.enabled = true;
                }
            }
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
