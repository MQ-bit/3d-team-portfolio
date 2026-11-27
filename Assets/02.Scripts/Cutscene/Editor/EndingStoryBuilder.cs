using System.Linq;
using BoneBreaker;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 엔딩 씬에 해골 이야기(EndingSkeletons)와 후일담 자막(EndingEpilogue)을 넣고 내용을 채운다 (11/27 송재현).
/// 메뉴: BoneBreaker/Cutscene/Setup Ending Skeleton Story. 엔딩 씬을 다시 만들지 않고 이 두 가지만 덮어쓴다 (손본 씬 설정을 지키려고).
/// 시각은 EndingSceneBuilder의 시간표(공격 3.35초·문 부숨 3.97초·나가기 6초)에 맞춘다. 좌표는 같은 기준(문은 z 8 가운데)이다.
/// 대사·시각·자리는 모두 연출 값이다.
/// </summary>
public static class EndingStoryBuilder
{
    private const string ScenePath = "Assets/01.Scenes/Ending.unity";
    private const string GuardPrefab = "Assets/03.Prefabs/Enemy/Minion.prefab";
    private const string RookiePrefab = "Assets/03.Prefabs/Enemy/Minion_Spear.prefab";
    private const string ClipRoot = "Assets/08.Assets/Character_Animations/Animations/fbx/Rig_Medium/";
    private const string Special = ClipRoot + "Rig_Medium_Special.fbx";
    private const string General = ClipRoot + "Rig_Medium_General.fbx";
    private const string Melee = ClipRoot + "Rig_Medium_CombatMelee.fbx";
    private const string Simulation = ClipRoot + "Rig_Medium_Simulation.fbx";

    private const float AttackStart = 3.35f;
    private const float SmashTime = 3.97f;

    private static readonly string[] EpilogueLines =
    {
        "문지기 해골은 은퇴 전날 시말서를 썼다. 사유: 문 파손 (본인 포함).",
        "탈옥수들은 자유를 얻었다. 해골들은… 야근을 얻었다.",
    };

    private const string KillsLine = "이번 탈출에 휘말린 해골 {0}구. 대부분 갈비뼈가 바뀌어 조립됐다.";

    [MenuItem("BoneBreaker/Cutscene/Setup Ending Skeleton Story")]
    public static void Setup()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogError("[EndingStoryBuilder] 플레이 중에는 쓸 수 없습니다.");
            return;
        }

        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            scene = EditorSceneManager.OpenScene(ScenePath);
        }

        CutscenePlayer player = Object.FindFirstObjectByType<CutscenePlayer>();
        EndingResultScreen result = Object.FindFirstObjectByType<EndingResultScreen>();
        if (player == null)
        {
            Debug.LogError("[EndingStoryBuilder] 엔딩 씬에 CutscenePlayer가 없습니다.");
            return;
        }

        GameObject root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "EndingStory");
        if (root == null)
        {
            root = new GameObject("EndingStory");
        }

        root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        if (!root.TryGetComponent(out EndingSkeletons skeletons))
        {
            skeletons = root.AddComponent<EndingSkeletons>();
        }

        if (!root.TryGetComponent(out EndingEpilogue epilogue))
        {
            epilogue = root.AddComponent<EndingEpilogue>();
        }

        FillSkeletons(new SerializedObject(skeletons), player);
        FillEpilogue(new SerializedObject(epilogue), player);
        if (result != null)
        {
            var so = new SerializedObject(result);
            so.FindProperty("_epilogue").objectReferenceValue = epilogue;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[EndingStoryBuilder] 엔딩 해골 이야기와 후일담을 채웠습니다.");
    }

    private static void FillSkeletons(SerializedObject so, CutscenePlayer player)
    {
        so.FindProperty("_player").objectReferenceValue = player;
        SerializedProperty actors = so.FindProperty("_actors");
        actors.arraySize = 2;

        // 문지기: 문 바로 앞에서 일행을 막아서다가 문과 함께 오른쪽 벽가(신입 옆)로 날아간다
        SetActor(actors.GetArrayElementAtIndex(0), "Guard", GuardPrefab, new Vector3(0.75f, 0f, 7.15f), 180f, 2.2f,
            Beat(0f, Special, "Skeletons_Idle", true),
            Beat(2.0f, Melee, "Melee_Block", true, "저 내일 은퇴란 말이에요!"),
            Beat(SmashTime, Special, "Skeletons_Death", false, null, new Vector3(1.9f, 0f, 7.75f), 0.5f, 0.9f, 200f));

        // 신입: 문 오른쪽 벽가에 앉아 땡땡이치다가 선배가 옆으로 날아오자 벌떡 일어나고,
        // 선배 쪽으로 돌아앉아 풀썩 주저앉은 채 일행이 나가는 걸 지켜본다
        // (왼쪽은 일행에, 앞쪽은 다가오는 카메라에 가려서 벽가에 둔다)
        var rookieAt = new Vector3(2.9f, 0f, 7.55f);
        SetActor(actors.GetArrayElementAtIndex(1), "Rookie", RookiePrefab, rookieAt, 200f, 2.0f,
            Beat(0f, Simulation, "Sit_Floor_Idle", true),
            Beat(SmashTime + 0.3f, Simulation, "Sit_Floor_StandUp", false, "선배애애애!!"),
            Beat(SmashTime + 1.4f, Simulation, "Sit_Floor_Down", false, null, rookieAt, 0.4f, 0f, 80f),
            Beat(SmashTime + 2.4f, Simulation, "Sit_Floor_Idle", true));

        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void FillEpilogue(SerializedObject so, CutscenePlayer player)
    {
        so.FindProperty("_player").objectReferenceValue = player;
        SerializedProperty lines = so.FindProperty("_lines");
        lines.arraySize = EpilogueLines.Length;
        for (int i = 0; i < EpilogueLines.Length; i++)
        {
            lines.GetArrayElementAtIndex(i).stringValue = EpilogueLines[i];
        }

        so.FindProperty("_killsLine").stringValue = KillsLine;
        so.FindProperty("_killsLineIndex").intValue = 0;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private struct BeatInfo
    {
        public float Time;
        public AnimationClip Clip;
        public bool Loop;
        public string Line;
        public Vector3 MoveTo;
        public float MoveSeconds;
        public float Hop;
        public float Spin;
    }

    private static BeatInfo Beat(float time, string fbx, string clip, bool loop, string line = null,
                                 Vector3 moveTo = default, float moveSeconds = 0f, float hop = 0f, float spin = 0f)
    {
        return new BeatInfo
        {
            Time = time,
            Clip = fbx != null ? LoadClip(fbx, clip) : null,
            Loop = loop,
            Line = line ?? string.Empty,
            MoveTo = moveTo,
            MoveSeconds = moveSeconds,
            Hop = hop,
            Spin = spin,
        };
    }

    private static void SetActor(SerializedProperty actor, string name, string prefabPath, Vector3 position, float yaw, float bubbleSeconds,
                                 params BeatInfo[] beats)
    {
        actor.FindPropertyRelative("Name").stringValue = name;
        actor.FindPropertyRelative("Prefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        actor.FindPropertyRelative("Position").vector3Value = position;
        actor.FindPropertyRelative("Yaw").floatValue = yaw;
        actor.FindPropertyRelative("BubbleSeconds").floatValue = bubbleSeconds;
        SerializedProperty list = actor.FindPropertyRelative("Beats");
        list.arraySize = beats.Length;
        for (int i = 0; i < beats.Length; i++)
        {
            SerializedProperty beat = list.GetArrayElementAtIndex(i);
            beat.FindPropertyRelative("Time").floatValue = beats[i].Time;
            beat.FindPropertyRelative("Clip").objectReferenceValue = beats[i].Clip;
            beat.FindPropertyRelative("Loop").boolValue = beats[i].Loop;
            beat.FindPropertyRelative("Line").stringValue = beats[i].Line;
            beat.FindPropertyRelative("MoveTo").vector3Value = beats[i].MoveTo;
            beat.FindPropertyRelative("MoveSeconds").floatValue = beats[i].MoveSeconds;
            beat.FindPropertyRelative("Hop").floatValue = beats[i].Hop;
            beat.FindPropertyRelative("Spin").floatValue = beats[i].Spin;
        }
    }

    private static AnimationClip LoadClip(string fbx, string clipName)
    {
        AnimationClip clip = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>().FirstOrDefault(c => c.name == clipName);
        if (clip == null)
        {
            Debug.LogWarning($"[EndingStoryBuilder] 클립이 없습니다: {fbx} / {clipName}");
        }

        return clip;
    }
}
