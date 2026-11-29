using System.Collections.Generic;
using BoneBreaker.Generation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// HUD 미니맵. 절차 생성 맵(DungeonGenerator.Plan)의 타일 격자를 텍스처로 그리고, 플레이어가 가 본 곳만 밝힌다.
    /// 북쪽이 위(카메라와 같은 방향)이고, 플레이어를 가운데 두고 따라 움직인다.
    /// 아이콘: 플레이어(화살표)·동료·밝혀진 곳의 적·감옥(갇힌 동료가 있을 때)·탈출구·닫힌 철창.
    /// 11/29: 탈출구는 가 보지 않았어도 늘 보인다 (깜빡임, 전체 지도에는 "탈출구" 글자, 미니맵 밖이면 테두리에 방향 화살표).
    /// 대상은 이미 관리 중인 목록(Party, CombatRegistry, DungeonLayout)에서 읽는다 (물리 쿼리 없음).
    /// HUD의 MiniMap 칸에 붙이고, 지도 이미지(RawImage)와 아이콘을 올릴 칸(마스크)을 연결한다.
    /// 생성 맵이 없는 씬(고정 맵 등)에서는 지도 이미지를 끈다.
    /// 11/28 (송재현) 전체 지도: 미니맵을 클릭하면 화면 가운데에 맵 전체를 크게 띄운다 (같은 텍스처·같은 아이콘 규칙, 가 본 곳만 밝다).
    /// 캐릭터 책처럼 열려 있는 동안 게임을 멈추고(TimeControl, 멈춘 동안 조작 입력이 비워진다) 아무 곳이나 클릭하거나 Esc를 누르면 닫는다.
    /// </summary>
    public sealed class MinimapView : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
    {
        // 전체 지도 연출 값: 캔버스 정렬(HUD 위·결과 화면 아래), 지도가 차지할 최대 크기(기준 해상도 px), 판 여백, 아이콘 배율
        private const int FullMapSortingOrder = 90;
        private static readonly Vector2 FullMapMaxSize = new Vector2(1500f, 820f);
        private const float FullMapPadding = 36f;
        private const float FullMapIconScale = 1.3f;

        // 텍스처 둘레에 비워 두는 타일 수. 보기 영역이 맵 밖으로 나가면 텍스처 가장자리 픽셀이 늘어나 보이므로(Clamp),
        // 가장자리를 항상 투명하게 둬서 맵이 없는 곳이 칠해지지 않게 한다
        private const int MarginTiles = 1;

        // 아이콘 둘레 어두운 테두리 (연출 값). 밝은 바닥·벽선 위에서도 아이콘이 묻히지 않게 한다
        private static readonly Color IconOutlineColor = new Color(0.05f, 0.04f, 0.03f, 0.9f);
        private static readonly Vector2 IconOutlineDistance = new Vector2(1.5f, 1.5f);

        [Tooltip("색·크기·보기 거리 (06.ScriptableObjects/Dungeon/MinimapData)")]
        [SerializeField] private MinimapData _data;
        [Tooltip("지도를 그릴 RawImage (HUD MiniMap/Mask/MapImage)")]
        [SerializeField] private RawImage _mapImage;
        [Tooltip("아이콘을 올릴 칸. 지도 이미지와 같은 크기·가운데여야 한다 (HUD MiniMap/Mask)")]
        [SerializeField] private RectTransform _iconLayer;

        [SerializeField] private Image _stoneBacking;
        private static Sprite _stoneSprite;

        // 미니맵 칸과 전체 지도는 같은 텍스처를 보여 주고, 아이콘은 각자 칸에 따로 놓는다
        private sealed class IconSet
        {
            public RawImage Image;
            public RectTransform Layer;
            public readonly List<Image> Icons = new List<Image>();
            public int Count;
            public Rect Uv;
            public float Scale = 1f;
            public Text EscapeLabel;
        }

        // 탈출구 표시 연출 값 (11/29)
        private const string EscapeLabelText = "탈출구";
        private const float EscapePulseSpeed = 4f;     // 커졌다 작아지는 빠르기 (rad/초, 실제 시간: 전체 지도는 게임이 멈춘 채 열린다)
        private const float EscapePulseDepth = 0.3f;   // 가장 클 때 +30%
        private const float EscapeEdgeInset = 0.08f;   // 미니맵 밖이면 칸 테두리에서 이만큼(칸 크기 비율) 안쪽에 화살표
        private const float EscapeArrowScale = 0.9f;
        private const float EscapeLabelGap = 14f;      // 아이콘 위 글자까지 (px)

        // 미니맵 아래 "[M] 자세히 보기" 안내 (연출 값)
        private const int OpenHintFontSize = 18;
        private const float OpenHintGap = 4f;
        private const string OpenHintKeyColor = "#FFC23D";

        /// <summary>전체 지도가 열려 있는지 (지도 안내 튜토리얼이 "해 봤다"로 본다).</summary>
        public static bool IsFullMapOpen { get; private set; }

        private readonly IconSet _mini = new IconSet();
        private readonly IconSet _full = new IconSet();
        private GameObject _fullMap;
        private bool _fullOpen;
        private readonly List<GimmickWall> _gates = new List<GimmickWall>();
        private DungeonGenerator _generator;
        private MapPlan _plan;
        private Texture2D _texture;
        private Color32[] _tilePixels;
        private bool[,] _revealed;
        private float _tileSize;
        private int _maxLevel;
        private Sprite _circle;
        private Sprite _arrow;

        private void Start()
        {
            if (_data == null || _mapImage == null || _iconLayer == null)
            {
                Debug.LogError($"[MinimapView] {name}: MinimapData·지도 이미지·아이콘 칸이 모두 연결되어야 합니다.", this);
                enabled = false;
                return;
            }

            _mini.Image = _mapImage;
            _mini.Layer = _iconLayer;
            // 미니맵을 클릭받는다 (클릭은 부모인 이 오브젝트의 OnPointerClick으로 올라온다)
            _mapImage.raycastTarget = true;
            UIKit.EnsureEventSystem();

            if (_stoneBacking != null)
            {
                if (_stoneSprite == null)
                {
                    _stoneSprite = UI_StarShine.DrawSprite(256, StonePixel);
                }

                _stoneBacking.sprite = _stoneSprite;
            }

            BuildOpenHint();

            // 씬에 하나뿐인 생성기를 시작할 때 한 번만 찾는다. 다시 만들면 Generated로 알림을 받는다
            _generator = FindFirstObjectByType<DungeonGenerator>();
            if (_generator != null)
            {
                _generator.Generated += OnGenerated;
            }

            Build();
        }

        // 11/29 (송재현): 미니맵 바로 아래에 "[M] 자세히 보기" 안내를 늘 띄운다 (키는 튜토리얼 키 강조와 같은 호박색)
        private void BuildOpenHint()
        {
            UIThemeData theme = UIKit.Theme;
            Text hint = UIKit.CreateText("OpenHint", transform, $"<color={OpenHintKeyColor}><b>[M]</b></color> 자세히 보기", OpenHintFontSize, theme.Text);
            hint.supportRichText = true;
            hint.raycastTarget = false;
            hint.alignment = TextAnchor.UpperCenter;
            hint.horizontalOverflow = HorizontalWrapMode.Overflow;
            hint.gameObject.AddComponent<Outline>().effectColor = IconOutlineColor;
            RectTransform rect = hint.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -OpenHintGap);
            rect.sizeDelta = new Vector2(240f, OpenHintFontSize + 8f);
        }

        private static Color StonePixel(float x, float y)
        {
            float depth = 1f - Mathf.Max(Mathf.Abs(x), Mathf.Abs(y));
            float bevel = Mathf.Clamp01((0.065f - depth) * 22f);
            float grain = UIKit.StoneGrain(x, y);
            float face = Mathf.Lerp(0.31f, 0.80f, grain);
            float shade = Mathf.Lerp(face, y >= 0f ? 0.90f : 0.29f, bevel);
            return new Color(shade, shade * 0.97f, shade * 0.95f);
        }

        private void OnDisable()
        {
            UIPointerBlock.Exit(this);
            CloseFullMap();
        }

        private void OnDestroy()
        {
            if (_fullMap != null)
            {
                Destroy(_fullMap);
            }

            if (_generator != null)
            {
                _generator.Generated -= OnGenerated;
            }

            if (_texture != null)
            {
                Destroy(_texture);
            }

            foreach (Sprite made in new[] { _circle, _arrow })
            {
                if (made != null)
                {
                    Destroy(made.texture);
                    Destroy(made);
                }
            }
        }

        private void OnGenerated(DungeonGenerator generator) => Build();

        private void Build()
        {
            _plan = _generator != null ? _generator.Plan : null;
            _mapImage.enabled = _plan != null;
            if (_plan == null)
            {
                return;
            }

            _tileSize = _generator.Rules.TileSize;
            _maxLevel = Mathf.Max(1, _generator.Rules.MaxLevel);
            int ppt = _data.PixelsPerTile;
            if (_texture != null)
            {
                Destroy(_texture);
            }

            _texture = new Texture2D((_plan.TilesX + MarginTiles * 2) * ppt, (_plan.TilesY + MarginTiles * 2) * ppt, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                name = "MinimapTexture"
            };
            _texture.SetPixels32(new Color32[_texture.width * _texture.height]);
            _texture.Apply(false);
            _tilePixels = new Color32[ppt * ppt];
            _revealed = new bool[_plan.TilesX, _plan.TilesY];
            _mapImage.texture = _texture;
            _mapImage.color = Color.white;
            if (_fullMap != null)
            {
                // 맵을 다시 만들면 크기가 바뀌므로 다음에 열 때 새로 짠다
                CloseFullMap();
                Destroy(_fullMap);
                _fullMap = null;
            }

            _gates.Clear();
            foreach (Transform point in _generator.Layout.BlockedWallPoints)
            {
                GimmickWall gate = point != null ? point.GetComponentInChildren<GimmickWall>() : null;
                if (gate != null)
                {
                    _gates.Add(gate);
                }
            }
        }

        private void LateUpdate()
        {
            if (_plan == null || !Party.HasPlayer || Party.Player.Object == null)
            {
                return;
            }

            Transform player = Party.Player.Object.transform;
            Vector3 local = _generator.transform.InverseTransformPoint(player.position);
            Reveal(local);
            UpdateView(local);
            DrawIcons(player, _mini);
            if (_fullOpen)
            {
                DrawIcons(player, _full);
            }
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            bool mPressed = keyboard != null && keyboard.mKey.wasPressedThisFrame;
            if (!_fullOpen)
            {
                // 11/29 (송재현): M키로도 전체 지도를 연다 (다른 창이 게임을 멈춘 동안에는 OpenFullMap이 무시한다)
                if (mPressed)
                {
                    OpenFullMap();
                }

                return;
            }

            // 결과 화면 등 다른 곳이 시간을 멈춘 채 남지 않게, 조종 영웅이 사라지면 닫는다. M키를 다시 눌러도 닫는다
            if ((keyboard != null && keyboard.escapeKey.wasPressedThisFrame) || mPressed || !Party.HasPlayer || Party.Player.Object == null)
            {
                CloseFullMap();
            }
        }

        // ── 전체 지도 ──

        // 미니맵 위에서는 좌·우클릭이 공격으로 나가지 않는다 (눌러서 전체 지도를 열 때 평타가 나가지 않게)
        public void OnPointerEnter(PointerEventData eventData) => UIPointerBlock.Enter(this);

        public void OnPointerExit(PointerEventData eventData) => UIPointerBlock.Exit(this);

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left)
            {
                OpenFullMap();
            }
        }

        private void OpenFullMap()
        {
            // 결과 화면·레벨업 카드처럼 이미 멈춘 동안에는 열지 않는다
            // 11/29: 던전 시작 카메라 연출 중에도 열지 않는다 (DungeonIntroCamera)
            if (_fullOpen || _plan == null || _texture == null || TimeControl.IsPaused || Time.timeScale <= 0f || !Party.HasPlayer || DungeonIntroCamera.IsPlaying)
            {
                return;
            }

            if (_fullMap == null)
            {
                BuildFullMap();
            }

            _fullOpen = true;
            IsFullMapOpen = true;
            _fullMap.SetActive(true);
            TimeControl.Set(this, 0f);
            DrawIcons(Party.Player.Object.transform, _full);
        }

        private void CloseFullMap()
        {
            if (!_fullOpen)
            {
                return;
            }

            _fullOpen = false;
            IsFullMapOpen = false;
            if (_fullMap != null)
            {
                _fullMap.SetActive(false);
            }

            TimeControl.Release(this);
        }

        // 어두운 막 + 돌 판 + 맵 전체(같은 텍스처) + 아이콘 칸 + 제목·닫기 안내. 맵 비율에 맞춰 판 크기를 정한다
        private void BuildFullMap()
        {
            UIThemeData theme = UIKit.Theme;
            // 미니맵 칸이 아니라 HUD 맨 위 캔버스 아래에 둬야 화면을 꽉 채운다
            Canvas hud = GetComponentInParent<Canvas>();
            Transform parent = hud != null ? hud.rootCanvas.transform : transform;
            Canvas canvas = UIKit.CreateCanvas("FullMapCanvas", parent, FullMapSortingOrder, out CanvasGroup group);
            if (!canvas.isRootCanvas)
            {
                // HUD 캔버스 안에 만들어지므로 화면을 꽉 채우고 정렬 순서는 따로 갖는다
                canvas.overrideSorting = true;
                canvas.sortingOrder = FullMapSortingOrder;
                UIKit.Stretch((RectTransform)canvas.transform);
            }

            _fullMap = canvas.gameObject;
            Transform root = group.transform;

            // 아무 곳이나 클릭하면 닫는다 (지도 위 포함)
            Image dim = UIKit.CreateImage("Dim", root, null, theme.Dim);
            dim.raycastTarget = true;
            UIKit.Stretch(dim.rectTransform);
            Button close = dim.gameObject.AddComponent<Button>();
            close.transition = Selectable.Transition.None;
            close.onClick.AddListener(CloseFullMap);

            float aspect = (float)_texture.width / _texture.height;
            Vector2 mapSize = FullMapMaxSize;
            if (mapSize.x / mapSize.y > aspect)
            {
                mapSize.x = mapSize.y * aspect;
            }
            else
            {
                mapSize.y = mapSize.x / aspect;
            }

            RectTransform box = UIKit.CreateFramedPanel("Frame", root, new Vector2(0f, -20f), mapSize + Vector2.one * FullMapPadding * 2f).rectTransform;

            RawImage map = new GameObject("Map", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            map.transform.SetParent(box, false);
            map.texture = _texture;
            map.uvRect = new Rect(0f, 0f, 1f, 1f);
            map.raycastTarget = false;
            UIKit.Place(map.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, mapSize);

            var layer = new GameObject("Icons", typeof(RectTransform)).GetComponent<RectTransform>();
            layer.SetParent(box, false);
            UIKit.Place(layer, new Vector2(0.5f, 0.5f), Vector2.zero, mapSize);

            Text title = UIKit.CreateTitle("Title", root, "지도", theme.HeadingSize);
            UIKit.Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -50f), new Vector2(600f, 70f));
            Text hint = UIKit.CreateText("Hint", root, "클릭 또는 Esc로 닫기", theme.SmallSize, theme.SubText);
            UIKit.Place(hint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 36f), new Vector2(600f, 36f));

            _full.Image = map;
            _full.Layer = layer;
            _full.Uv = map.uvRect;
            _full.Scale = FullMapIconScale;
            _fullMap.SetActive(false);
        }

        // 플레이어 주변 반경 안에서 실제로 보이는 타일만 밝히고, 새로 밝힌 타일만 텍스처에 그린다.
        // 11/26: 예전에는 반경 안이면 벽 너머도 밝혔다. 이제 플레이어 칸에서 그 칸까지 직선이 벽(열리지 않은 칸 경계)·막힌 칸에
        // 가로막히지 않아야 밝힌다 (HasSight). 높낮이·통·상자·창살은 시야를 가리지 않는다
        private void Reveal(Vector3 local)
        {
            float radius = _data.RevealRadiusMeters;
            int minX = Mathf.Max(0, Mathf.FloorToInt((local.x - radius) / _tileSize));
            int maxX = Mathf.Min(_plan.TilesX - 1, Mathf.FloorToInt((local.x + radius) / _tileSize));
            int minY = Mathf.Max(0, Mathf.FloorToInt((local.z - radius) / _tileSize));
            int maxY = Mathf.Min(_plan.TilesY - 1, Mathf.FloorToInt((local.z + radius) / _tileSize));
            bool changed = false;
            for (int x = minX; x <= maxX; x++)
            {
                for (int y = minY; y <= maxY; y++)
                {
                    if (_revealed[x, y] || !_plan.Tiles[x, y].Walkable)
                    {
                        continue;
                    }

                    float dx = (x + 0.5f) * _tileSize - local.x;
                    float dz = (y + 0.5f) * _tileSize - local.z;
                    if (dx * dx + dz * dz > radius * radius || !HasSight(local, new Vector2Int(x, y)))
                    {
                        continue;
                    }

                    _revealed[x, y] = true;
                    DrawTile(x, y);
                    changed = true;
                }
            }

            if (changed)
            {
                _texture.Apply(false);
            }
        }

        // 플레이어 위치(생성기 기준)에서 target 칸 가운데까지 격자를 따라가며 칸 경계를 넘을 때마다 열린 경계인지 본다
        // (Amanatides–Woo 격자 순회). 벽(열리지 않은 경계)이나 단단한 칸(Solid)을 만나면 안 보인다
        private bool HasSight(Vector3 local, Vector2Int target)
        {
            var from = new Vector2(local.x / _tileSize, local.z / _tileSize);
            var cell = new Vector2Int(Mathf.FloorToInt(from.x), Mathf.FloorToInt(from.y));
            if (!_plan.InTiles(cell))
            {
                return false;
            }

            var to = new Vector2(target.x + 0.5f, target.y + 0.5f);
            Vector2 delta = to - from;
            int stepX = delta.x > 0f ? 1 : -1;
            int stepY = delta.y > 0f ? 1 : -1;
            float tDeltaX = Mathf.Abs(delta.x) > 1e-5f ? Mathf.Abs(1f / delta.x) : float.MaxValue;
            float tDeltaY = Mathf.Abs(delta.y) > 1e-5f ? Mathf.Abs(1f / delta.y) : float.MaxValue;
            float tMaxX = Mathf.Abs(delta.x) > 1e-5f ? ((stepX > 0 ? cell.x + 1 - from.x : from.x - cell.x) * tDeltaX) : float.MaxValue;
            float tMaxY = Mathf.Abs(delta.y) > 1e-5f ? ((stepY > 0 ? cell.y + 1 - from.y : from.y - cell.y) * tDeltaY) : float.MaxValue;

            // 칸 수만큼만 돈다 (부동소수 오차로 끝나지 않는 일을 막는 상한)
            int guard = Mathf.Abs(target.x - cell.x) + Mathf.Abs(target.y - cell.y) + 2;
            while (cell != target && guard-- > 0)
            {
                Dir dir;
                if (tMaxX < tMaxY)
                {
                    dir = stepX > 0 ? Dir.E : Dir.W;
                    tMaxX += tDeltaX;
                }
                else
                {
                    dir = stepY > 0 ? Dir.N : Dir.S;
                    tMaxY += tDeltaY;
                }

                if (!_plan.IsOpenEdge(cell, dir))
                {
                    return false;
                }

                cell += dir.Offset();
                if (!_plan.InTiles(cell) || !_plan.Tiles[cell.x, cell.y].Walkable)
                {
                    return false;
                }
            }

            return cell == target;
        }

        // 바닥은 높이에 따라 밝게, 계단은 줄무늬, 걸어서 넘어갈 수 없는 가장자리(벽·낭떠러지·막힌 소품)는 선
        private void DrawTile(int x, int y)
        {
            var tile = new Vector2Int(x, y);
            Tile t = _plan.Tiles[x, y];
            int ppt = _data.PixelsPerTile;
            int wall = Mathf.Min(_data.WallPixels, ppt / 2);
            var floor = Color.Lerp(_data.FloorColor, _data.HighFloorColor, (float)t.Level / _maxLevel);
            bool wallN = !_plan.CanWalk(tile, Dir.N);
            bool wallE = !_plan.CanWalk(tile, Dir.E);
            bool wallS = !_plan.CanWalk(tile, Dir.S);
            bool wallW = !_plan.CanWalk(tile, Dir.W);
            bool stairsVertical = t.StairsDir.IsVertical();
            for (int py = 0; py < ppt; py++)
            {
                for (int px = 0; px < ppt; px++)
                {
                    Color color = floor;
                    if (t.Kind == TileKind.Stairs)
                    {
                        int along = stairsVertical ? py : px;
                        color = along / 2 % 2 == 0 ? _data.StairsColor : Color.Lerp(_data.StairsColor, floor, 0.5f);
                    }

                    if ((wallS && py < wall) || (wallN && py >= ppt - wall) || (wallW && px < wall) || (wallE && px >= ppt - wall))
                    {
                        color = _data.WallColor;
                    }

                    _tilePixels[py * ppt + px] = color;
                }
            }

            _texture.SetPixels32((x + MarginTiles) * ppt, (y + MarginTiles) * ppt, ppt, ppt, _tilePixels);
        }

        // 플레이어를 가운데 두는 텍스처 영역. 세로 거리는 미니맵 칸 비율에 맞춘다
        private void UpdateView(Vector3 local)
        {
            Rect rect = _mapImage.rectTransform.rect;
            float viewWidth = _data.ViewWidthMeters;
            float viewHeight = rect.width > 0f ? viewWidth * rect.height / rect.width : viewWidth;
            float w = viewWidth / TextureMeters(_plan.TilesX);
            float h = viewHeight / TextureMeters(_plan.TilesY);
            Vector2 center = ToUv(local);
            _mini.Uv = new Rect(center.x - w * 0.5f, center.y - h * 0.5f, w, h);
            _mapImage.uvRect = _mini.Uv;
        }

        // 텍스처 가장자리에 둔 빈 여백(MarginTiles)까지 포함한 텍스처 좌표
        private Vector2 ToUv(Vector3 local)
        {
            float margin = MarginTiles * _tileSize;
            return new Vector2((local.x + margin) / TextureMeters(_plan.TilesX), (local.z + margin) / TextureMeters(_plan.TilesY));
        }

        private float TextureMeters(int tiles) => (tiles + MarginTiles * 2) * _tileSize;

        // 뒤에 그린 아이콘이 위에 온다: 적 → 목표 → 동료 → 플레이어
        private void DrawIcons(Transform player, IconSet set)
        {
            set.Count = 0;
            if (_data.ShowEnemies)
            {
                foreach (ICompanionThreat threat in CombatRegistry.Threats)
                {
                    if (CombatRegistry.IsAlive(threat) && threat.PingTransform != null && IsRevealed(threat.PingTransform.position))
                    {
                        PlaceIcon(set, threat.PingTransform.position, threat.IsSpecial ? _data.SpecialEnemy : _data.Enemy, null, 0f);
                    }
                }
            }

            DungeonLayout layout = _generator.Layout;
            foreach (Jail jail in layout.Jails)
            {
                if (jail != null && jail.CanInteract(player.gameObject))
                {
                    PlaceObjective(set, jail.transform.position, _data.Jail);
                }
            }

            foreach (GimmickWall gate in _gates)
            {
                if (gate != null && !gate.IsOpened)
                {
                    PlaceObjective(set, gate.transform.position, _data.Gate);
                }
            }

            if (layout.EscapePoint != null)
            {
                PlaceEscape(set, layout.EscapePoint.position);
            }
            else if (set.EscapeLabel != null)
            {
                set.EscapeLabel.gameObject.SetActive(false);
            }

            foreach (PartyMember member in Party.Members)
            {
                if (!member.IsPlayer && member.Object != null)
                {
                    PlaceIcon(set, member.Object.transform.position, _data.Companion, null, 0f);
                }
            }

            PlaceIcon(set, player.position, _data.Player, PlayerSprite, -player.eulerAngles.y);

            for (int i = set.Count; i < set.Icons.Count; i++)
            {
                if (set.Icons[i].gameObject.activeSelf)
                {
                    set.Icons[i].gameObject.SetActive(false);
                }
            }
        }

        // 11/29 (송재현): 최종 목적지(탈출구)는 가 보지 않았어도 늘 보여 준다. 숨 쉬듯 커졌다 작아지고,
        // 전체 지도에서는 "탈출구" 글자를 붙인다. 미니맵 보기 영역 밖이면 테두리에 그쪽을 가리키는 화살표를 띄운다
        private void PlaceEscape(IconSet set, Vector3 world)
        {
            IconStyle style = _data.Escape;
            float pulse = 1f + EscapePulseDepth * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * EscapePulseSpeed));
            Vector2 uv = ToUv(_generator.transform.InverseTransformPoint(world));
            var n = new Vector2((uv.x - set.Uv.x) / set.Uv.width - 0.5f, (uv.y - set.Uv.y) / set.Uv.height - 0.5f);
            Rect rect = set.Image.rectTransform.rect;
            bool inside = Mathf.Abs(n.x) <= 0.5f && Mathf.Abs(n.y) <= 0.5f;

            Image icon = NextIcon(set);
            icon.color = style.Color;
            if (inside)
            {
                icon.sprite = IconSprite;
                icon.rectTransform.sizeDelta = new Vector2(style.Size, style.Size) * (set.Scale * pulse);
                icon.rectTransform.localRotation = Quaternion.identity;
            }
            else
            {
                // 가운데(플레이어)에서 탈출구 쪽으로, 칸 안쪽 타원 테두리에 붙인다 (둥근 칸·네모 칸 모두 안에 들어온다)
                float edge = 0.5f - EscapeEdgeInset;
                float scale = edge / Mathf.Max(0.0001f, Mathf.Sqrt(n.x * n.x + n.y * n.y));
                n *= scale;
                icon.sprite = PlayerSprite;
                icon.rectTransform.sizeDelta = new Vector2(style.Size, style.Size) * (set.Scale * pulse * EscapeArrowScale);
                icon.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(n.y, n.x) * Mathf.Rad2Deg - 90f);
            }

            Vector2 position = new Vector2(n.x * rect.width, n.y * rect.height);
            icon.rectTransform.anchoredPosition = position;

            // 글자는 전체 지도에만 (미니맵 칸은 작아서 가린다)
            if (set != _full)
            {
                return;
            }

            if (set.EscapeLabel == null)
            {
                set.EscapeLabel = UIKit.CreateText("EscapeLabel", set.Layer, EscapeLabelText, UIKit.Theme.SmallSize, style.Color, FontStyle.Bold);
                set.EscapeLabel.raycastTarget = false;
                set.EscapeLabel.gameObject.AddComponent<Outline>().effectColor = IconOutlineColor;
                set.EscapeLabel.rectTransform.anchorMin = set.EscapeLabel.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                set.EscapeLabel.rectTransform.sizeDelta = new Vector2(200f, 36f);
            }

            set.EscapeLabel.gameObject.SetActive(true);
            set.EscapeLabel.transform.SetAsLastSibling();
            set.EscapeLabel.rectTransform.anchoredPosition = position + new Vector2(0f, style.Size * set.Scale * 0.5f + EscapeLabelGap);
        }

        private void PlaceObjective(IconSet set, Vector3 world, IconStyle style)
        {
            if (!_data.HideUnexploredObjectives || IsRevealed(world))
            {
                PlaceIcon(set, world, style, null, 0f);
            }
        }

        private void PlaceIcon(IconSet set, Vector3 world, IconStyle style, Sprite sprite, float rotation)
        {
            Vector2 uv = ToUv(_generator.transform.InverseTransformPoint(world));
            float nx = (uv.x - set.Uv.x) / set.Uv.width;
            float ny = (uv.y - set.Uv.y) / set.Uv.height;
            if (nx < 0f || nx > 1f || ny < 0f || ny > 1f)
            {
                return;
            }

            Image icon = NextIcon(set);
            Rect rect = set.Image.rectTransform.rect;
            icon.sprite = sprite != null ? sprite : IconSprite;
            icon.color = style.Color;
            icon.rectTransform.sizeDelta = new Vector2(style.Size, style.Size) * set.Scale;
            icon.rectTransform.anchoredPosition = new Vector2((nx - 0.5f) * rect.width, (ny - 0.5f) * rect.height);
            icon.rectTransform.localRotation = Quaternion.Euler(0f, 0f, rotation);
        }

        private Image NextIcon(IconSet set)
        {
            if (set.Count == set.Icons.Count)
            {
                var iconObject = new GameObject("MinimapIcon", typeof(RectTransform), typeof(Image));
                iconObject.transform.SetParent(set.Layer, false);
                Image image = iconObject.GetComponent<Image>();
                image.raycastTarget = false;
                image.rectTransform.anchorMin = image.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                Outline outline = iconObject.AddComponent<Outline>();
                outline.effectColor = IconOutlineColor;
                outline.effectDistance = IconOutlineDistance;
                outline.useGraphicAlpha = true;
                set.Icons.Add(image);
            }

            Image icon = set.Icons[set.Count++];
            if (!icon.gameObject.activeSelf)
            {
                icon.gameObject.SetActive(true);
            }

            return icon;
        }

        private bool IsRevealed(Vector3 world)
        {
            Vector3 local = _generator.transform.InverseTransformPoint(world);
            int x = Mathf.FloorToInt(local.x / _tileSize);
            int y = Mathf.FloorToInt(local.z / _tileSize);
            return x >= 0 && y >= 0 && x < _plan.TilesX && y < _plan.TilesY && _revealed[x, y];
        }

        // 아이콘 그림이 비어 있으면 동그라미·화살표를 한 번 만들어 쓴다 (에셋 없이 동작)
        private Sprite IconSprite => _data.IconSprite != null ? _data.IconSprite : _circle != null ? _circle : _circle = MakeSprite("MinimapCircle", false);

        private Sprite PlayerSprite => _data.PlayerSprite != null ? _data.PlayerSprite : _arrow != null ? _arrow : _arrow = MakeSprite("MinimapArrow", true);

        // 흰 동그라미, 또는 위(앞)를 가리키는 흰 삼각 화살표. 가장자리는 1픽셀 부드럽게
        private static Sprite MakeSprite(string name, bool arrow)
        {
            const int size = 32;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = name };
            var pixels = new Color32[size * size];
            float r = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = x + 0.5f;
                    float py = y + 0.5f;
                    float inside;
                    if (arrow)
                    {
                        // 꼭짓점이 위인 삼각형: 아래로 갈수록 넓어진다. 아래쪽 가운데는 오목하게 파서 화살표 모양
                        float halfWidth = (size - py) * 0.42f;
                        float notch = py < size * 0.3f ? (size * 0.3f - py) * 1.2f - Mathf.Abs(px - r) : -1f;
                        inside = Mathf.Min(halfWidth - Mathf.Abs(px - r), -notch);
                    }
                    else
                    {
                        inside = r - Vector2.Distance(new Vector2(px, py), new Vector2(r, r));
                    }

                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(inside) * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false);
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        }
    }
}
