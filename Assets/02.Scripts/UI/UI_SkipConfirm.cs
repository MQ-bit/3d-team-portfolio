using BoneBreaker;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 연출 건너뛰기 확인 창 (11/28 송재현). 오프닝(직업 선택 이야기)·오프닝/엔딩 컷신·후일담에서 Esc를 누르면
/// 화면 가운데에 "정말 스킵하시겠습니까?" [확인] [취소]를 띄운다. 창이 떠 있는 동안 연출은 멈춘다(IsOpen을 보고 각 연출이 멈춘다).
/// [확인]이면 Poll이 한 번 true를 돌려주고 그 연출이 건너뛴다. [취소]나 Esc를 한 번 더 누르면 닫고 이어서 본다.
/// 건너뛸 수 있는 연출이 매 프레임 Poll을 부른다. 처음 열 때 그 씬에 맨 위 캔버스를 하나 만든다 (EventSystem이 없으면 만든다). 값은 모두 연출 값이다.
/// </summary>
public sealed class UI_SkipConfirm : MonoBehaviour
{
    private const string Question = "이야기를 건너뛸까요?";   // 다른 확인 창("…결정할까요?", "…다시 할까요?")과 같은 말투
    private static readonly Vector2 ButtonSize = new(260f, 70f);
    private const float ButtonOffsetX = 145f;   // 두 버튼 사이 30
    private const int SortingOrder = 1100;   // 배속 중 표시(1000)보다 앞
    private static readonly Vector2 PanelSize = new(760f, 260f);

    private static UI_SkipConfirm _instance;
    private static int _escFrame = -10;
    private static int _closedFrame = -10;

    private GameObject _root;
    private bool _confirmed;

    /// <summary>확인 창이 떠 있는지 (떠 있는 동안 연출을 멈춘다).</summary>
    public static bool IsOpen => _instance != null && _instance._root.activeSelf;

    /// <summary>방금(이번·지난 프레임) 창을 닫았는지. 버튼을 누른 클릭을 연출 입력(넘기기·배속)으로 치지 않게 쓴다.</summary>
    public static bool JustClosed => Time.frameCount - _closedFrame <= 1;

    /// <summary>
    /// 건너뛸 수 있는 동안 매 프레임 부른다. Esc로 창을 열고 닫으며, [확인]을 누른 뒤 처음 부를 때 한 번 true.
    /// </summary>
    public static bool Poll()
    {
        if (_instance != null && _instance._confirmed)
        {
            _instance._confirmed = false;
            _instance.Close();
            return true;
        }

        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame && _escFrame != Time.frameCount)
        {
            _escFrame = Time.frameCount;   // 같은 프레임에 여러 연출이 불러도 한 번만
            if (IsOpen)
            {
                _instance.Close();
            }
            else
            {
                Open();
            }
        }

        return false;
    }

    /// <summary>떠 있으면 닫는다 (연출이 끝나 더 건너뛸 것이 없을 때).</summary>
    public static void Dismiss()
    {
        if (IsOpen)
        {
            _instance.Close();
        }
    }

    private static void Open()
    {
        if (_instance == null)
        {
            Create();
        }

        _instance._confirmed = false;
        _instance._root.SetActive(true);
    }

    private void Close()
    {
        _root.SetActive(false);
        _closedFrame = Time.frameCount;
    }

    private static void Create()
    {
        UIKit.EnsureEventSystem();
        Canvas canvas = UIKit.CreateCanvas("SkipConfirm", null, SortingOrder, out CanvasGroup _);
        Image dim = UIKit.CreateImage("Dim", canvas.transform, null, new Color(0f, 0f, 0f, 0.55f));
        dim.raycastTarget = true;   // 뒤의 화면을 누르지 않게
        UIKit.Stretch(dim.rectTransform);

        Image frame = UIKit.CreateFramedPanel("Panel", dim.rectTransform, Vector2.zero, PanelSize);
        RectTransform box = frame.rectTransform;
        Text text = UIKit.CreateText("Question", box, Question, 40, UIKit.Theme.Accent, FontStyle.Bold);
        UIKit.Place(text.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 40f), new Vector2(700f, 60f));

        _instance = canvas.gameObject.AddComponent<UI_SkipConfirm>();
        _instance._root = dim.gameObject;
        // 버튼 사이를 띄운다 (테마 버튼 폭 300을 그대로 ±150에 두면 서로 붙는다)
        Button yes = UIKit.CreateButton("건너뛰기", box, new Vector2(-ButtonOffsetX, -55f), () => _instance._confirmed = true);
        Button no = UIKit.CreateButton("취소", box, new Vector2(ButtonOffsetX, -55f), () => _instance.Close());
        ((RectTransform)yes.transform).sizeDelta = ((RectTransform)no.transform).sizeDelta = ButtonSize;
        _instance._root.SetActive(false);
    }

    private void OnDestroy()
    {
        if (_instance == this)
        {
            _instance = null;
        }
    }
}
