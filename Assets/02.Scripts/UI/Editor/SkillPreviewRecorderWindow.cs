using System.Collections.Generic;
using BoneBreaker;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 스킬 미리보기 녹화 창 (11/28 송재현). 직업 선택 설명 판의 스킬 영상(SkillPreviewData)을 만든다.
/// - [전부 자동 녹화]: 던전 씬에서 세 직업의 일곱 칸을 차례로 쓰고 찍는다 (SkillPreviewAutoRecorder). 도는 동안 마우스·키보드를 건드리지 않는다.
/// - 직접 녹화: 플레이 모드에서 스킬 키를 누르면 그 순간부터 찍는다 (영상이 없는 칸만). 칸마다 [녹화]로 다시 찍을 수 있다 (패시브는 [녹화]로만).
/// </summary>
public sealed class SkillPreviewRecorderWindow : EditorWindow
{
    private static readonly SkillSlot[] Slots =
    {
        SkillSlot.Basic, SkillSlot.Heavy, SkillSlot.Dodge, SkillSlot.Q, SkillSlot.E, SkillSlot.R, SkillSlot.Passive,
    };

    private bool _manual;
    private float _seconds = 3f;
    private double _stopAt;
    private readonly Dictionary<SkillSlot, bool> _wasHeld = new();

    [MenuItem("BoneBreaker/스킬 미리보기 녹화")]
    private static void Open()
    {
        GetWindow<SkillPreviewRecorderWindow>("스킬 미리보기 녹화");
    }

    private void OnEnable()
    {
        EditorApplication.update += Tick;
    }

    private void OnDisable()
    {
        EditorApplication.update -= Tick;
    }

    private void OnGUI()
    {
        SkillPreviewData data = SkillPreviewCapture.Data;
        EditorGUILayout.HelpBox("[전부 자동 녹화]를 누르면 던전에서 세 직업의 스킬을 차례로 쓰며 3초씩 찍어요. 도는 동안(약 3분) 마우스·키보드를 건드리지 마세요.\n" +
                                "직접 찍고 싶으면 아래 '직접 녹화'를 켜고 플레이 모드에서 스킬 키를 누르세요.", MessageType.Info);
        using (new EditorGUI.DisabledScope(SkillPreviewAutoRecorder.Running))
        {
            if (GUILayout.Button("전부 자동 녹화", GUILayout.Height(30f)))
            {
                SkillPreviewAutoRecorder.Begin();
            }

            if (GUILayout.Button("패시브만 다시 녹화"))
            {
                SkillPreviewAutoRecorder.BeginPassiveOnly();
            }
        }

        if (SkillPreviewAutoRecorder.Running && GUILayout.Button("자동 녹화 멈추기"))
        {
            SkillPreviewAutoRecorder.Cancel();
        }

        EditorGUILayout.LabelField("자동 녹화", SkillPreviewAutoRecorder.Status, EditorStyles.wordWrappedLabel);
        EditorGUILayout.LabelField("녹화", SkillPreviewCapture.Status, EditorStyles.wordWrappedLabel);
        EditorGUILayout.Space();
        _manual = EditorGUILayout.ToggleLeft("직접 녹화 (플레이 모드에서 스킬 키를 누르면, 영상이 없는 칸만)", _manual);
        _seconds = EditorGUILayout.Slider("녹화 길이 (초)", _seconds, 1f, 6f);
        EditorGUILayout.Space();

        bool playing = EditorApplication.isPlaying && Party.HasPlayer;
        ClassType? current = playing ? Party.Player.Class : null;
        foreach (ClassType type in new[] { ClassType.Berserker, ClassType.Crossbow, ClassType.Mage })
        {
            EditorGUILayout.LabelField(SkillPreviewCapture.ClassName(type) + (current == type ? "  (지금 조종 중)" : string.Empty), EditorStyles.boldLabel);
            foreach (SkillSlot slot in Slots)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    bool has = data != null && data.Get(type, slot) != null;
                    EditorGUILayout.LabelField($"   {UI_SkillSlot.KeyName(slot)}", GUILayout.Width(110f));
                    EditorGUILayout.LabelField(has ? "영상 있음" : "없음", GUILayout.Width(80f));
                    using (new EditorGUI.DisabledScope(current != type || SkillPreviewCapture.IsRecording || SkillPreviewAutoRecorder.Running))
                    {
                        if (GUILayout.Button("녹화", GUILayout.Width(60f)))
                        {
                            Record(type, slot);
                        }
                    }
                }
            }
        }
    }

    private void Record(ClassType type, SkillSlot slot)
    {
        if (SkillPreviewCapture.Start(type, slot))
        {
            _stopAt = EditorApplication.timeSinceStartup + _seconds;
        }
    }

    private void Tick()
    {
        if (!SkillPreviewAutoRecorder.Running && SkillPreviewCapture.IsRecording && _stopAt > 0 && EditorApplication.timeSinceStartup >= _stopAt)
        {
            SkillPreviewCapture.Stop();
            _stopAt = 0;
        }

        Repaint();
        if (!_manual || SkillPreviewAutoRecorder.Running || !EditorApplication.isPlaying || !Party.HasPlayer || SkillPreviewCapture.IsRecording)
        {
            _wasHeld.Clear();
            return;
        }

        // 키를 누르는 순간(눌림이 새로 시작될 때) 그 칸을 찍는다
        ClassType current = Party.Player.Class;
        SkillPreviewData data = SkillPreviewCapture.Data;
        foreach (SkillSlot slot in Slots)
        {
            bool held = Held(slot);
            bool pressed = held && !(_wasHeld.TryGetValue(slot, out bool was) && was);
            _wasHeld[slot] = held;
            if (pressed && data != null && data.Get(current, slot) == null && !SkillPreviewCapture.IsPending(current, slot))
            {
                Record(current, slot);
                return;
            }
        }
    }

    private static bool Held(SkillSlot slot)
    {
        Keyboard keyboard = Keyboard.current;
        Mouse mouse = Mouse.current;
        return slot switch
        {
            SkillSlot.Basic => mouse != null && mouse.leftButton.isPressed,
            SkillSlot.Heavy => mouse != null && mouse.rightButton.isPressed,
            SkillSlot.Dodge => keyboard != null && keyboard.spaceKey.isPressed,
            SkillSlot.Q => keyboard != null && keyboard.qKey.isPressed,
            SkillSlot.E => keyboard != null && keyboard.eKey.isPressed,
            SkillSlot.R => keyboard != null && keyboard.rKey.isPressed,
            _ => false,
        };
    }
}
