using System;
using UnityEngine;
using UnityEngine.UI;

namespace BoneBreaker
{
    /// <summary>
    /// 처치 수 카운터 (JH24)와 뼈 재화 표시. 적이 죽을 때마다(GameEvents.EnemyKilled) 처치 수(Count)를 1씩 센다 (결과 화면용).
    /// 화면 위 가운데(체력바 아래)에는 지금 가진 뼈(BoneWallet.Bones, 11/23 성장 개편)를 돌 테두리 작은 판에 보여 준다:
    /// 왼쪽 뼈 아이콘, 오른쪽 숫자(금색, 크게). 뼈를 얻으면 숫자가 튀고 테두리가 잠깐 금색으로 빛난다. 뼈를 쓰면 숫자만 줄어든다.
    /// 이 컴포넌트가 스스로 만든 오버레이 캔버스에 그린다. HUD 프리팹은 고치지 않는다.
    /// 씬이나 Run 프리팹에 이 컴포넌트 하나만 붙이면 동작한다. 결과 화면(ResultScreen)은 연결돼 있으면 Count를 읽어 표시한다.
    /// 씬을 다시 불러오면 새 인스턴스가 0부터 센다.
    /// </summary>
    public class BoneCounter : MonoBehaviour
    {
        private static readonly Vector2 PlateSize = new Vector2(250f, 62f);

        // 아래 값은 모두 표시 연출 값이다 (게임플레이 수치 아님)
        [Tooltip("끄면 화면에 숫자를 그리지 않고 세기만 한다 (결과 화면만 쓸 때)")]
        [SerializeField] private bool _showHud = true;
        [Tooltip("화면 공통 스타일 (06.ScriptableObjects/UI/UITheme)")]
        [SerializeField] private UIThemeData _theme;
        [SerializeField] private int _fontSize = 34;
        [Tooltip("화면 위 가운데 기준 위치 (1920×1080 기준 px). HUD 체력바(위 24px, 높이 38px) 바로 아래")]
        [SerializeField] private Vector2 _offset = new Vector2(0f, -76f);
        [Tooltip("HUD(10) 위, 결과 화면(100) 아래")]
        [SerializeField] private int _sortingOrder = 20;
        [Tooltip("숫자가 오를 때 잠깐 커지는 배율")]
        [SerializeField] private float _punchScale = 1.25f;
        [Tooltip("커졌다 돌아오는 시간 (실제 시간, 초)")]
        [SerializeField] private float _punchSeconds = 0.15f;

        private Text _label;
        private Image _frame;
        private float _punchUntil;
        private BoneWallet _wallet;
        private int _shownBones = -1;

        /// <summary>이번 판에 부순 뼈 수.</summary>
        public int Count { get; private set; }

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
            if (_frame != null && _frame.sprite != null)
            {
                UIThemeData theme = UIKit.Theme;
                _frame.color = Color.Lerp(theme.FrameNormal, theme.Accent, t);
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

        // 클릭을 받지 않는 오버레이 캔버스에 돌 테두리 판 하나를 만든다
        private void CreatePlate()
        {
            UIThemeData theme = UIKit.Theme;
            Canvas canvas = UIKit.CreateCanvas("BoneCounterCanvas", transform, _sortingOrder, out CanvasGroup group);
            group.blocksRaycasts = false;
            group.interactable = false;

            _frame = UIKit.CreateFramedPanel("BonePlate", canvas.transform, Vector2.zero, PlateSize);
            RectTransform plate = _frame.rectTransform;
            plate.anchorMin = new Vector2(0.5f, 1f);
            plate.anchorMax = new Vector2(0.5f, 1f);
            plate.pivot = new Vector2(0.5f, 1f);
            plate.anchoredPosition = _offset;

            // 글자 "뼈" 대신 뼈 아이콘
            Image icon = UIKit.CreateBoneIcon(plate, PlateSize.y * 0.72f);
            icon.rectTransform.anchoredPosition = new Vector2(-PlateSize.x * 0.22f, 0f);

            _label = UIKit.CreateText("BoneCount", plate, "0", _fontSize, theme.Accent, FontStyle.Bold);
            _label.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
            UIKit.Place(_label.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(PlateSize.x * 0.25f, 0f), new Vector2(PlateSize.x * 0.4f, PlateSize.y));
        }
    }
}
