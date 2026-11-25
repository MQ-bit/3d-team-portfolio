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
        private static readonly Color BoneTint = new Color(0.76f, 0.76f, 0.76f);
        private const float HudRingSize = 200f;
        private static readonly Vector2 HealthRingCenter = new Vector2(-450f, HudRingSize * 0.5f);
        // 포션 표시는 오른쪽 위 뼈 표시 바로 왼쪽에 같은 모양(아이콘 + 숫자)으로 나란히 둔다 (뼈 표시 기준 가로 간격)
        private const float PotionDisplayGap = 92f;
        private static Sprite _ringInlaySprite;
        private static Sprite _ringCrestSprite;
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
            if (_ringInlaySprite == null)
            {
                _ringInlaySprite = UI_StarShine.DrawSprite(256, RingInlayPixel);
                _ringCrestSprite = UI_StarShine.DrawSprite(256, RingCrestPixel);
            }

            // 왼쪽 링의 붉은 띠는 체력 게이지, 오른쪽 링은 자원 구슬(UI_ResourceOrb)을 따르는 게이지(UI_HealthRing)다.
            PlaceRingDetail(canvas.transform, bottomCenter, HealthRingCenter, Vector2.one * HudRingSize, false);
            PlaceRingDetail(canvas.transform, bottomCenter, new Vector2(-HealthRingCenter.x, HealthRingCenter.y),
                Vector2.one * HudRingSize, true);

            // 포션 표시: 뼈 표시(BoneDisplay) 바로 왼쪽에 같은 모양(아이콘 + 숫자)으로 둔다.
            // 인벤토리에 연결되면 보유량 표시를 갱신한다.
            if (_potionSprite == null)
            {
                _potionSprite = UI_StarShine.DrawSprite(48, PotionPixel);
            }

            RectTransform potionDisplay = new GameObject("PotionDisplay", typeof(RectTransform)).GetComponent<RectTransform>();
            potionDisplay.SetParent(canvas.transform, false);
            UIKit.Place(potionDisplay, topRight, _offset + new Vector2(-PotionDisplayGap, 0f), new Vector2(122f, 34f));
            Image potion = UIKit.CreateImage("PotionPlaceholder", potionDisplay, _potionSprite, Color.white);
            potion.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.75f);
            UIKit.Place(potion.rectTransform, center, new Vector2(-26f, 0f), Vector2.one * 30f);
            Text potionCount = UIKit.CreateText("PotionCountPlaceholder", potionDisplay, "0", _fontSize, new Color(0.88f, 0.88f, 0.88f), FontStyle.Bold);
            potionCount.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
            potionCount.alignment = TextAnchor.MiddleLeft;
            potionCount.horizontalOverflow = HorizontalWrapMode.Overflow;
            UIKit.Place(potionCount.rectTransform, center, new Vector2(22f, 0f), new Vector2(64f, 34f));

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

        private static void PlaceRingDetail(Transform parent, Vector2 anchor, Vector2 position, Vector2 size, bool resource)
        {
            UI_HealthRing.Build(parent, anchor, position, size, _ringInlaySprite, resource);

            Image ornaments = UIKit.CreateImage("RingOrnaments", parent, _ringCrestSprite, Color.white);
            UIKit.Place(ornaments.rectTransform, anchor, position, size);
        }

        private static Color RingInlayPixel(float x, float y)
        {
            // 기존 리벳 위치까지 덮되 양쪽 테두리 선은 살린다.
            float radius = Mathf.Sqrt(x * x + y * y);
            float band = Mathf.Clamp01(Mathf.Min(radius - 0.864f, 0.965f - radius) * 200f);
            float shade = Mathf.Lerp(0.55f, 1f, (y + 1f) * 0.5f);
            // 두들겨 편 철판 결: 큰 얼룩과 잔 알갱이, 띠를 따라 도는 솔질 자국
            float angle = Mathf.Atan2(y, x);
            float hammered = Mathf.PerlinNoise(31f + x * 9f, 17f + y * 9f) * 0.6f
                + Mathf.PerlinNoise(53f + x * 34f, 71f + y * 34f) * 0.4f;
            float grain = Mathf.PerlinNoise(11f + x * 120f, 5f + y * 120f);
            float brushed = Mathf.PerlinNoise(angle * 38f + 4f, radius * 6f);
            float texture = 0.98f + (hammered - 0.5f) * 0.55f + (grain - 0.5f) * 0.28f + (brushed - 0.5f) * 0.2f;
            return new Color(shade * texture, shade * texture, shade * texture, band);
        }

        private static Color RingCrestPixel(float x, float y)
        {
            // 상하좌우에 링 곡선을 따르는 얕은 철제 문양을 만든다. 위·아래는 체력 게이지가 닿지 않는 구간을 덮는 긴 판이다.
            float absX = Mathf.Abs(x);
            float absY = Mathf.Abs(y);
            if (absY >= absX)
            {
                return RingPlaquePixel(x, y);
            }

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

            // 문양 면: 깎아 낸 돌 결과 알갱이, 가로로 새긴 세 줄 홈, 가운데 박힌 쇠못
            float chiseled = Mathf.PerlinNoise(7f + x * 22f, 13f + y * 22f) * 0.65f
                + Mathf.PerlinNoise(41f + x * 70f, 3f + y * 70f) * 0.35f;
            float grain = Mathf.PerlinNoise(19f + x * 120f, 29f + y * 120f);
            float tangent = Mathf.Min(absX, absY);
            float ribs = 0f;
            for (int i = 1; i <= 3; i++)
            {
                ribs = Mathf.Max(ribs, Mathf.Clamp01((0.0035f - Mathf.Abs(tangent - 0.034f * i)) * 260f));
            }

            ribs *= Mathf.Clamp01(0.6f - Mathf.Abs(radial) * 14f) * (1f - bevel);
            float stud = Mathf.Clamp01((0.021f - Mathf.Sqrt(tangent * tangent + radial * radial)) * 180f);
            float studLight = Mathf.Clamp01(0.5f + (0.021f - Mathf.Sqrt(
                (tangent + 0.006f) * (tangent + 0.006f) + (radial - 0.006f) * (radial - 0.006f))) * 40f);
            shade *= 0.86f + (chiseled - 0.5f) * 0.5f + (grain - 0.5f) * 0.26f;
            shade = Mathf.Lerp(shade, shade * 0.45f, ribs);
            shade = Mathf.Lerp(shade, Mathf.Lerp(0.30f, 0.78f, studLight), stud);
            return new Color(shade, shade, shade, opacity);
        }

        // 링 위·아래를 덮는 판. 구슬(반높이 82)이 링 띠(반지름 91.45)보다 작아서, 구슬 액체선이 닿지 않는
        // 위아래 각 약 26.3도(0.459rad)는 게이지가 보이면 안 된다. 띠 전체 두께를 덮고 그 각도를 넘어서까지 이어진다.
        private static Color RingPlaquePixel(float x, float y)
        {
            float absX = Mathf.Abs(x);
            float radius = Mathf.Sqrt(x * x + y * y);
            float angle = Mathf.Atan2(absX, Mathf.Abs(y));         // 세로 축에서 벌어진 각
            float radial = radius - 0.9145f;                        // 띠 가운데(BoneCounter의 RingInlay 0.864~0.965) 기준
            float thick = 0.056f - Mathf.Max(0f, angle - 0.47f) * 0.8f;
            float edge = Mathf.Min((0.505f - angle) * radius, thick - Mathf.Abs(radial));
            float opacity = Mathf.Clamp01(edge * 240f);
            float bevel = 1f - Mathf.SmoothStep(0f, 0.013f, edge);
            float light = Mathf.Lerp(0.19f, 0.54f, Mathf.Clamp01(0.5f + Mathf.Sign(radial) * (0.24f * x + 0.48f * y)));
            float face = Mathf.Lerp(0.27f, 0.39f, Mathf.Clamp01((y + 1f) * 0.5f));
            float shade = Mathf.Lerp(face, light, bevel);

            // 판 면: 안쪽 오목한 홈 판, 그 테두리의 가는 빛, 세로 홈 세 쌍, 가운데 쇠못, 돌 결과 알갱이
            float panelEdge = Mathf.Min((0.43f - angle) * radius, 0.034f - Mathf.Abs(radial));
            float panel = Mathf.Clamp01(panelEdge * 180f);
            float panelRim = Mathf.Clamp01(1f - Mathf.Abs(panelEdge - 0.004f) * 260f);
            float chiseled = Mathf.PerlinNoise(7f + x * 22f, 13f + y * 22f) * 0.65f
                + Mathf.PerlinNoise(41f + x * 70f, 3f + y * 70f) * 0.35f;
            float grain = Mathf.PerlinNoise(19f + x * 120f, 29f + y * 120f);
            shade *= 0.86f + (chiseled - 0.5f) * 0.5f + (grain - 0.5f) * 0.26f;
            shade = Mathf.Lerp(shade, shade * 0.55f, panel);
            shade += panelRim * 0.16f * (1f - bevel);

            float ribs = 0f;
            for (int i = 1; i <= 3; i++)
            {
                ribs = Mathf.Max(ribs, Mathf.Clamp01((0.0035f - Mathf.Abs(absX - 0.085f * i)) * 260f));
            }

            ribs *= panel;
            shade = Mathf.Lerp(shade, shade * 0.5f, ribs);
            float stud = Mathf.Clamp01((0.026f - Mathf.Sqrt(x * x + radial * radial)) * 180f);
            float studLight = Mathf.Clamp01(0.5f + (0.026f - Mathf.Sqrt(
                (x + 0.008f) * (x + 0.008f) + (radial - 0.008f) * (radial - 0.008f))) * 40f);
            shade = Mathf.Lerp(shade, Mathf.Lerp(0.30f, 0.78f, studLight), stud);
            return new Color(shade, shade, shade, opacity);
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
