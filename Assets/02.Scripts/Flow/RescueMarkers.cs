using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 감옥에 붙잡힌 동료 표시 (JU19). 갇힌 동료 머리 위에 직업 초상화 아이콘을 띄우고,
    /// 화면 밖(뒤쪽 포함)이면 아이콘을 화면 가장자리에 붙이고 동료 쪽을 가리키는 화살표를 함께 띄운다. 구출(합류)되면 숨긴다.
    /// 11/23: 한 번에 모든 감옥을 알려 주지 않는다. 다음 구출 대상(갇힌 동료 중 시작 지점에서 가장 가까운 감옥)만 늘 보이고,
    /// 나머지는 플레이어가 MapRules.MarkerRevealDistance 안으로 다가가야 보인다. 첫 동료를 구하면 다음 동료가 다음 대상이 된다.
    /// 탈출구도 같은 방식으로, 플레이어가 그 거리 안으로 다가가면 금색 "출구" 표시가 뜬다 (화면 밖이면 가장자리 + 화살표).
    /// 테두리·화살표는 그 동료의 직업색(CompanionData 직업 성격의 Tint)으로 칠한다.
    /// 동료 목록은 CompanionSpawner가 만든 것을 직접 돈다. HUD 프리팹을 고치지 않도록 화면 덮개 캔버스를 스스로 만든다
    /// (HUD보다 아래에 그린다).
    /// </summary>
    public sealed class RescueMarkers : MonoBehaviour
    {
        // 연출 값
        private const int CanvasSortingOrder = -10;
        private const float PortraitInset = 0.78f;
        private static readonly Vector2 ReferenceResolution = new Vector2(1920f, 1080f);

        [Serializable]
        private struct Portrait
        {
            public ClassType ClassType;
            public Sprite Sprite;
        }

        [Tooltip("갇힌 동료 목록을 읽는다 (같은 Run 프리팹의 CompanionSpawner)")]
        [SerializeField] private CompanionSpawner _spawner;
        [Tooltip("직업별 초상화 (04.Art/UI/HUD/Portrait_*)")]
        [SerializeField] private Portrait[] _portraits;
        [Tooltip("초상화 테두리 (HUD_Frame_Ring). 동료 직업색으로 칠한다")]
        [SerializeField] private Sprite _frame;
        [SerializeField] private Sprite _portraitFrame;
        [Tooltip("방향 화살표 그림 (위가 앞). 비우면 석조 화살촉을 만들어 쓴다")]
        [SerializeField] private Sprite _arrow;
        [Tooltip("직업색을 찾지 못했을 때 테두리·화살표 색 (미니맵 감옥 아이콘과 같은 주황)")]
        [SerializeField] private Color _color = new Color(1f, 0.65f, 0.2f);

        [Header("크기·위치 (1920×1080 기준)")]
        [SerializeField] private float _iconSize = 64f;
        [SerializeField] private float _arrowSize = 30f;
        [Tooltip("동료 발밑에서 아이콘까지 높이 (m)")]
        [SerializeField] private float _headHeight = 2.4f;
        [Tooltip("화면 가장자리에서 이만큼 안쪽에 붙인다")]
        [SerializeField] private float _edgePadding = 80f;

        [Header("표시 조건")]
        [Tooltip("표시 거리(MarkerRevealDistance)를 읽는 맵 규칙. 비우면 거리와 상관없이 모두 표시한다")]
        [SerializeField] private Generation.MapRules _mapRules;

        private readonly Dictionary<Companion, Marker> _markers = new Dictionary<Companion, Marker>();
        private Canvas _canvas;
        private Camera _camera;
        private DungeonLayout _layout;
        private Marker _escapeMarker;

        private sealed class Marker
        {
            public RectTransform Root;
            public RectTransform Arrow;
        }

        private void Awake()
        {
            if (_spawner == null)
            {
                Debug.LogError($"[RescueMarkers] {name}: CompanionSpawner가 비어 있어 구출 표시를 하지 않습니다.", this);
                enabled = false;
                return;
            }

            if (_arrow == null)
            {
                _arrow = UI_StarShine.DrawSprite(64, ArrowPixel);
            }

            _canvas = CreateCanvas();
        }

        private void LateUpdate()
        {
            if (_camera == null)
            {
                _camera = Camera.main;
                if (_camera == null)
                {
                    return;
                }
            }

            Companion next = FindNextTarget();
            Vector3 player = Party.HasPlayer ? Party.Player.Object.transform.position : Vector3.zero;
            float revealSqr = _mapRules != null ? _mapRules.MarkerRevealDistance * _mapRules.MarkerRevealDistance : float.MaxValue;

            foreach (Companion companion in _spawner.Spawned)
            {
                if (companion == null)
                {
                    continue;
                }

                bool jailed = IsJailed(companion)
                    && (companion == next || (Party.HasPlayer && (companion.transform.position - player).sqrMagnitude <= revealSqr));
                if (!_markers.TryGetValue(companion, out Marker marker))
                {
                    if (!jailed)
                    {
                        continue;
                    }

                    marker = CreateMarker(companion);
                    _markers.Add(companion, marker);
                }

                if (marker.Root.gameObject.activeSelf != jailed)
                {
                    marker.Root.gameObject.SetActive(jailed);
                }

                if (jailed)
                {
                    Place(marker, companion.transform.position + Vector3.up * _headHeight);
                }
            }

            UpdateEscapeMarker(player, revealSqr);
        }

        // 탈출구: 가까이 오면 문 위에 "출구" 표시
        private void UpdateEscapeMarker(Vector3 player, float revealSqr)
        {
            Transform escape = _layout != null ? _layout.EscapePoint : null;
            bool show = escape != null && Party.HasPlayer && (escape.position - player).sqrMagnitude <= revealSqr;
            if (_escapeMarker == null)
            {
                if (!show)
                {
                    return;
                }

                _escapeMarker = CreateEscapeMarker();
            }

            if (_escapeMarker.Root.gameObject.activeSelf != show)
            {
                _escapeMarker.Root.gameObject.SetActive(show);
            }

            if (show)
            {
                Place(_escapeMarker, escape.position + Vector3.up * _headHeight);
            }
        }

        private Marker CreateEscapeMarker()
        {
            Color color = UIKit.Theme.Accent;
            RectTransform root = CreateImage("EscapeMarker", _canvas.transform, _frame, color, _iconSize);
            RectTransform back = CreateImage("Back", root, UIKit.Theme.Circle, new Color(0f, 0f, 0f, 0.75f), _iconSize * PortraitInset);
            back.SetAsFirstSibling();
            Text label = UIKit.CreateText("Label", root, "출구", Mathf.RoundToInt(_iconSize * 0.3f), color, FontStyle.Bold);
            label.rectTransform.sizeDelta = new Vector2(_iconSize, _iconSize);
            RectTransform arrow = CreateImage("Arrow", root, _arrow, color, _arrowSize);
            arrow.gameObject.SetActive(false);
            return new Marker { Root = root, Arrow = arrow };
        }

        private static bool IsJailed(Companion companion) =>
            companion.State == RescueState.Jailed && companion.gameObject.activeInHierarchy;

        // 갇힌 동료 중 시작 지점에 가장 가까운 동료 = 메인 길에서 먼저 나오는 감옥 (메인 길은 시작에서 한 방향으로 나아간다)
        private Companion FindNextTarget()
        {
            if (_layout == null)
            {
                _layout = FindFirstObjectByType<DungeonLayout>();   // 없을 때만 찾는다 (판마다 한 번)
            }

            Vector3 origin = _layout != null && _layout.IsReady ? _layout.StartPoint.position
                : Party.HasPlayer ? Party.Player.Object.transform.position : Vector3.zero;
            Companion best = null;
            float bestSqr = float.MaxValue;
            foreach (Companion companion in _spawner.Spawned)
            {
                if (companion == null || !IsJailed(companion))
                {
                    continue;
                }

                float sqr = (companion.transform.position - origin).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    best = companion;
                }
            }

            return best;
        }

        // 화면 안이면 머리 위에, 밖이면 화면 가장자리(안쪽 여백)에 붙이고 화살표로 방향을 가리킨다
        private void Place(Marker marker, Vector3 world)
        {
            Vector3 screen = _camera.WorldToScreenPoint(world);
            bool behind = screen.z < 0f;
            if (behind)
            {
                // 카메라 뒤는 투영이 뒤집히므로 화면 가운데를 기준으로 되돌린다
                screen.x = Screen.width - screen.x;
                screen.y = Screen.height - screen.y;
            }

            float padding = _edgePadding * _canvas.scaleFactor;
            var center = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            var halfArea = new Vector2(Mathf.Max(1f, center.x - padding), Mathf.Max(1f, center.y - padding));
            Vector2 offset = (Vector2)screen - center;
            bool onScreen = !behind && Mathf.Abs(offset.x) <= halfArea.x && Mathf.Abs(offset.y) <= halfArea.y;

            if (onScreen)
            {
                marker.Root.position = screen;
                if (marker.Arrow.gameObject.activeSelf)
                {
                    marker.Arrow.gameObject.SetActive(false);
                }

                return;
            }

            if (offset.sqrMagnitude < 1f)
            {
                offset = Vector2.down;
            }

            // 가운데에서 대상 쪽으로 뻗은 선이 안쪽 사각형 테두리와 만나는 점
            float scale = Mathf.Min(halfArea.x / Mathf.Max(Mathf.Abs(offset.x), 0.001f), halfArea.y / Mathf.Max(Mathf.Abs(offset.y), 0.001f));
            marker.Root.position = center + offset * scale;

            Vector2 direction = offset.normalized;
            marker.Arrow.anchoredPosition = direction * ((_iconSize + _arrowSize) * 0.5f - 8f);
            marker.Arrow.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg - 90f);
            if (!marker.Arrow.gameObject.activeSelf)
            {
                marker.Arrow.gameObject.SetActive(true);
            }
        }

        private Canvas CreateCanvas()
        {
            var canvasObject = new GameObject("RescueMarkerCanvas", typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false);
            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = CanvasSortingOrder;
            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = ReferenceResolution;
            scaler.matchWidthOrHeight = 0.5f;
            return canvas;
        }

        private Marker CreateMarker(Companion companion)
        {
            ClassType classType = companion.Class;
            Color color = ClassColor(companion);
            RectTransform root = UI_StarShine.CreateRect("RescueMarker_" + classType, _canvas.transform);
            root.sizeDelta = Vector2.one * _iconSize;
            float portraitSize = _iconSize * PortraitInset;
            RectTransform disc = CreateImage("PortraitDisc", root, UIKit.Theme.Circle, new Color(0.07f, 0.06f, 0.06f, 0.96f), portraitSize);
            disc.gameObject.AddComponent<Mask>();
            Sprite portrait = FindPortrait(classType);
            if (portrait != null)
            {
                CreateImage("Portrait", disc, portrait, Color.white, portraitSize);
            }

            var ringColor = Color.Lerp(new Color(0.61f, 0.58f, 0.55f), color, 0.3f);
            CreateImage("StoneRing", root, _portraitFrame != null ? _portraitFrame : _frame, ringColor, _iconSize);
            CreateImage("RingInlay", root, BoneCounter.RingInlay, Color.Lerp(new Color(0.23f, 0.19f, 0.20f), color, 0.35f), _iconSize);
            CreateImage("RingCrest", root, BoneCounter.RingCrest, Color.white, _iconSize);

            RectTransform arrow = CreateImage("Arrow", root, _arrow, Color.Lerp(new Color(0.74f, 0.70f, 0.67f), color, 0.45f), _arrowSize);
            arrow.gameObject.SetActive(false);
            return new Marker { Root = root, Arrow = arrow };
        }

        private static RectTransform CreateImage(string objectName, Transform parent, Sprite sprite, Color color, float size)
        {
            var imageObject = new GameObject(objectName, typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)imageObject.transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = new Vector2(size, size);
            Image image = imageObject.GetComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.preserveAspect = true;
            image.raycastTarget = false;
            return rect;
        }

        // 동료 뇌가 들고 있는 설정(GameConfig)에서 직업색을 읽는다. 갇힌 동안 뇌는 꺼져 있어도 설정은 있다
        private Color ClassColor(Companion companion)
        {
            if (companion.TryGetComponent(out CompanionBrain brain) && brain.Config != null && brain.Config.Companion != null
                && brain.Config.Companion.TryGetProfile(companion.Class, out CompanionClassProfile profile))
            {
                return new Color(profile.Tint.r, profile.Tint.g, profile.Tint.b, 1f);
            }

            return _color;
        }

        private Sprite FindPortrait(ClassType classType)
        {
            if (_portraits == null)
            {
                return null;
            }

            foreach (Portrait portrait in _portraits)
            {
                if (portrait.ClassType == classType)
                {
                    return portrait.Sprite;
                }
            }

            return null;
        }

        private static Color ArrowPixel(float x, float y)
        {
            float side = Mathf.Abs(x);
            float point = (0.88f - y) * 0.57f - side;
            float shoulder = (y + 0.88f) * 1.55f - side;
            float notch = y + 0.35f + side * 0.55f;
            float depth = Mathf.Min(point, Mathf.Min(shoulder, notch));
            float grain = Mathf.PerlinNoise(10f + x * 9f, 12f + y * 8f) * 0.09f;
            float face = x < 0f ? 0.68f : 0.39f;
            float bevel = Mathf.Clamp01((0.13f - depth) * 8f);
            float shade = Mathf.Lerp(face + grain, y > 0f ? 0.91f : 0.28f, bevel);
            return new Color(shade, shade * 0.97f, shade * 0.93f, Mathf.Clamp01(depth * 30f));
        }
    }
}
