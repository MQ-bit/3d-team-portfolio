using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 감옥에 붙잡힌 동료의 구출 요청과 탈출구 표시 (JU19).
    /// 11/26: 갇힌 동료 초상화 아이콘(늘 떠 있던 다음 구출 대상 표시)을 없앴다. 길 안내는 길잡이 빛(Wayfinder)이 맡고,
    /// 대신 플레이어가 MapRules.RescueCallDistance 안에 오면 갇힌 동료가 감옥 쪽에서 말풍선으로 "여기야, 구해 줘"를 외친다.
    /// 말은 직업 성격에 맞춘 대사(_callLines)를 돌아가며 RescueCallInterval마다 하고, 말풍선은 직업색 테두리 + 초상화이며
    /// 감옥이 화면 밖이면 그쪽 화면 가장자리에 붙어 화살표로 방향을 가리킨다 (SpeechBubbles 말하는 대상 모양, 그리기는 SpeechBubbleView).
    /// 탈출구는 예전처럼 플레이어가 MarkerRevealDistance 안으로 다가가면 금색 "출구" 표시가 뜬다 (화면 밖이면 가장자리 + 화살표).
    /// 동료 목록은 CompanionSpawner가 만든 것을 직접 돈다. HUD 프리팹을 고치지 않도록 화면 덮개 캔버스를 스스로 만든다
    /// (HUD보다 아래에 그린다).
    /// </summary>
    public sealed class RescueMarkers : MonoBehaviour
    {
        // 연출 값
        private const int CanvasSortingOrder = -10;
        private const float PortraitInset = 0.78f;
        private static readonly Vector2 ReferenceResolution = new Vector2(1920f, 1080f);

        // 연출 값: 구출 요청 말풍선이 떠 있는 시간 (초, 실제 시간)
        private const float CallBubbleSeconds = 2.6f;

        [Serializable]
        private struct Portrait
        {
            public ClassType ClassType;
            public Sprite Sprite;
        }

        [Serializable]
        private struct CallLines
        {
            public ClassType ClassType;
            public string[] Lines;
        }

        private sealed class Caller
        {
            public float NextAt;
            public int LastLine = -1;
            public bool InRange;
        }

        [Tooltip("갇힌 동료 목록을 읽는다 (같은 Run 프리팹의 CompanionSpawner)")]
        [SerializeField] private CompanionSpawner _spawner;
        [Tooltip("직업별 초상화 (04.Art/UI/HUD/Portrait_*)")]
        [SerializeField] private Portrait[] _portraits;
        [Tooltip("초상화 테두리 (HUD_Frame_Ring). 동료 직업색으로 칠한다")]
        [SerializeField] private Sprite _frame;
        [Tooltip("방향 화살표 그림 (위가 앞). 비우면 삼각형을 만들어 쓴다")]
        [SerializeField] private Sprite _arrow;
        [Tooltip("갇힌 동료가 구출을 부르는 대사 (직업 성격대로: 광전사 거칠고 호기롭게, 쌍석궁 가볍고 재빠르게, 메이지 차분하게)")]
        [SerializeField]
        private CallLines[] _callLines =
        {
            new CallLines
            {
                ClassType = ClassType.Berserker,
                Lines = new[] { "어이! 여기다, 이쪽!", "이 창살만 아니었어도 다 부쉈다!", "꺼내 줘! 같이 부숴 주마!", "여기 갇혔다! 빨리 와라!" },
            },
            new CallLines
            {
                ClassType = ClassType.Crossbow,
                Lines = new[] { "쉿, 여기야 여기!", "이쪽이야! 꺼내 주면 은혜는 갚을게!", "여기 갇혔어! 석궁만 있었어도…", "어이, 이쪽 좀 봐!" },
            },
            new CallLines
            {
                ClassType = ClassType.Mage,
                Lines = new[] { "이쪽이야… 봉인 때문에 못 나가.", "사슬만 풀어 주면 함께 싸울게.", "마력이 막혔어… 도와줘!", "여기야, 목소리 나는 쪽으로!" },
            },
        };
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

        private readonly Dictionary<Companion, Caller> _callers = new Dictionary<Companion, Caller>();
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

            if (_layout == null)
            {
                _layout = FindFirstObjectByType<DungeonLayout>();   // 없을 때만 찾는다 (판마다 한 번)
            }

            Vector3 player = Party.HasPlayer ? Party.Player.Object.transform.position : Vector3.zero;
            float revealSqr = _mapRules != null ? _mapRules.MarkerRevealDistance * _mapRules.MarkerRevealDistance : float.MaxValue;
            UpdateCalls(player);
            UpdateEscapeMarker(player, revealSqr);
        }

        // 거리 안의 갇힌 동료가 감옥 쪽에서 구출을 부른다. 처음 들어오면 바로, 그 뒤로는 간격마다 다른 대사로
        private void UpdateCalls(Vector3 player)
        {
            float distance = _mapRules != null ? _mapRules.RescueCallDistance : 24f;
            float interval = _mapRules != null ? _mapRules.RescueCallInterval : 6f;
            float now = Time.unscaledTime;
            foreach (Companion companion in _spawner.Spawned)
            {
                if (companion == null)
                {
                    continue;
                }

                if (!_callers.TryGetValue(companion, out Caller caller))
                {
                    caller = new Caller();
                    _callers.Add(companion, caller);
                }

                bool inRange = Party.HasPlayer && IsJailed(companion)
                    && (companion.transform.position - player).sqrMagnitude <= distance * distance;
                if (!inRange)
                {
                    if (caller.InRange)
                    {
                        caller.InRange = false;
                        SpeechBubbles.ClearStyle(companion.transform);
                    }

                    continue;
                }

                if (!caller.InRange)
                {
                    caller.InRange = true;
                    caller.NextAt = now;
                }

                if (now < caller.NextAt)
                {
                    continue;
                }

                caller.NextAt = now + interval;
                string line = PickLine(companion.Class, caller);
                if (string.IsNullOrEmpty(line))
                {
                    continue;
                }

                // 말하기 직전마다 모양을 다시 정한다 (판을 다시 시작하면 SpeechBubbles.Clear가 지운다)
                SpeechBubbles.SetStyle(companion.transform, new SpeechBubbles.SpeakerStyle
                {
                    Tint = ClassColor(companion),
                    Portrait = FindPortrait(companion.Class),
                    PinToEdge = true,
                    Seconds = CallBubbleSeconds,
                });
                SpeechBubbles.Say(companion.transform, line, SpeechKind.Alert);
            }
        }

        // 그 직업 대사 중 방금 한 말이 아닌 것을 무작위로
        private string PickLine(ClassType classType, Caller caller)
        {
            if (_callLines == null)
            {
                return null;
            }

            foreach (CallLines entry in _callLines)
            {
                if (entry.ClassType != classType || entry.Lines == null || entry.Lines.Length == 0)
                {
                    continue;
                }

                int count = entry.Lines.Length;
                int pick = UnityEngine.Random.Range(0, count);
                if (count > 1 && pick == caller.LastLine)
                {
                    pick = (pick + 1 + UnityEngine.Random.Range(0, count - 1)) % count;
                }

                caller.LastLine = pick;
                return entry.Lines[pick];
            }

            return null;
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
