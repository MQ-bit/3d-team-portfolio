using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 테스트 전용: 더미의 머리색을 바꿔 보는 화면 패널. 프리셋 버튼(숫자 키 1~0)과 색상·채도·밝기 슬라이더를 제공한다.
/// </summary>
public class HairColorTestPanel : MonoBehaviour
{
    [SerializeField] private HairColor _target;

    private static readonly (string name, Color color)[] Presets =
    {
        ("파스텔 핑크", new Color32(255, 184, 207, 255)),
        ("하늘", new Color32(159, 216, 255, 255)),
        ("라벤더", new Color32(201, 179, 255, 255)),
        ("민트", new Color32(159, 240, 210, 255)),
        ("금발", new Color32(255, 226, 154, 255)),
        ("은발", new Color32(230, 233, 242, 255)),
        ("진홍", new Color32(224, 72, 95, 255)),
        ("주황", new Color32(255, 160, 102, 255)),
        ("갈색", new Color32(168, 116, 88, 255)),
        ("흑발", new Color32(70, 62, 78, 255)),
    };

    private static readonly Key[] PresetKeys =
    {
        Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9, Key.Digit0,
    };

    private float _hue, _saturation, _value;

    private void Start()
    {
        if (_target != null)
        {
            Color.RGBToHSV(_target.Color, out _hue, out _saturation, out _value);
        }
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null || _target == null)
        {
            return;
        }

        for (int i = 0; i < PresetKeys.Length; i++)
        {
            if (keyboard[PresetKeys[i]].wasPressedThisFrame)
            {
                SetColor(Presets[i].color);
            }
        }
    }

    private void SetColor(Color color)
    {
        _target.Color = color;
        Color.RGBToHSV(color, out _hue, out _saturation, out _value);
    }

    private void OnGUI()
    {
        if (_target == null)
        {
            return;
        }

        const float width = 250f;
        GUILayout.BeginArea(new Rect(Screen.width - width - 12f, 12f, width, Screen.height - 24f), GUI.skin.box);
        GUILayout.Label("머리색 (숫자 키 1~0)");

        for (int i = 0; i < Presets.Length; i++)
        {
            GUILayout.BeginHorizontal();
            Color previous = GUI.backgroundColor;
            GUI.backgroundColor = Presets[i].color;
            if (GUILayout.Button(GUIContent.none, GUILayout.Width(36f), GUILayout.Height(20f)))
            {
                SetColor(Presets[i].color);
            }

            GUI.backgroundColor = previous;
            GUILayout.Label((i + 1) % 10 + ". " + Presets[i].name);
            GUILayout.EndHorizontal();
        }

        GUILayout.Space(8f);
        float hue = Slider("색상", _hue);
        float saturation = Slider("채도", _saturation);
        float value = Slider("밝기", _value);
        if (hue != _hue || saturation != _saturation || value != _value)
        {
            _hue = hue;
            _saturation = saturation;
            _value = value;
            _target.Color = Color.HSVToRGB(_hue, _saturation, _value);
        }

        GUILayout.Label("#" + ColorUtility.ToHtmlStringRGB(_target.Color));
        GUILayout.EndArea();
    }

    private static float Slider(string label, float value)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label(label, GUILayout.Width(36f));
        value = GUILayout.HorizontalSlider(value, 0f, 1f);
        GUILayout.EndHorizontal();
        return value;
    }
}
