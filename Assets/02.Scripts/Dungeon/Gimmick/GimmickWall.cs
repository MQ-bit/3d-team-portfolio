using System.Collections;
using BoneBreaker.Generation;
using UnityEngine;
using UnityEngine.AI;

namespace BoneBreaker
{
    /// <summary>
    /// 막힌 벽 기믹 (JH27). 플레이어가 F를 CombatRulesData.WallHoldSeconds 동안 누르면 창살이 위로 올라가 길이 열린다 (감옥 문과 같은 연출, GateBars).
    /// 11/26: 문틀(wall_doorway)을 늘려 쓰던 것을 없앴다. 열린 면 폭(여러 칸 가능) 전체를 창살 판(Gate_PanelBars, 바닥까지 턱 없음)으로
    /// 칸마다 이어 한 메시로 막는다. 양 끝은 원래 있던 벽이 맡고, 칸 사이에는 기둥·벽 없이 창살만 이어진다.
    /// 창살은 판 꼭대기 선으로 빨려 올라가듯 사라진다 (그 높이에서 자름).
    /// F 입력·홀드 판정은 PlayerInteraction이 한다. 이 컴포넌트는 IInteractable과 열림 연출만 갖는다.
    /// 상호작용 트리거는 Interactable 레이어, 길을 막는 충돌체는 Environment 레이어 자식으로 둔다.
    /// DungeonKit.GimmickWall에 넣으면 생성기가 BlockedWallSlot 자리에 놓는다.
    /// 11/28 (송재현): F 안내는 멀리서도(WallInteractDepth) 뜨지만, 여는 것은 가까이(WallOpenDepth 상자 + 상호작용 거리)에서만 된다.
    /// 멀면 안내 문구를 '가까이 가서 벽 열기'로 바꾸고 홀드 시간을 무한으로 둬서 게이지가 차지 않는다 (PlayerInteraction은 고치지 않는다).
    /// 멀리서 F를 누른 채 걸어와도 도착하자마자 열리지 않게, 가까워진 뒤 홀드 시간만큼 지나야 연다.
    /// </summary>
    public sealed class GimmickWall : MonoBehaviour, IInteractable
    {
        private const string PromptText = "벽 열기";
        private const string FarPromptText = "가까이 가서 벽 열기";
        private const float NearHoldSlack = 0.1f;   // 가까워진 프레임과 홀드 시작 프레임이 어긋나는 만큼 (판정 여유값)

        [Tooltip("홀드 시간을 읽는다 (06.ScriptableObjects/Rules/CombatRules)")]
        [SerializeField] private CombatRulesData _rules;
        [Tooltip("창살이 올라가는 시간·덜컹거림을 읽는다 (06.ScriptableObjects/Dungeon/GimmickData)")]
        [SerializeField] private GimmickData _data;
        [Tooltip("위로 올라갈 창살. Gate_PanelBars 메시(벽 한 칸)를 넣어 두면 열린 면 폭만큼 칸마다 이어 붙인 메시로 바꾼다")]
        [SerializeField] private Transform _bars;
        [Tooltip("F 상호작용 탐지용 트리거 (Interactable 레이어). 열기 시작하면 끈다")]
        [SerializeField] private Collider _interactTrigger;
        [Tooltip("길을 막는 충돌체 (Environment 레이어). 창살이 지나갈 만큼 올라가면 끈다")]
        [SerializeField] private Collider[] _blockers;
        [Tooltip("길을 막는 NavMeshObstacle(carve). 창살이 지나갈 만큼 올라가면 끈다")]
        [SerializeField] private NavMeshObstacle _obstacle;
        [Tooltip("임시 홀드 진행 막대 (로컬 X로 늘린다). 11/23: F 안내 링 게이지(UI_InteractionPrompt)가 대신해 프리팹에서 뺐다. 비워 두면 그리지 않는다")]
        [SerializeField] private Transform _progressFill;

        private PlayerInteraction _interaction;
        private Vector3 _fillScale;
        private bool _opened;
        private Vector3 _openBoxCenter;
        private Vector3 _openBoxHalf;
        private bool _wasNear;
        private float _nearSince;

        public string Prompt => PlayerNear() ? PromptText : FarPromptText;
        // 멀면 무한: 링 게이지가 차지 않고 홀드가 끝나지 않는다
        public float HoldSeconds => !PlayerNear() ? float.PositiveInfinity : _rules != null ? _rules.WallHoldSeconds : 0f;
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

            BlockedWallSlot slot = GetComponentInParent<BlockedWallSlot>();
            if (slot != null && slot.Width > 0f)
            {
                FitWidth(slot.Width);
            }

            // 여는 범위 상자는 넓히기 전 F 범위 상자(폭 맞춤 뒤)를 앞뒤 WallOpenDepth로 둔 것 (트리거 로컬 기준)
            if (_interactTrigger is BoxCollider box)
            {
                _openBoxCenter = box.center;
                _openBoxHalf = new Vector3(box.size.x, box.size.y, _data != null ? _data.WallOpenDepth : box.size.z) * 0.5f;
            }

            // 11/27: 멀리서도 'F 벽 열기'가 뜨도록 F 범위 상자를 앞뒤로 넓힌다 (프리팹 3m → GimmickData 값)
            if (_data != null && _interactTrigger is BoxCollider trigger && _data.WallInteractDepth > 0f)
            {
                Vector3 size = trigger.size;
                size.z = _data.WallInteractDepth;
                trigger.size = size;
            }
        }

        // 조종 캐릭터가 여는 범위 상자에서 상호작용 거리 안에 있는지
        private bool PlayerNear()
        {
            if (_interactTrigger == null || _rules == null || !Party.HasPlayer || Party.Player.Object == null)
            {
                return true;
            }

            Transform box = _interactTrigger.transform;
            Vector3 local = box.InverseTransformPoint(Party.Player.Object.transform.position) - _openBoxCenter;
            Vector3 clamped = Vector3.Max(-_openBoxHalf, Vector3.Min(_openBoxHalf, local));
            Vector3 gap = box.TransformVector(local - clamped);
            float range = _rules.InteractRange;
            return gap.sqrMagnitude <= range * range;
        }

        // 창살을 열린 면 폭만큼 칸마다 이어 붙이고, 길 막기·F 범위 상자도 그 폭으로 넓힌다 (늘리지 않으니 창살 간격·굵기는 그대로)
        private void FitWidth(float width)
        {
            if (_bars != null && _bars.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null)
            {
                Mesh panel = filter.sharedMesh;
                float panelWidth = panel.bounds.size.x;
                int count = Mathf.Max(1, Mathf.RoundToInt(width / Mathf.Max(0.01f, panelWidth)));
                var parts = new CombineInstance[count];
                for (int i = 0; i < count; i++)
                {
                    float x = (i + 0.5f - count * 0.5f) * panelWidth - panel.bounds.center.x;
                    parts[i] = new CombineInstance { mesh = panel, transform = Matrix4x4.Translate(new Vector3(x, 0f, 0f)) };
                }

                var combined = new Mesh { name = $"{panel.name}_x{count}" };
                combined.CombineMeshes(parts, true, true);
                filter.sharedMesh = combined;
            }

            foreach (Collider blocker in _blockers)
            {
                Widen(blocker, width);
            }

            Widen(_interactTrigger, width);
            // 11/26: 창살 위를 감싸는 벽 띠도 같은 폭으로 (GateLintel)
            GateLintel lintel = GetComponentInChildren<GateLintel>(true);
            if (lintel != null)
            {
                lintel.Fit(width);
            }

            if (_obstacle != null)
            {
                Vector3 size = _obstacle.size;
                size.x = width;
                _obstacle.size = size;
            }
        }

        private static void Widen(Collider collider, float width)
        {
            if (collider is BoxCollider box)
            {
                Vector3 size = box.size;
                size.x = width;
                box.size = size;
            }
        }

        public bool CanInteract(GameObject user) => !_opened && isActiveAndEnabled && user != null;

        public void Interact(GameObject user)
        {
            // 멀리서 누른 채 다가왔으면, 가까워진 뒤 홀드 시간을 다 채워야 연다 (PlayerInteraction이 홀드를 끝냈어도)
            if (!CanInteract(user) || !PlayerNear() || Time.time - _nearSince < HoldSeconds - NearHoldSlack)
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
            bool near = !_opened && PlayerNear();
            if (near && !_wasNear)
            {
                _nearSince = Time.time;
            }

            _wasNear = near;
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

        // 창살을 위로 올린다 (감옥 문과 같은 연출·수치, GateBars). 문틀이 없으니 창살 판 꼭대기에서 잘라
        // 꼭대기 선으로 빨려 들어가 보이게 한다. 지나갈 만큼 올라가면 길을 연다
        private IEnumerator Lift()
        {
            yield return GateBars.Raise(_bars, _data, SoundId.Gimmick_JailBars, OpenPath, false, GateBars.MeshTop(_bars));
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
