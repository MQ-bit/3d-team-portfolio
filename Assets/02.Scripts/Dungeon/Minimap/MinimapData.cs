using System;
using UnityEngine;

namespace BoneBreaker
{
    /// <summary>
    /// 미니맵 수치와 색 (MinimapView가 읽는다). 기획서에 없는 값은 가안이다.
    /// 지도는 절차 생성 맵의 타일 격자로 그리고, 가 본 곳만 밝혀진다.
    /// </summary>
    [CreateAssetMenu(menuName = "BoneBreaker/Minimap Data", fileName = "MinimapData")]
    public class MinimapData : ScriptableObject
    {
        [Header("보기 (가안)")]
        [Tooltip("미니맵 가로에 보이는 실제 거리 (m). 세로는 칸 비율에 맞춘다")]
        [SerializeField] private float _viewWidthMeters = 72f;
        [Tooltip("플레이어 주변에서 밝혀지는 반경 (m). 한 번 밝혀진 곳은 계속 보인다")]
        [SerializeField] private float _revealRadiusMeters = 14f;
        [Tooltip("목표(감옥·탈출구·철창)를 밝혀진 곳에서만 보일지")]
        [SerializeField] private bool _hideUnexploredObjectives = true;
        [Tooltip("적을 보여 줄지. 밝혀진 곳의 적만 보인다")]
        [SerializeField] private bool _showEnemies = true;

        [Header("지도 그리기")]
        [Tooltip("타일(4m) 하나를 몇 픽셀로 그릴지. 클수록 선이 가늘고 또렷하다")]
        [SerializeField, Min(2)] private int _pixelsPerTile = 8;
        [Tooltip("벽·낭떠러지 선 두께 (픽셀)")]
        [SerializeField, Min(1)] private int _wallPixels = 1;
        [SerializeField] private Color _floorColor = new Color(0.34f, 0.31f, 0.28f, 0.92f);
        [Tooltip("가장 높은 단의 바닥 색. 높이에 따라 바닥색에서 이 색으로 옮겨 간다")]
        [SerializeField] private Color _highFloorColor = new Color(0.52f, 0.48f, 0.42f, 0.95f);
        [SerializeField] private Color _stairsColor = new Color(0.62f, 0.56f, 0.46f, 0.95f);
        [SerializeField] private Color _wallColor = new Color(0.86f, 0.78f, 0.6f, 1f);

        [Header("아이콘")]
        [Tooltip("아이콘 그림. 비우면 흰 동그라미를 만들어 쓴다")]
        [SerializeField] private Sprite _iconSprite;
        [Tooltip("플레이어 화살표 그림 (위가 앞). 비우면 흰 삼각 화살표를 만들어 쓴다")]
        [SerializeField] private Sprite _playerSprite;
        [SerializeField] private IconStyle _player = new IconStyle(new Color(1f, 0.92f, 0.55f), 14f);
        [SerializeField] private IconStyle _companion = new IconStyle(new Color(0.45f, 0.85f, 1f), 10f);
        [SerializeField] private IconStyle _enemy = new IconStyle(new Color(0.95f, 0.3f, 0.25f), 5f);
        [SerializeField] private IconStyle _specialEnemy = new IconStyle(new Color(1f, 0.35f, 0.15f), 9f);
        [SerializeField] private IconStyle _jail = new IconStyle(new Color(1f, 0.65f, 0.2f), 11f);
        [SerializeField] private IconStyle _escape = new IconStyle(new Color(0.45f, 1f, 0.55f), 13f);
        [SerializeField] private IconStyle _gate = new IconStyle(new Color(0.85f, 0.85f, 0.9f), 9f);

        public float ViewWidthMeters => _viewWidthMeters;
        public float RevealRadiusMeters => _revealRadiusMeters;
        public bool HideUnexploredObjectives => _hideUnexploredObjectives;
        public bool ShowEnemies => _showEnemies;
        public int PixelsPerTile => _pixelsPerTile;
        public int WallPixels => _wallPixels;
        public Color FloorColor => _floorColor;
        public Color HighFloorColor => _highFloorColor;
        public Color StairsColor => _stairsColor;
        public Color WallColor => _wallColor;
        public Sprite IconSprite => _iconSprite;
        public Sprite PlayerSprite => _playerSprite;
        public IconStyle Player => _player;
        public IconStyle Companion => _companion;
        public IconStyle Enemy => _enemy;
        public IconStyle SpecialEnemy => _specialEnemy;
        public IconStyle Jail => _jail;
        public IconStyle Escape => _escape;
        public IconStyle Gate => _gate;
    }

    /// <summary>미니맵 아이콘 한 종류의 색과 크기 (미니맵 칸 기준 픽셀).</summary>
    [Serializable]
    public struct IconStyle
    {
        [SerializeField] private Color _color;
        [SerializeField] private float _size;

        public IconStyle(Color color, float size)
        {
            _color = color;
            _size = size;
        }

        public Color Color => _color;
        public float Size => _size;
    }
}
