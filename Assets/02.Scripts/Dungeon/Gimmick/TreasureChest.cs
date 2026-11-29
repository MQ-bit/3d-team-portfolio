using System.Collections;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 보물 상자 (11/29 송재현). 맵 생성기(DungeonBuilder.PlaceChests)가 곁가지 막다른 곳 구석에 2~3개 놓는다.
    /// 플레이어가 F로 열면 뚜껑이 열리고 금빛이 터진 뒤, 레벨과 상관없이 증강 카드를 한 번 더 고른다 (UI_LevelUpReward.GrantBonus).
    /// 카드를 고르고 창이 닫히면 안의 동전이 사라진다 (몸통 메시를 동전 없는 상자 것으로 바꾼다, Init).
    /// 한 번만 열린다. 모델(KayKit chest_gold)의 뚜껑 노드(이름에 "lid")를 돌려 연다.
    /// F 상호작용용 Interactable 트리거는 스스로 만든다 (모델의 몸 충돌체는 생성기가 붙인다).
    /// 아래 값은 모두 연출 값이다.
    /// </summary>
    public sealed class TreasureChest : MonoBehaviour, IInteractable
    {
        private const string PromptText = "보물 상자 열기";
        private const string LidKeyword = "lid";
        private static readonly Vector3 InteractAreaSize = new(2.6f, 2f, 2.6f);   // F 범위 (판정 여유값)
        private const float LidOpenAngle = -110f;    // 뚜껑이 뒤로 젖혀지는 각도 (모델 X축 기준)
        private const float LidOpenSeconds = 0.45f;
        private const float GlowRange = 7f;
        private const float GlowIntensity = 6f;
        private const float GlowSeconds = 1.2f;
        private const float IdleGlowIntensity = 0.6f; // 열기 전에도 여기 뭔가 있다는 것만 은은하게
        private static readonly Color GlowColor = new(1f, 0.78f, 0.35f);

        private Transform _lid;
        private Quaternion _lidClosed;
        private Collider _interactArea;
        private Light _glow;
        private bool _opened;

        private const float CardWaitSeconds = 3f;      // 카드가 뜨기를 기다리는 최대 시간 (못 뜨면 그냥 동전을 거둔다)
        private const float EmptyFlashIntensity = 3f;  // 동전이 사라질 때 잠깐 반짝이는 빛

        private Mesh _emptyBody;   // 동전 없는 몸통 (보물을 얻고 나면 바꾼다)
        private MeshFilter _body;

        public string Prompt => PromptText;
        public float HoldSeconds => 0f;
        public bool IsOpened => _opened;

        /// <summary>생성기가 놓을 때 부른다. emptyModel: 동전 없는 같은 모양 상자 (KayKit chest). 그 몸통 메시로 바꿔 동전을 지운다.</summary>
        public void Init(GameObject emptyModel)
        {
            _emptyBody = FindBody(emptyModel != null ? emptyModel.transform : null)?.sharedMesh;
        }

        // 뚜껑이 아닌 메시 (몸통)
        private static MeshFilter FindBody(Transform root)
        {
            if (root == null)
            {
                return null;
            }

            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!filter.name.ToLowerInvariant().Contains(LidKeyword))
                {
                    return filter;
                }
            }

            return null;
        }

        private void Awake()
        {
            _body = FindBody(transform);
            foreach (Transform child in GetComponentsInChildren<Transform>(true))
            {
                if (child != transform && child.name.ToLowerInvariant().Contains(LidKeyword))
                {
                    _lid = child;
                    _lidClosed = child.localRotation;
                    break;
                }
            }

            var area = new GameObject("InteractArea") { layer = GameLayers.Interactable };
            area.transform.SetParent(transform, false);
            area.transform.localPosition = Vector3.up * (InteractAreaSize.y * 0.5f);
            BoxCollider box = area.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = InteractAreaSize;
            _interactArea = box;

            var glow = new GameObject("Glow");
            glow.transform.SetParent(transform, false);
            glow.transform.localPosition = Vector3.up * 1.2f;
            _glow = glow.AddComponent<Light>();
            _glow.type = LightType.Point;
            _glow.color = GlowColor;
            _glow.range = GlowRange * 0.5f;
            _glow.intensity = IdleGlowIntensity;
            _glow.shadows = LightShadows.None;
        }

        public bool CanInteract(GameObject user)
        {
            return !_opened && Party.HasPlayer && user == Party.Player.Object;
        }

        public void Interact(GameObject user)
        {
            if (!CanInteract(user))
            {
                return;
            }

            _opened = true;
            _interactArea.enabled = false;
            SoundManager.Play(SoundId.Gimmick_LockBreak, transform.position);
            StartCoroutine(Open(user));
        }

        // 뚜껑이 젖혀지며 금빛이 확 퍼졌다가 잦아든다. 뚜껑이 다 열리면 카드를 띄운다 (실제 시간: 카드가 뜰 때 게임이 멈춘다)
        private IEnumerator Open(GameObject user)
        {
            bool granted = false;
            float elapsed = 0f;
            while (elapsed < GlowSeconds)
            {
                elapsed += Time.unscaledDeltaTime;
                float lid = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / LidOpenSeconds));
                if (_lid != null)
                {
                    _lid.localRotation = _lidClosed * Quaternion.Euler(LidOpenAngle * lid, 0f, 0f);
                }

                float burst = Mathf.Clamp01(elapsed / GlowSeconds);
                _glow.intensity = Mathf.Lerp(GlowIntensity, 0f, burst * burst);
                _glow.range = GlowRange;

                if (!granted && lid >= 1f)
                {
                    granted = true;
                    if (!UI_LevelUpReward.GrantBonus(user))
                    {
                        Debug.LogWarning($"[TreasureChest] {name}: 보상 카드(UI_LevelUpReward)가 없는 캐릭터라 증강을 주지 못했습니다.", this);
                    }
                }

                yield return null;
            }

            _glow.enabled = false;

            // 보물을 얻고 나면(증강 카드를 고르고 창이 닫히면) 안의 동전이 사라진다
            // 다른 창(캐릭터 책 등)이 멈춘 동안에는 카드가 아직 못 뜬 것이니 기다리는 시간을 세지 않는다
            float waited = 0f;
            while (!UI_LevelUpReward.IsVisible && waited < CardWaitSeconds)
            {
                if (!TimeControl.IsPaused)
                {
                    waited += Time.unscaledDeltaTime;
                }

                yield return null;
            }

            while (UI_LevelUpReward.IsVisible)
            {
                yield return null;
            }

            if (_body != null && _emptyBody != null)
            {
                _body.sharedMesh = _emptyBody;
                _glow.enabled = true;
                _glow.range = GlowRange * 0.5f;
                for (float t = 0f; t < LidOpenSeconds; t += Time.unscaledDeltaTime)
                {
                    _glow.intensity = Mathf.Lerp(EmptyFlashIntensity, 0f, t / LidOpenSeconds);
                    yield return null;
                }

                _glow.enabled = false;
            }
        }
    }
}
