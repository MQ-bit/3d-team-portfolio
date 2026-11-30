using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 게임 전용 커서와 커서 게임 필 (JH48).
    /// - 상황별 커서: 적 위 = 공격, 감옥·벽 같은 상호작용 대상 위 = 상호작용, 동료 위 = 아군, 그 밖 = 기본.
    /// - 커서 아래 적은 발밑 고리로 강조한다. 좌클릭하면 커서가 살짝 눌렸다 돌아온다.
    /// - 조종 중인 캐릭터의 공격이 적중하면 커서에 적중 표시, 처치하면 더 큰 표시 (HitFeedbackHub.Hit).
    /// - 책과 일시정지 메뉴에서는 화살표 포인터를 쓴다.
    /// - 게임 중에는 OS 커서를 숨기고 창 밖으로 나가지 않게 가둔다. 플레이어가 없거나 판이 끝나면(직업 선택·결과 화면) 일반 커서로 돌린다.
    /// 씬을 고치지 않도록 게임을 시작할 때 스스로 하나 만든다. 커서 그림은 에셋 없이 코드로 그린다 (모양·색·시간은 연출 값).
    /// </summary>
    public class GameCursor : MonoBehaviour
    {
        // 지금 커서가 가리키는 적 (공격 커서·발밑 고리를 띄운 그 적). PlayerAim이 이 적을 조준한다
        private static Transform _hoveredEnemy;

        /// <summary>
        /// 커서가 적을 가리키고 있으면 그 적의 발 위치. 커서 표시와 실제 조준이 같은 대상을 보게 PlayerAim이 읽는다 (11/23).
        /// 게임 커서가 꺼져 있거나 적이 없으면 false.
        /// </summary>
        public static bool TryGetHoveredEnemy(out Vector3 feet)
        {
            bool valid = _hoveredEnemy != null && _hoveredEnemy.gameObject.activeInHierarchy;
            feet = valid ? _hoveredEnemy.position : default;
            return valid;
        }

        // 연출 값
        private const int TextureSize = 64;
        private const float CursorSize = 40f;
        private const float MenuCursorSize = 34f;
        // 화살표: 위를 향한 좌우 대칭 화살(날개 ±0.58, 꼬리 폭 0.28)을 28도 왼쪽으로 기울여 가운데에 맞춘 점들
        private static readonly Vector2 MenuTip = new(-0.538f, 0.854f);
        private static readonly Vector2[] MenuOutline =
        {
            MenuTip, new(0.538f, 0.067f), new(0.088f, -0.025f), new(0.459f, -0.723f),
            new(0.212f, -0.854f), new(-0.159f, -0.156f), new(-0.486f, -0.478f)
        };
        private const float MarkerSize = 34f;
        private const float KillMarkerSize = 52f;
        private const float PressScale = 0.78f;
        private const float PressRecoverSeconds = 0.12f;
        private const float HitMarkerSeconds = 0.15f;
        private const float KillMarkerSeconds = 0.32f;
        private const float HighlightSize = 1.8f;
        private const float HighlightHeight = 0.05f;
        private const float RayDistance = 200f;

        private static readonly Color DefaultColor = new Color(0.95f, 0.92f, 0.85f);
        private static readonly Color AttackColor = new Color(1f, 0.35f, 0.3f);
        private static readonly Color AllyColor = new Color(0.45f, 0.95f, 0.55f);
        private static readonly Color InteractColor = new Color(1f, 0.82f, 0.35f);
        private static readonly Color KillColor = new Color(1f, 0.3f, 0.25f);

        private enum CursorKind
        {
            Default = 0,
            Attack = 1,
            Ally = 2,
            Interact = 3,
        }

        // 커서가 고르는 대상: 적·파티·부서지는 소품·상호작용. 런타임에 만들어지는 오브젝트라 인스펙터 값 대신 공용 마스크를 쓴다
        private static int HoverMask => GameLayers.TargetMask | GameLayers.InteractableMask;

        // shortcut: 커서 아래 겹친 콜라이더가 이보다 많으면 먼 것은 놓친다. 커서 한 점 아래라 16이면 충분하다
        private readonly RaycastHit[] _hits = new RaycastHit[16];

        private RectTransform _cursor;
        private Image _cursorImage;
        private Image _markerImage;
        private Transform _highlight;
        private SpriteRenderer _highlightRenderer;
        private Sprite _defaultSprite;
        private Sprite _attackSprite;
        private Sprite _allySprite;
        private Sprite _interactSprite;
        private Sprite _markerSprite;
        private Sprite _menuSprite;

        private GameFlow _flow;
        private bool _active;
        private bool _menuMode;
        private float _pressTime = float.NegativeInfinity;
        private float _markerTime = float.NegativeInfinity;
        private float _markerSeconds;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (FindFirstObjectByType<GameCursor>() != null)
                return;

            var go = new GameObject("GameCursor");
            DontDestroyOnLoad(go);
            go.AddComponent<GameCursor>();
        }

        private void Awake()
        {
            _defaultSprite = MakeSprite(RingWithDot);
            _attackSprite = MakeSprite(Crosshair);
            _allySprite = MakeSprite(Ring);
            _interactSprite = MakeSprite(Diamond);
            _markerSprite = MakeSprite(HitMarker);
            _menuSprite = UI_StarShine.DrawSprite(TextureSize, MenuPointerPixel);
            BuildCanvas();
            BuildHighlight();
            FindFlow();
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            HitFeedbackHub.Hit += OnHit;
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            HitFeedbackHub.Hit -= OnHit;
            SetActive(false);
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            FindFlow();
        }

        // 판의 상태(결과 화면)를 알기 위해 씬이 바뀔 때 한 번만 찾는다
        private void FindFlow()
        {
            _flow = FindFirstObjectByType<GameFlow>();
        }

        private void LateUpdate()
        {
            SetActive(IsGameplay());
            if (!_active)
                return;

            SetMenuMode(TimeControl.IsPaused || Time.timeScale <= 0f);
            Mouse mouse = Mouse.current;
            if (mouse == null)
                return;

            Vector2 screen = mouse.position.ReadValue();
            _cursor.position = screen;
            if (mouse.leftButton.wasPressedThisFrame)
                _pressTime = Time.unscaledTime;

            if (!_menuMode)
            {
                UpdateHover(screen);
                UpdateMarker();
            }

            UpdatePress();
        }

        private void SetMenuMode(bool menuMode)
        {
            if (_menuMode == menuMode)
            {
                return;
            }

            _menuMode = menuMode;
            _pressTime = float.NegativeInfinity;
            _cursor.pivot = menuMode ? (MenuTip + Vector2.one) * 0.5f : Vector2.one * 0.5f;
            _cursor.sizeDelta = Vector2.one * (menuMode ? MenuCursorSize : CursorSize);
            if (menuMode)
            {
                _cursorImage.sprite = _menuSprite;
                _cursorImage.color = Color.white;
                _hoveredEnemy = null;
                _highlight.gameObject.SetActive(false);
                _markerTime = float.NegativeInfinity;
                _markerImage.enabled = false;
            }
        }

        // 조종 중인 캐릭터가 살아 있고 판이 끝나지 않았을 때만 게임 커서를 쓴다 (직업 선택·결과 화면은 일반 커서)
        private bool IsGameplay()
        {
            GameObject player = PartyControl.Controlled;
            if (player == null)
                return false;

            if (player.TryGetComponent(out IDamageable body) && !body.IsAlive)
                return false;

            return _flow == null || _flow.State == RunState.Starting || _flow.State == RunState.Playing;
        }

        private void SetActive(bool active)
        {
            if (_active == active)
                return;

            _active = active;
            if (_cursor != null)
                _cursor.gameObject.SetActive(active);
            if (_highlight != null && !active)
                _highlight.gameObject.SetActive(false);
            if (!active)
                _hoveredEnemy = null;

            Cursor.visible = !active;
            Cursor.lockState = active ? CursorLockMode.Confined : CursorLockMode.None;
        }

        // ---------------------------------------------------------------- 상황별 커서·강조

        private void UpdateHover(Vector2 screen)
        {
            Camera camera = Camera.main;
            CursorKind kind = CursorKind.Default;
            Transform enemy = null;
            if (camera != null)
                kind = Pick(camera.ScreenPointToRay(screen), out enemy);

            switch (kind)
            {
                case CursorKind.Attack:
                    _cursorImage.sprite = _attackSprite;
                    _cursorImage.color = AttackColor;
                    break;
                case CursorKind.Ally:
                    _cursorImage.sprite = _allySprite;
                    _cursorImage.color = AllyColor;
                    break;
                case CursorKind.Interact:
                    _cursorImage.sprite = _interactSprite;
                    _cursorImage.color = InteractColor;
                    break;
                default:
                    _cursorImage.sprite = _defaultSprite;
                    _cursorImage.color = DefaultColor;
                    break;
            }

            _hoveredEnemy = enemy;
            bool highlight = enemy != null;
            _highlight.gameObject.SetActive(highlight);
            if (highlight)
                _highlight.position = enemy.position + Vector3.up * HighlightHeight;
        }

        // 커서 아래에서 적 > 상호작용 > 동료 순으로 고른다. 같은 종류면 가까운 것
        private CursorKind Pick(Ray ray, out Transform enemy)
        {
            enemy = null;
            GameObject player = PartyControl.Controlled;
            int count = Physics.RaycastNonAlloc(ray, _hits, RayDistance, HoverMask, QueryTriggerInteraction.Collide);
            float enemyDistance = float.MaxValue;
            float interactDistance = float.MaxValue;
            float allyDistance = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _hits[i];
                Collider collider = hit.collider;
                if (collider == null)
                    continue;

                IDamageable damageable = collider.GetComponentInParent<IDamageable>();
                if (damageable != null && damageable.IsAlive && damageable.Kind == TargetKind.Character)
                {
                    var component = damageable as Component;
                    if (damageable.Team == Team.Enemy && hit.distance < enemyDistance)
                    {
                        enemyDistance = hit.distance;
                        enemy = component != null ? component.transform : collider.transform;
                        continue;
                    }

                    if (damageable.Team == Team.Player && component != null && component.gameObject != player)
                    {
                        allyDistance = Mathf.Min(allyDistance, hit.distance);
                        continue;
                    }
                }

                IInteractable interactable = collider.GetComponentInParent<IInteractable>();
                if (interactable != null && player != null && interactable.CanInteract(player))
                    interactDistance = Mathf.Min(interactDistance, hit.distance);
            }

            if (enemy != null)
                return CursorKind.Attack;
            if (interactDistance < float.MaxValue)
                return CursorKind.Interact;
            return allyDistance < float.MaxValue ? CursorKind.Ally : CursorKind.Default;
        }

        // ---------------------------------------------------------------- 누르기·적중 표시

        private void UpdatePress()
        {
            float t = Mathf.Clamp01((Time.unscaledTime - _pressTime) / PressRecoverSeconds);
            _cursor.localScale = Vector3.one * Mathf.Lerp(PressScale, 1f, t);
        }

        private void OnHit(HitReport report)
        {
            if (!_active || _menuMode || TimeControl.IsPaused || report.Info.Attacker == null || report.Info.Attacker != PartyControl.Controlled)
                return;

            bool killed = report.Result.IsKilled;
            _markerTime = Time.unscaledTime;
            _markerSeconds = killed ? KillMarkerSeconds : HitMarkerSeconds;
            float size = killed ? KillMarkerSize : MarkerSize;
            _markerImage.rectTransform.sizeDelta = new Vector2(size, size);
            _markerImage.color = killed ? KillColor : Color.white;
        }

        private void UpdateMarker()
        {
            float t = (Time.unscaledTime - _markerTime) / Mathf.Max(_markerSeconds, 0.01f);
            bool visible = t < 1f;
            _markerImage.enabled = visible;
            if (!visible)
                return;

            Color color = _markerImage.color;
            color.a = 1f - t;
            _markerImage.color = color;
        }

        // ---------------------------------------------------------------- 만들기

        private void BuildCanvas()
        {
            var canvasGo = new GameObject("CursorCanvas", typeof(Canvas), typeof(CanvasScaler));
            canvasGo.transform.SetParent(transform, false);
            Canvas canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue;

            _cursorImage = CreateImage("Cursor", canvasGo.transform, CursorSize);
            _cursor = _cursorImage.rectTransform;
            _markerImage = CreateImage("HitMarker", _cursor, MarkerSize);
            _markerImage.sprite = _markerSprite;
            _markerImage.enabled = false;
            _cursor.gameObject.SetActive(false);
        }

        private static Image CreateImage(string name, Transform parent, float size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            Image image = go.GetComponent<Image>();
            image.raycastTarget = false;
            image.rectTransform.sizeDelta = new Vector2(size, size);
            return image;
        }

        private void BuildHighlight()
        {
            var go = new GameObject("EnemyHighlight");
            go.transform.SetParent(transform, false);
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = Vector3.one * HighlightSize;
            _highlightRenderer = go.AddComponent<SpriteRenderer>();
            _highlightRenderer.sprite = MakeSprite(Ring);
            _highlightRenderer.color = new Color(AttackColor.r, AttackColor.g, AttackColor.b, 0.85f);
            _highlight = go.transform;
            go.SetActive(false);
        }

        // 가운데가 (0,0), 가장자리가 반지름 1인 좌표에서 알파(0~1)를 돌려주는 모양 함수로 스프라이트를 만든다
        private static Sprite MakeSprite(System.Func<float, float, float> shape)
        {
            var texture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };

            var pixels = new Color32[TextureSize * TextureSize];
            for (int y = 0; y < TextureSize; y++)
            {
                for (int x = 0; x < TextureSize; x++)
                {
                    float u = (x + 0.5f) / TextureSize * 2f - 1f;
                    float v = (y + 0.5f) / TextureSize * 2f - 1f;
                    byte a = (byte)(Mathf.Clamp01(shape(u, v)) * 255f);
                    pixels[y * TextureSize + x] = new Color32(255, 255, 255, a);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, TextureSize, TextureSize), new Vector2(0.5f, 0.5f), TextureSize);
        }

        // 두께 width인 선(중심 거리 d가 0)의 부드러운 알파
        private static float Line(float d, float width)
        {
            return Mathf.Clamp01((width - Mathf.Abs(d)) * TextureSize * 0.5f);
        }

        private static float Ring(float u, float v)
        {
            return Line(Mathf.Sqrt(u * u + v * v) - 0.8f, 0.09f);
        }

        private static float RingWithDot(float u, float v)
        {
            float r = Mathf.Sqrt(u * u + v * v);
            return Mathf.Max(Line(r - 0.55f, 0.08f), Line(r, 0.14f));
        }

        private static float Crosshair(float u, float v)
        {
            float r = Mathf.Sqrt(u * u + v * v);
            float ring = Line(r - 0.62f, 0.08f);
            float ticks = 0f;
            if (Mathf.Abs(u) < 0.07f && Mathf.Abs(v) > 0.4f && Mathf.Abs(v) < 0.95f)
                ticks = 1f;
            if (Mathf.Abs(v) < 0.07f && Mathf.Abs(u) > 0.4f && Mathf.Abs(u) < 0.95f)
                ticks = 1f;
            return Mathf.Max(ring, Mathf.Max(ticks, Line(r, 0.1f)));
        }

        private static float Diamond(float u, float v)
        {
            return Mathf.Max(Line(Mathf.Abs(u) + Mathf.Abs(v) - 0.75f, 0.09f), Line(Mathf.Sqrt(u * u + v * v), 0.12f));
        }

        private static Color MenuPointerPixel(float u, float v)
        {
            Vector2 point = new(u, v);
            bool inside = false;
            float edgeDistance = float.PositiveInfinity;
            Vector2 start = MenuOutline[MenuOutline.Length - 1];
            foreach (Vector2 end in MenuOutline)
            {
                Vector2 edge = end - start;
                float along = Mathf.Clamp01(Vector2.Dot(point - start, edge) / edge.sqrMagnitude);
                edgeDistance = Mathf.Min(edgeDistance, (point - (start + edge * along)).magnitude);
                if ((start.y > v) != (end.y > v) && u < start.x + (v - start.y) * edge.x / edge.y)
                {
                    inside = !inside;
                }

                start = end;
            }

            float signedDepth = inside ? edgeDistance : -edgeDistance;
            float bevel = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.055f, 0.12f, signedDepth));
            float shine = Mathf.Clamp01(0.55f + v * 0.38f - u * 0.28f);
            var metal = Color.Lerp(new Color(0.51f, 0.44f, 0.35f), new Color(0.91f, 0.85f, 0.72f), shine);
            var pixel = Color.Lerp(new Color(0.12f, 0.105f, 0.09f), metal, bevel);
            pixel.a = Mathf.Clamp01((signedDepth + 0.025f) * TextureSize * 0.5f);
            return pixel;
        }

        // 가운데를 비운 대각선 네 개
        private static float HitMarker(float u, float v)
        {
            float r = Mathf.Sqrt(u * u + v * v);
            if (r < 0.35f || r > 0.95f)
                return 0f;

            return Mathf.Max(Line((u - v) * 0.7071f, 0.07f), Line((u + v) * 0.7071f, 0.07f));
        }
    }
}
