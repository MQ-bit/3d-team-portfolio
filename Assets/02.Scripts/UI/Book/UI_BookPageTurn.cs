using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 책 페이지 넘김 효과. 넘기기 전후의 펼침면을 사진(렌더 텍스처)으로 찍어 두고, 곡면 종이(CurvedBookPageImage)가 넘어가는 동안 보여 준다.
/// MQ-bit/2d-team-portfolio(PotionInformation)의 BookPageTurnController를 옮긴 것이다. 원본은 프리팹에 참조를 20개쯤 연결했지만
/// 이 프로젝트는 표시물을 코드로 만들므로, 애니메이션 층·스냅샷·그림자를 Init에서 코드로 만든다. 넘기는 소리는 UI 소리 담당과 정할 때까지 뺐다.
/// 사용: Init(책, 왼쪽 페이지, 오른쪽 페이지, 입력 그룹, 내용 그룹들) → TryTurn(앞으로인가, 새 내용으로 바꾸는 함수).
/// 새 내용으로 바꾸는 함수는 넘기기 직전에 한 번 불리고, 안에서 바꾼 페이지 내용이 새 펼침면으로 찍힌다. 지운 UI는 즉시 SetActive(false)해야 찍히지 않는다.
/// </summary>
public sealed class UI_BookPageTurn : MonoBehaviour
{
    // ---- 연출 파라미터 (게임플레이 수치 아님)
    private const float Curl = 0.9f;
    private const float Perspective = 0.07f;
    private const float DurationSeconds = 0.8f;
    private const float RowSpread = 0.3f;   // 위쪽 줄이 아래쪽보다 늦게 넘어가는 정도 (0이면 한꺼번에). 클수록 아래 모서리부터 벗겨지는 느낌이 강하다
    private const int CaptureWidth = 2048;
    private const float ShadowAlpha = 0.3f;
    private const int ShadowTextureWidth = 64;
    private const int ShadowTextureHeight = 32;

    private RectTransform _book;
    private RectTransform _leftPage;
    private RectTransform _rightPage;
    private CanvasGroup _inputGroup;
    private CanvasGroup[] _contentGroups;

    private RectTransform _turnLayer;
    private RawImage _leftSnapshot;
    private RawImage _rightSnapshot;
    private CurvedBookPageImage _turningPage;
    private CurvedBookPageImage _turningPageBack;
    private RawImage _pageShadow;

    private RenderTexture _oldLeft;
    private RenderTexture _oldRight;
    private RenderTexture _newLeft;
    private RenderTexture _newRight;
    private Texture2D _shadowTexture;
    private Coroutine _routine;
    private float[] _savedAlpha;
    private bool _savedInteractable;
    private bool _savedRaycasts;
    private bool _hidden;

    public bool IsTurning { get; private set; }

    public void Init(RectTransform book, RectTransform leftPage, RectTransform rightPage, CanvasGroup inputGroup, params CanvasGroup[] contentGroups)
    {
        _book = book;
        _leftPage = leftPage;
        _rightPage = rightPage;
        _inputGroup = inputGroup;
        _contentGroups = contentGroups;
        BuildLayer();
    }

    // 넘김 층: 책 위를 덮는다. 정지한 쪽 페이지 사진 둘, 넘어가는 종이의 뒷면·앞면, 그림자 순으로 겹친다
    private void BuildLayer()
    {
        var layerObject = new GameObject("TurnLayer", typeof(RectTransform));
        layerObject.transform.SetParent(_book, false);
        _turnLayer = (RectTransform)layerObject.transform;
        _turnLayer.anchorMin = Vector2.zero;
        _turnLayer.anchorMax = Vector2.one;
        _turnLayer.offsetMin = Vector2.zero;
        _turnLayer.offsetMax = Vector2.zero;
        _turnLayer.pivot = new Vector2(0.5f, 0.5f);

        _leftSnapshot = CreateRaw("LeftSnapshot");
        _rightSnapshot = CreateRaw("RightSnapshot");
        _turningPageBack = CreateCurved("TurningPageBack");
        _turningPage = CreateCurved("TurningPage");
        _pageShadow = CreateRaw("PageShadow");

        // 그림자: 종이 가장자리에서 바깥으로 옅어지고, 위아래 끝에서도 옅어진다 (비스듬히 넘어갈 때 딱딱한 띠로 보이지 않게)
        _shadowTexture = new Texture2D(ShadowTextureWidth, ShadowTextureHeight, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
        };
        for (int y = 0; y < ShadowTextureHeight; y++)
        {
            float vertical = Mathf.Pow(Mathf.Sin((y + 0.5f) / ShadowTextureHeight * Mathf.PI), 0.7f);
            for (int x = 0; x < ShadowTextureWidth; x++)
            {
                _shadowTexture.SetPixel(x, y, new Color(0f, 0f, 0f, Mathf.Pow(1f - x / (ShadowTextureWidth - 1f), 2f) * vertical));
            }
        }

        _shadowTexture.Apply();
        _pageShadow.texture = _shadowTexture;
        _turnLayer.gameObject.SetActive(false);
    }

    private RawImage CreateRaw(string objectName)
    {
        var go = new GameObject(objectName, typeof(RectTransform), typeof(RawImage));
        go.transform.SetParent(_turnLayer, false);
        RawImage raw = go.GetComponent<RawImage>();
        raw.raycastTarget = false;
        return raw;
    }

    private CurvedBookPageImage CreateCurved(string objectName)
    {
        var go = new GameObject(objectName, typeof(RectTransform), typeof(CurvedBookPageImage));
        go.transform.SetParent(_turnLayer, false);
        CurvedBookPageImage curved = go.GetComponent<CurvedBookPageImage>();
        curved.raycastTarget = false;
        return curved;
    }

    public bool TryTurn(bool forward, Action showNextPages)
    {
        if (!isActiveAndEnabled || IsTurning || showNextPages == null)
        {
            return false;
        }

        _routine = StartCoroutine(Turn(forward, showNextPages));
        return true;
    }

    private IEnumerator Turn(bool forward, Action showNextPages)
    {
        IsTurning = true;
        if (!Prepare(showNextPages))
        {
            Cleanup();
            yield break;
        }

        Rect left = BookPageCapture.PageArea(_turnLayer, _leftPage);
        Rect right = BookPageCapture.PageArea(_turnLayer, _rightPage);
        Place(_leftSnapshot.rectTransform, left, 0.5f);
        Place(_rightSnapshot.rectTransform, right, 0.5f);
        _leftSnapshot.texture = forward ? _oldLeft : _newLeft;
        _rightSnapshot.texture = forward ? _newRight : _oldRight;
        _turningPage.texture = forward ? _oldRight : _oldLeft;
        _turningPageBack.texture = forward ? _newLeft : _newRight;
        UpdatePaper(forward, left, right, 0f);
        _turnLayer.gameObject.SetActive(true);

        try
        {
            double started = Time.realtimeSinceStartupAsDouble;
            float elapsed = 0f;
            while (elapsed < DurationSeconds)
            {
                float progress = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / DurationSeconds));
                UpdatePaper(forward, left, right, progress);
                yield return null;
                elapsed = (float)(Time.realtimeSinceStartupAsDouble - started);
            }

            UpdatePaper(forward, left, right, 1f);
        }
        finally
        {
            Cleanup();
        }
    }

    private bool Prepare(Action showNextPages)
    {
        bool changed = false;
        try
        {
            _turnLayer.gameObject.SetActive(false);
            CaptureSpread(out _oldLeft, out _oldRight);
            changed = true;
            showNextPages();
            Canvas.ForceUpdateCanvases();
            CaptureSpread(out _newLeft, out _newRight);
            _savedAlpha = new float[_contentGroups.Length];
            _savedInteractable = _inputGroup.interactable;
            _savedRaycasts = _inputGroup.blocksRaycasts;
            for (int i = 0; i < _contentGroups.Length; i++)
            {
                _savedAlpha[i] = _contentGroups[i].alpha;
                _contentGroups[i].alpha = 0f;
            }

            _hidden = true;
            _inputGroup.interactable = false;
            _inputGroup.blocksRaycasts = false;
            return true;
        }
        catch (Exception exception)
        {
            // 캡처에 실패해도 페이지 자체는 정상적으로 바꾼다 (효과만 빠진다)
            if (!changed)
            {
                showNextPages();
            }

            Debug.LogWarning($"책 페이지 캡처를 완료하지 못했습니다: {exception.Message}", this);
            return false;
        }
    }

    private void CaptureSpread(out RenderTexture left, out RenderTexture right)
    {
        left = null;
        right = null;
        RenderTexture spread = BookPageCapture.Capture(_book, _turnLayer, CaptureWidth);
        try
        {
            left = BookPageCapture.Crop(spread, _book, _leftPage);
            right = BookPageCapture.Crop(spread, _book, _rightPage);
        }
        finally
        {
            RenderTexture.ReleaseTemporary(spread);
        }
    }

    private void UpdatePaper(bool forward, Rect left, Rect right, float progress)
    {
        Rect source = forward ? right : left;
        Rect destination = forward ? left : right;
        float sourceHinge = forward ? source.xMin : source.xMax;
        float destinationHinge = forward ? destination.xMax : destination.xMin;
        var hingeFrom = new Vector2(sourceHinge, source.center.y);
        var hingeTo = new Vector2(destinationHinge, destination.center.y);
        // 종이는 넘김 층 가운데를 원점으로 두고, 줄마다 다른 경첩 위치·크기는 곡면(CurvedBookPageImage)이 직접 계산한다
        PlaceSurface(_turningPage.rectTransform, Vector2.zero, Vector2.one);
        PlaceSurface(_turningPageBack.rectTransform, Vector2.zero, Vector2.one);
        _turningPage.Configure(progress, Curl, Perspective, forward, false, RowSpread, hingeFrom, hingeTo, source.size, destination.size);
        _turningPageBack.Configure(progress, Curl, Perspective, forward, true, RowSpread, hingeFrom, hingeTo, source.size, destination.size);

        // 그림자는 종이 한가운데 줄을 따라간다
        float middle = _turningPage.RowProgress(0.5f);
        var hinge = Vector2.Lerp(hingeFrom, hingeTo, middle);
        var size = Vector2.Lerp(source.size, destination.size, middle);
        Vector2 edge = _turningPage.Project(1f, 0.5f);
        float lift = Mathf.Sin(middle * Mathf.PI);
        RectTransform shadow = _pageShadow.rectTransform;
        bool extendsRight = edge.x >= hinge.x;
        shadow.anchorMin = new Vector2(0.5f, 0.5f);
        shadow.anchorMax = new Vector2(0.5f, 0.5f);
        shadow.pivot = new Vector2(extendsRight ? 0f : 1f, 0.5f);
        shadow.anchoredPosition = new Vector2(edge.x, hinge.y);
        shadow.sizeDelta = new Vector2(Mathf.Lerp(12f, size.x * 0.15f, lift), size.y);
        _pageShadow.uvRect = extendsRight ? new Rect(0f, 0f, 1f, 1f) : new Rect(1f, 0f, -1f, 1f);
        _pageShadow.color = new Color(1f, 1f, 1f, lift * ShadowAlpha);
    }

    private static void PlaceSurface(RectTransform target, Vector2 hinge, Vector2 size)
    {
        target.anchorMin = new Vector2(0.5f, 0.5f);
        target.anchorMax = new Vector2(0.5f, 0.5f);
        target.pivot = new Vector2(0.5f, 0.5f);
        target.anchoredPosition = hinge;
        target.sizeDelta = size;
        target.localScale = Vector3.one;
    }

    private static void Place(RectTransform target, Rect area, float pivotX)
    {
        target.anchorMin = new Vector2(0.5f, 0.5f);
        target.anchorMax = new Vector2(0.5f, 0.5f);
        target.pivot = new Vector2(pivotX, 0.5f);
        target.anchoredPosition = new Vector2(Mathf.Lerp(area.xMin, area.xMax, pivotX), area.center.y);
        target.sizeDelta = area.size;
        target.localScale = Vector3.one;
    }

    private void Cleanup()
    {
        if (_hidden)
        {
            for (int i = 0; i < _contentGroups.Length; i++)
            {
                if (_contentGroups[i] != null)
                {
                    _contentGroups[i].alpha = _savedAlpha[i];
                }
            }

            if (_inputGroup != null)
            {
                _inputGroup.interactable = _savedInteractable;
                _inputGroup.blocksRaycasts = _savedRaycasts;
            }

            _hidden = false;
        }

        if (_turnLayer != null)
        {
            _turnLayer.gameObject.SetActive(false);
        }

        if (_leftSnapshot != null)
        {
            _leftSnapshot.texture = null;
        }

        if (_rightSnapshot != null)
        {
            _rightSnapshot.texture = null;
        }

        if (_turningPage != null)
        {
            _turningPage.texture = null;
        }

        if (_turningPageBack != null)
        {
            _turningPageBack.texture = null;
        }

        Release(ref _oldLeft);
        Release(ref _oldRight);
        Release(ref _newLeft);
        Release(ref _newRight);
        _routine = null;
        IsTurning = false;
    }

    private static void Release(ref RenderTexture texture)
    {
        if (texture == null)
        {
            return;
        }

        RenderTexture.ReleaseTemporary(texture);
        texture = null;
    }

    private void OnDisable()
    {
        if (_routine != null)
        {
            StopCoroutine(_routine);
        }

        Cleanup();
    }

    private void OnDestroy()
    {
        if (_shadowTexture != null)
        {
            Destroy(_shadowTexture);
        }
    }
}
