using System;
using UnityEngine;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 처치 수 카운터 (JH24)와 뼈 재화 표시. 적이 죽을 때마다(GameEvents.EnemyKilled) 처치 수(Count)를 1씩 센다 (결과 화면용).
    /// 체력 링 장식을 그린다. 11/26: 뼈 재화를 경험치로 되돌려 보유 뼈 표시(미니맵 아래)는 뺐다.
    /// 이 컴포넌트가 스스로 만든 오버레이 캔버스에 그린다. HUD 프리팹은 고치지 않는다.
    /// 씬이나 Run 프리팹에 이 컴포넌트 하나만 붙이면 동작한다. 결과 화면(ResultScreen)은 연결돼 있으면 Count를 읽어 표시한다.
    /// 씬을 다시 불러오면 새 인스턴스가 0부터 센다.
    /// </summary>
    public class BoneCounter : MonoBehaviour
    {
        private const float HudRingSize = 200f;
        internal const float RingPlaqueHalfAngle = 0.505f;
        private static readonly Vector2 HealthRingCenter = new Vector2(-450f, HudRingSize * 0.5f);
        private static Sprite _ringInlaySprite;
        private static Sprite _ringCrestSprite;

        // 아래 값은 모두 표시 연출 값이다 (게임플레이 수치 아님)
        [Tooltip("끄면 화면에 숫자를 그리지 않고 세기만 한다 (결과 화면만 쓸 때)")]
        [SerializeField] private bool _showHud = true;
        [Tooltip("화면 공통 스타일 (06.ScriptableObjects/UI/UITheme)")]
        [SerializeField] private UIThemeData _theme;
        [Tooltip("HUD(10) 위, 결과 화면(100) 아래")]
        [SerializeField] private int _sortingOrder = 20;

        /// <summary>이번 판에 부순 뼈 수.</summary>
        public int Count { get; private set; }

        /// <summary>예전 보유 뼈 표시 자리. 11/26부터 없어서 항상 null (튜토리얼 호환).</summary>
        public RectTransform HudRect => null;

        /// <summary>수가 바뀐 뒤 (새 수).</summary>
        public event Action<int> Changed;

        private void Awake()
        {
            UIKit.Use(_theme);
            if (_showHud)
            {
                CreatePlate();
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

        private void OnEnemyKilled(EnemyType type)
        {
            Count++;
            Changed?.Invoke(Count);
        }

        // 클릭을 받지 않는 오버레이 캔버스에 링 장식을 배치한다
        private void CreatePlate()
        {
            Canvas canvas = UIKit.CreateCanvas("BoneCounterCanvas", transform, _sortingOrder, out CanvasGroup group);
            group.blocksRaycasts = false;
            group.interactable = false;

            BuildRingDetails(canvas.transform);
        }

        public static void BuildRingDetails(Transform parent)
        {
            var bottomCenter = new Vector2(0.5f, 0f);
            Vector2 ringSize = Vector2.one * HudRingSize;
            PlaceRingDetail(parent, bottomCenter, HealthRingCenter, ringSize, false);
            PlaceRingDetail(parent, bottomCenter, new Vector2(-HealthRingCenter.x, HealthRingCenter.y), ringSize, true);
        }

        internal static Sprite RingInlay => _ringInlaySprite ??= UI_StarShine.DrawSprite(256, RingInlayPixel);

        internal static Sprite RingCrest => _ringCrestSprite ??= UI_StarShine.DrawSprite(256, RingCrestPixel);

        private static void PlaceRingDetail(Transform parent, Vector2 anchor, Vector2 position, Vector2 size, bool resource)
        {
            UI_HealthRing.Build(parent, anchor, position, size, RingInlay, resource);

            Image ornaments = UIKit.CreateImage("RingOrnaments", parent, RingCrest, Color.white);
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
            // 좌우도 상하 판처럼 링 띠(0.864~0.965) 전체 두께를 덮고, 끝부분만 가늘게 깎는다.
            float radial = radius - 0.9145f;
            float thick = 0.056f - Mathf.Max(0f, angle - 0.13f) * 0.8f;
            float edge = Mathf.Min((0.175f - angle) * radius, thick - Mathf.Abs(radial));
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
            float edge = Mathf.Min((RingPlaqueHalfAngle - angle) * radius, thick - Mathf.Abs(radial));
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
    }
}
