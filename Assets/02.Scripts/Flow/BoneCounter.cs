using System;
using UnityEngine;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 처치 수 카운터 (JH24)와 뼈 재화 표시. 적이 죽을 때마다(GameEvents.EnemyKilled) 처치 수(Count)를 1씩 센다 (결과 화면용).
    /// 체력 포션 자리는 체력 구슬과 Q 슬롯 사이에, 보유 뼈(BoneWallet.Bones)는 미니맵 아래에 표시한다.
    /// 뼈를 얻으면 숫자가 튀고 뼈 아이콘이 잠깐 밝아진다.
    /// 이 컴포넌트가 스스로 만든 오버레이 캔버스에 그린다. HUD 프리팹은 고치지 않는다.
    /// 씬이나 Run 프리팹에 이 컴포넌트 하나만 붙이면 동작한다. 결과 화면(ResultScreen)은 연결돼 있으면 Count를 읽어 표시한다.
    /// 씬을 다시 불러오면 새 인스턴스가 0부터 센다.
    /// </summary>
    public class BoneCounter : MonoBehaviour
    {
        private static readonly Vector2 PotionSlotSize = new Vector2(72f, 72f);
        private static readonly Color BoneTint = new Color(0.76f, 0.76f, 0.76f);
        private static readonly Vector2 HealthRingCenter = new Vector2(-470f, 116f);
        private static readonly Vector2 PotionSlotCenter = new Vector2(-318f, 164f);
        private const float HealthRingOuterRadius = 112f;
        private const float PotionRingOuterRadius = 35f;
        private static Sprite _ringInlaySprite;
        private static Sprite _ringCrestSprite;
        private static Sprite _potionJoinSprite;
        private static Sprite _potionSocketSprite;
        private static Sprite _potionSprite;

        // 아래 값은 모두 표시 연출 값이다 (게임플레이 수치 아님)
        [Tooltip("끄면 화면에 숫자를 그리지 않고 세기만 한다 (결과 화면만 쓸 때)")]
        [SerializeField] private bool _showHud = true;
        [Tooltip("화면 공통 스타일 (06.ScriptableObjects/UI/UITheme)")]
        [SerializeField] private UIThemeData _theme;
        [SerializeField] private Material _boneIconMaterial;
        [SerializeField] private int _fontSize = 24;
        [Tooltip("화면 오른쪽 위 기준 뼈 위치 (1920×1080 기준 px). 미니맵 바로 아래")]
        [SerializeField] private Vector2 _offset = new Vector2(-145f, -207f);
        [Tooltip("HUD(10) 위, 결과 화면(100) 아래")]
        [SerializeField] private int _sortingOrder = 20;
        [Tooltip("숫자가 오를 때 잠깐 커지는 배율")]
        [SerializeField] private float _punchScale = 1.25f;
        [Tooltip("커졌다 돌아오는 시간 (실제 시간, 초)")]
        [SerializeField] private float _punchSeconds = 0.15f;

        private Text _label;
        private Image _boneIcon;
        private float _punchUntil;
        private BoneWallet _wallet;
        private int _shownBones = -1;

        /// <summary>이번 판에 부순 뼈 수.</summary>
        public int Count { get; private set; }

        public RectTransform HudRect { get; private set; }

        /// <summary>수가 바뀐 뒤 (새 수).</summary>
        public event Action<int> Changed;

        private void Awake()
        {
            UIKit.Use(_theme);
            if (_showHud)
            {
                CreatePlate();
                Refresh();
            }
        }

        private void OnEnable()
        {
            GameEvents.EnemyKilled += OnEnemyKilled;
        }

        private void OnDisable()
        {
            GameEvents.EnemyKilled -= OnEnemyKilled;
        }

        private void Update()
        {
            if (_label == null)
            {
                return;
            }

            FollowWallet();
            float remaining = _punchUntil - Time.unscaledTime;
            float t = _punchSeconds > 0f ? Mathf.Clamp01(remaining / _punchSeconds) : 0f;
            _label.rectTransform.localScale = Vector3.one * Mathf.Lerp(1f, _punchScale, t);
            if (_boneIcon != null)
            {
                _boneIcon.color = Color.Lerp(BoneTint, Color.white, t);
            }
        }

        private void OnEnemyKilled(EnemyType type)
        {
            Count++;
            Changed?.Invoke(Count);
        }

        // 지갑은 판 시작 때 플레이어에 붙는다. 바뀐 지갑을 따라가고, 뼈가 늘면 튀게 한다
        private void FollowWallet()
        {
            BoneWallet wallet = BoneWallet.Current;
            if (wallet != _wallet)
            {
                _wallet = wallet;
                _shownBones = -1;
            }

            int bones = _wallet != null ? _wallet.Bones : 0;
            if (bones == _shownBones)
            {
                return;
            }

            if (_shownBones >= 0 && bones > _shownBones)
            {
                _punchUntil = Time.unscaledTime + _punchSeconds;
            }

            _shownBones = bones;
            Refresh();
        }

        private void Refresh()
        {
            if (_label != null)
            {
                _label.text = Mathf.Max(0, _shownBones).ToString();
            }
        }

        // 클릭을 받지 않는 오버레이 캔버스에 포션과 뼈를 배치한다
        private void CreatePlate()
        {
            Canvas canvas = UIKit.CreateCanvas("BoneCounterCanvas", transform, _sortingOrder, out CanvasGroup group);
            group.blocksRaycasts = false;
            group.interactable = false;

            var bottomCenter = new Vector2(0.5f, 0f);
            Vector2 topRight = Vector2.one;
            var center = new Vector2(0.5f, 0.5f);
            if (_potionSocketSprite == null)
            {
                _potionSocketSprite = UI_StarShine.DrawSprite(128, PotionSocketPixel);
            }

            if (_ringInlaySprite == null)
            {
                _ringInlaySprite = UI_StarShine.DrawSprite(256, RingInlayPixel);
                _ringCrestSprite = UI_StarShine.DrawSprite(256, RingCrestPixel);
            }

            PlaceRingDetail(canvas.transform, bottomCenter, HealthRingCenter, Vector2.one * 232f,
                new Color(0.40f, 0.10f, 0.13f));
            PlaceRingDetail(canvas.transform, bottomCenter, new Vector2(-HealthRingCenter.x, HealthRingCenter.y),
                Vector2.one * 232f, new Color(0.27f, 0.23f, 0.21f));

            if (_potionJoinSprite == null)
            {
                _potionJoinSprite = UI_StarShine.DrawSprite(64, PotionJoinPixel);
            }

            Vector2 direction = (PotionSlotCenter - HealthRingCenter).normalized;
            Vector2 healthEdge = HealthRingCenter + direction * HealthRingOuterRadius;
            Vector2 potionEdge = PotionSlotCenter - direction * PotionRingOuterRadius;
            Image potionJoin = UIKit.CreateImage("PotionRingJoin", canvas.transform, _potionJoinSprite, Color.white);
            // 금속 받침의 끝만 링 가장자리에 닿도록 1px씩 여유를 둔다.
            var joinSize = new Vector2(Vector2.Distance(healthEdge, potionEdge) + 2f, 27f);
            UIKit.Place(potionJoin.rectTransform, bottomCenter, (healthEdge + potionEdge) * 0.5f, joinSize);
            float joinAngle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            potionJoin.rectTransform.localRotation = Quaternion.Euler(0f, 0f, joinAngle);

            Image potionSlot = UIKit.CreateImage("PotionSlot", canvas.transform, _potionSocketSprite, Color.white);
            RectTransform slot = potionSlot.rectTransform;
            UIKit.Place(slot, bottomCenter, PotionSlotCenter, PotionSlotSize);

            // 인벤토리에 연결되면 보유량 표시를 갱신한다.
            if (_potionSprite == null)
            {
                _potionSprite = UI_StarShine.DrawSprite(48, PotionPixel);
            }
            Image potion = UIKit.CreateImage("PotionPlaceholder", slot, _potionSprite, Color.white);
            UIKit.Place(potion.rectTransform, center, Vector2.zero, Vector2.one * 40f);
            Text potionCount = UIKit.CreateText("PotionCountPlaceholder", slot, "0", 15, new Color(0.92f, 0.92f, 0.92f), FontStyle.Bold);
            potionCount.alignment = TextAnchor.MiddleCenter;
            Outline countOutline = potionCount.gameObject.AddComponent<Outline>();
            countOutline.effectColor = new Color(0f, 0f, 0f, 0.95f);
            countOutline.effectDistance = new Vector2(1.5f, -1.5f);
            UIKit.Place(potionCount.rectTransform, center, new Vector2(0f, -17f), new Vector2(32f, 18f));

            RectTransform bone = new GameObject("BoneDisplay", typeof(RectTransform)).GetComponent<RectTransform>();
            bone.SetParent(canvas.transform, false);
            UIKit.Place(bone, topRight, _offset, new Vector2(122f, 34f));
            _boneIcon = UIKit.CreateBoneIcon(bone, 30f);
            _boneIcon.material = _boneIconMaterial;
            _boneIcon.color = BoneTint;
            _boneIcon.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.75f);
            _boneIcon.rectTransform.anchoredPosition = new Vector2(-26f, 0f);

            _label = UIKit.CreateText("BoneCount", bone, "0", _fontSize, new Color(0.88f, 0.88f, 0.88f), FontStyle.Bold);
            _label.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
            _label.alignment = TextAnchor.MiddleLeft;
            _label.horizontalOverflow = HorizontalWrapMode.Overflow;
            UIKit.Place(_label.rectTransform, center, new Vector2(22f, 0f), new Vector2(64f, 34f));
            HudRect = bone;
        }

        private static void PlaceRingDetail(Transform parent, Vector2 anchor, Vector2 position, Vector2 size, Color tint)
        {
            Image inlay = UIKit.CreateImage("RingInlay", parent, _ringInlaySprite, tint);
            UIKit.Place(inlay.rectTransform, anchor, position, size);
            Image ornaments = UIKit.CreateImage("RingOrnaments", parent, _ringCrestSprite, Color.white);
            UIKit.Place(ornaments.rectTransform, anchor, position, size);
        }

        private static Color RingInlayPixel(float x, float y)
        {
            // 기존 리벳 위치까지 덮되 양쪽 테두리 선은 살린다.
            float radius = Mathf.Sqrt(x * x + y * y);
            float band = Mathf.Clamp01(Mathf.Min(radius - 0.864f, 0.965f - radius) * 200f);
            float shade = Mathf.Lerp(0.55f, 1f, (y + 1f) * 0.5f);
            return new Color(shade, shade, shade, band);
        }

        private static Color RingCrestPixel(float x, float y)
        {
            // 상하좌우에 링 곡선을 따르는 얕은 철제 문양을 만든다.
            float absX = Mathf.Abs(x);
            float absY = Mathf.Abs(y);
            float angle = Mathf.Atan2(Mathf.Min(absX, absY), Mathf.Max(absX, absY));
            float radius = Mathf.Sqrt(x * x + y * y);
            float taper = 1f - Mathf.SmoothStep(0.035f, 0.175f, angle);
            float radial = radius - 0.919f;
            float edge = Mathf.Min(0.175f - angle, 0.008f + 0.027f * taper - Mathf.Abs(radial));
            float opacity = Mathf.Clamp01(edge * 240f);
            float bevel = 1f - Mathf.SmoothStep(0f, 0.013f, edge);
            float light = Mathf.Lerp(0.19f, 0.54f, Mathf.Clamp01(0.5f + Mathf.Sign(radial) * (0.24f * x + 0.48f * y)));
            float face = Mathf.Lerp(0.27f, 0.39f, Mathf.Clamp01((y + 1f) * 0.5f));
            float groove = Mathf.Clamp01((0.009f - Mathf.Abs(radial + 0.012f)) * 135f)
                * (1f - Mathf.SmoothStep(0.048f, 0.13f, angle));
            float shade = Mathf.Lerp(Mathf.Lerp(face, light, bevel), 0.15f, groove * 0.7f);
            return new Color(shade, shade, shade, opacity);
        }

        private static Color PotionSocketPixel(float x, float y)
        {
            float radius = Mathf.Sqrt(x * x + y * y);
            float rim = Mathf.SmoothStep(0f, 1f, (radius - 0.79f) / 0.05f);
            float bevel = Mathf.SmoothStep(0f, 1f, (radius - 0.86f) / 0.09f);
            float upperLight = Mathf.Clamp01(0.5f + 0.43f * y - 0.12f * x);
            float face = Mathf.Lerp(0.24f, 0.46f, upperLight);
            float metal = Mathf.Lerp(face, face * 0.64f, bevel);
            var well = new Color(0.11f, 0.10f, 0.10f);
            var pixel = Color.Lerp(well, new Color(metal, metal, metal), rim);
            pixel.a = Mathf.Clamp01((0.977f - radius) * 64f);
            return pixel;
        }

        private static Color PotionJoinPixel(float x, float y)
        {
            // 링 양쪽에서 넓어지고 중앙에서 좁아지는 금속 받침의 단면.
            float end = Mathf.Abs(x);
            float halfHeight = Mathf.Lerp(0.60f, 0.94f, end * end);
            float edge = halfHeight - Mathf.Abs(y);
            var metal = Color.Lerp(new Color(0.12f, 0.12f, 0.12f), new Color(0.23f, 0.23f, 0.23f), (y + 1f) * 0.5f);
            Color bevel = y > 0f ? new Color(0.38f, 0.38f, 0.38f) : new Color(0.19f, 0.19f, 0.19f);
            var pixel = Color.Lerp(metal, bevel, 1f - Mathf.SmoothStep(0f, 1f, (edge - 0.10f) / 0.21f));
            // 소켓과 붙는 쪽의 작은 마름모 홈 하나.
            float clasp = Mathf.Abs(x - 0.22f) / 0.52f + Mathf.Abs(y) / 0.27f;
            float engraving = Mathf.Clamp01((1f - clasp) * 12f);
            float rim = Mathf.SmoothStep(0.62f, 0.94f, clasp);
            var stamp = Color.Lerp(new Color(0.10f, 0.10f, 0.10f), new Color(0.43f, 0.43f, 0.43f), rim);
            pixel = Color.Lerp(pixel, stamp, engraving);
            pixel.a = Mathf.Clamp01(edge * 24f);
            return pixel;
        }

        private static Color PotionPixel(float x, float y)
        {
            float width = Mathf.Abs(x);
            if (width <= 0.24f && y >= 0.55f && y <= 0.78f)
            {
                return new Color(0.71f, 0.52f, 0.29f);
            }

            float bodyY = (y + 0.23f) / 0.52f;
            float bodyX = x / 0.64f;
            float radius = bodyX * bodyX + bodyY * bodyY;
            bool neck = width <= 0.19f && y > 0.17f && y < 0.57f;
            if (radius > 1f && !neck)
            {
                return Color.clear;
            }

            if (radius > 0.72f || y > 0.04f)
            {
                return new Color(0.92f, 0.79f, 0.58f);
            }

            var darkRed = new Color(0.40f, 0.10f, 0.09f);
            var litRed = new Color(0.83f, 0.30f, 0.22f);
            return Color.Lerp(darkRed, litRed, Mathf.Clamp01((bodyY + 0.9f) * 0.8f - x * 0.35f));
        }
    }
}
