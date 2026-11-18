using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 감옥에 붙잡힌 동료 표시 (JU19). 갇힌 동료 머리 위에 직업 초상화 아이콘을 띄우고,
    /// 화면 밖(뒤쪽 포함)이면 아이콘을 화면 가장자리에 붙이고 동료 쪽을 가리키는 화살표를 함께 띄운다. 구출(합류)되면 숨긴다.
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
        [Tooltip("방향 화살표 그림 (위가 앞). 비우면 삼각형을 만들어 쓴다")]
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

        private readonly Dictionary<Companion, Marker> _markers = new Dictionary<Companion, Marker>();
        private Canvas _canvas;
        private Camera _camera;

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
                _arrow = MakeTriangle();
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

            foreach (Companion companion in _spawner.Spawned)
            {
                if (companion == null)
                {
                    continue;
                }

                bool jailed = companion.State == RescueState.Jailed && companion.gameObject.activeInHierarchy;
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
            marker.Arrow.anchoredPosition = direction * (_iconSize + _arrowSize) * 0.5f;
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
            RectTransform root = CreateImage("RescueMarker_" + classType, _canvas.transform, _frame, color, _iconSize);
            Sprite portrait = FindPortrait(classType);
            if (portrait != null)
            {
                RectTransform face = CreateImage("Portrait", root, portrait, Color.white, _iconSize * PortraitInset);
                face.SetAsFirstSibling();
            }

            RectTransform arrow = CreateImage("Arrow", root, _arrow, color, _arrowSize);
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

        // 위를 가리키는 흰 삼각형
        private static Sprite MakeTriangle()
        {
            const int size = 32;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "RescueArrow", filterMode = FilterMode.Bilinear };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float halfWidth = (size - 1 - y) * 0.5f;
                for (int x = 0; x < size; x++)
                {
                    bool inside = Mathf.Abs(x - (size - 1) * 0.5f) <= halfWidth;
                    pixels[y * size + x] = inside ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        }
    }
}
