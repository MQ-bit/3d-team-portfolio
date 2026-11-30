using System.Collections.Generic;
using System.IO;
using BoneBreaker;
using UnityEditor;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Encoder;
using UnityEditor.Recorder.Input;
using UnityEngine;
using UnityEngine.Video;

/// <summary>
/// 스킬 미리보기 영상 녹화 공용 (11/28 송재현). 게임 화면을 Unity Recorder로 몇 초 찍어 04.Art/SkillPreview/{직업}_{칸}.mp4로 저장하고,
/// 파일이 다 써지면 SkillPreviews 에셋의 그 칸에 넣는다 (소리 없음). 녹화 도우미 창과 자동 녹화가 함께 쓴다.
/// </summary>
public static class SkillPreviewCapture
{
    public const string AssetPath = "Assets/06.ScriptableObjects/UI/SkillPreviews.asset";
    private const string Folder = "Assets/04.Art/SkillPreview";

    private static RecorderController _controller;
    private static string _name;
    private static ClassType _class;
    private static SkillSlot _slot;
    private static readonly List<(string path, ClassType type, SkillSlot slot, double readyAt)> Pending = new();

    public static bool IsRecording => _controller != null;

    /// <summary>아직 파일을 가져오지 못한 녹화가 있는지.</summary>
    public static bool HasPending => Pending.Count > 0;

    public static string Status { get; private set; } = string.Empty;

    [InitializeOnLoadMethod]
    private static void Init()
    {
        EditorApplication.update += ImportFinished;
    }

    public static SkillPreviewData Data => AssetDatabase.LoadAssetAtPath<SkillPreviewData>(AssetPath);

    public static bool IsPending(ClassType type, SkillSlot slot)
    {
        foreach ((string _, ClassType t, SkillSlot s, double _) in Pending)
        {
            if (t == type && s == slot)
            {
                return true;
            }
        }

        return false;
    }

    public static bool Start(ClassType type, SkillSlot slot)
    {
        if (!EditorApplication.isPlaying || _controller != null)
        {
            return false;
        }

        Directory.CreateDirectory(Folder);
        _name = $"{type}_{slot}";
        _class = type;
        _slot = slot;

        RecorderControllerSettings settings = ScriptableObject.CreateInstance<RecorderControllerSettings>();
        MovieRecorderSettings movie = ScriptableObject.CreateInstance<MovieRecorderSettings>();
        movie.name = "SkillPreview";
        movie.Enabled = true;
        movie.EncoderSettings = new CoreEncoderSettings
        {
            Codec = CoreEncoderSettings.OutputCodec.MP4,
            EncodingQuality = CoreEncoderSettings.VideoEncodingQuality.Low,
        };
        movie.CaptureAudio = false;
        movie.ImageInputSettings = new GameViewInputSettings();
        movie.OutputFile = Path.GetFullPath(Path.Combine(Folder, _name)).Replace('\\', '/');   // 확장자는 Recorder가 붙인다
        settings.AddRecorderSettings(movie);
        settings.SetRecordModeToManual();
        settings.FrameRate = 30f;
        settings.CapFrameRate = true;

        _controller = new RecorderController(settings);
        _controller.PrepareRecording();
        if (!_controller.StartRecording())
        {
            _controller = null;
            Status = "녹화를 시작하지 못했어요 (콘솔 확인).";
            return false;
        }

        Status = $"녹화 중: {_name}";
        return true;
    }

    public static void Stop()
    {
        if (_controller == null)
        {
            return;
        }

        if (_controller.IsRecording())
        {
            _controller.StopRecording();
        }

        _controller = null;
        Pending.Add(($"{Folder}/{_name}.mp4", _class, _slot, EditorApplication.timeSinceStartup + 1.0));
        Status = $"저장 중: {_name}";
    }

    // 파일이 다 써지면 가져와서 SkillPreviews의 그 칸에 넣는다
    private static void ImportFinished()
    {
        for (int i = Pending.Count - 1; i >= 0; i--)
        {
            (string path, ClassType type, SkillSlot slot, double readyAt) = Pending[i];
            if (EditorApplication.timeSinceStartup < readyAt || !File.Exists(path))
            {
                continue;
            }

            Pending.RemoveAt(i);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            VideoClip clip = AssetDatabase.LoadAssetAtPath<VideoClip>(path);
            SkillPreviewData data = Data;
            if (clip == null || data == null)
            {
                Status = $"가져오지 못했어요: {path}";
                continue;
            }

            var so = new SerializedObject(data);
            SerializedProperty entries = so.FindProperty("_entries");
            int found = -1;
            for (int e = 0; e < entries.arraySize; e++)
            {
                SerializedProperty entry = entries.GetArrayElementAtIndex(e);
                if (entry.FindPropertyRelative("Class").intValue == (int)type && entry.FindPropertyRelative("Slot").intValue == (int)slot)
                {
                    found = e;
                    break;
                }
            }

            if (found < 0)
            {
                found = entries.arraySize;
                entries.InsertArrayElementAtIndex(found);
                entries.GetArrayElementAtIndex(found).FindPropertyRelative("Class").intValue = (int)type;
                entries.GetArrayElementAtIndex(found).FindPropertyRelative("Slot").intValue = (int)slot;
            }

            entries.GetArrayElementAtIndex(found).FindPropertyRelative("Clip").objectReferenceValue = clip;
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssetIfDirty(data);
            Status = $"저장함: {ClassName(type)} {UI_SkillSlot.KeyName(slot)}";
        }
    }

    public static string ClassName(ClassType type)
    {
        return type switch
        {
            ClassType.Berserker => "광전사",
            ClassType.Crossbow => "쌍석궁",
            ClassType.Mage => "메이지",
            _ => type.ToString(),
        };
    }
}
