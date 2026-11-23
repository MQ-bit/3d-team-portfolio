using System.Collections.Generic;
using BoneBreaker;
using BoneBreaker.Generation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using static CutsceneBuilderUtility;

/// <summary>
/// 3D 직업 선택 무대를 ClassSelect 씬에 만든다 (11/23). 메뉴: BoneBreaker/Cutscene/Build Class Select Stage.
/// 감옥 복도: 게임 속 감옥(Jail_Standalone) 세 칸이 나란히 있고, 그 앞 복도에서 카메라가 감옥을 본다.
/// 칸 사이 기둥에 횃불, 칸마다 위에서 비추는 조명. 캐릭터는 실행할 때 ClassSelectStage가 세운다.
/// 다시 누르면 이전 무대(ClassSelectStage 오브젝트)를 지우고 새로 만든다. Canvas·ClassSelectScreen은 그대로 둔다.
/// 배치 값은 모두 연출 값이다.
/// </summary>
public static class ClassSelectStageBuilder
{
    private const string ScenePath = "Assets/01.Scenes/ClassSelect.unity";
    private const string KitPath = "Assets/06.ScriptableObjects/Dungeon/DungeonKit.asset";
    private const string JailPath = "Assets/03.Prefabs/Flow/Jail_Standalone.prefab";
    private const string ClassPrefabsPath = "Assets/06.ScriptableObjects/Flow/ClassPrefabs.asset";
    private const string PiecePath = "Assets/08.Assets/Dungeon_Pack/Assets/fbx(unity)/";
    private const string SoundManagerPath = "Assets/03.Prefabs/Sound/SoundManager.prefab";
    private const string VolumeProfilePath = "Assets/03.Prefabs/SkillTestMap/VP_DarkDungeon.asset";
    private const string RootName = "ClassSelectStage";

    private const float CellSpacing = 5f;      // 감옥 칸 사이 (감옥 폭 5m)
    private const float JailYaw = 90f;         // 감옥 앞(+X)이 카메라(-Z)를 보게
    private static readonly ClassType[] Order = { ClassType.Berserker, ClassType.Crossbow, ClassType.Mage };

    [MenuItem("BoneBreaker/Cutscene/Build Class Select Stage")]
    public static void Build()
    {
        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        foreach (GameObject go in scene.GetRootGameObjects())
        {
            if (go.name == RootName || go.name == "StageLighting")
            {
                Object.DestroyImmediate(go);
            }
        }

        SetupLighting();
        DungeonKit kit = AssetDatabase.LoadAssetAtPath<DungeonKit>(KitPath);
        Transform root = new GameObject(RootName).transform;
        BuildCorridor(root, kit);

        GameObject jailPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(JailPath);
        var slots = new List<(ClassType type, Jail jail, Light spot)>();
        for (int i = 0; i < Order.Length; i++)
        {
            float x = (i - 1) * CellSpacing;
            GameObject jailObject = Place(jailPrefab, root, new Vector3(x, 0f, 0f), JailYaw);
            jailObject.name = "Cell_" + Order[i];
            Light spot = BuildSpot(root, x, Order[i]);
            slots.Add((Order[i], jailObject.GetComponent<Jail>(), spot));
        }

        Camera camera = SetupCamera(scene);

        if (AssetDatabase.LoadAssetAtPath<GameObject>(SoundManagerPath) is GameObject soundManager && Object.FindFirstObjectByType<SoundManager>() == null)
        {
            PrefabUtility.InstantiatePrefab(soundManager, root);
        }

        ClassSelectStage stage = root.gameObject.AddComponent<ClassSelectStage>();
        var serialized = new SerializedObject(stage);
        serialized.FindProperty("_classPrefabs").objectReferenceValue = AssetDatabase.LoadAssetAtPath<ClassPrefabs>(ClassPrefabsPath);
        serialized.FindProperty("_camera").objectReferenceValue = camera;
        serialized.FindProperty("_pickMask").intValue = LayerMask.GetMask("Interactable");
        SerializedProperty slotArray = serialized.FindProperty("_slots");
        slotArray.arraySize = slots.Count;
        for (int i = 0; i < slots.Count; i++)
        {
            SerializedProperty element = slotArray.GetArrayElementAtIndex(i);
            element.FindPropertyRelative("Class").enumValueIndex = (int)slots[i].type;
            element.FindPropertyRelative("Jail").objectReferenceValue = slots[i].jail;
            element.FindPropertyRelative("Spot").objectReferenceValue = slots[i].spot;
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();

        ClassSelectScreen screen = Object.FindFirstObjectByType<ClassSelectScreen>();
        if (screen != null)
        {
            var screenSerialized = new SerializedObject(screen);
            screenSerialized.FindProperty("_stage").objectReferenceValue = stage;
            screenSerialized.ApplyModifiedPropertiesWithoutUndo();
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[ClassSelectStageBuilder] 3D 직업 선택 무대를 만들었습니다: " + ScenePath);
    }

    private static void SetupLighting()
    {
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.07f, 0.07f, 0.1f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.02f, 0.02f, 0.03f);
        RenderSettings.fogStartDistance = 14f;
        RenderSettings.fogEndDistance = 30f;

        Transform lighting = new GameObject("StageLighting").transform;
        Light moon = new GameObject("MoonLight").AddComponent<Light>();
        moon.transform.SetParent(lighting, false);
        moon.type = LightType.Directional;
        moon.color = new Color(0.55f, 0.62f, 0.9f);
        moon.intensity = 0.18f;
        moon.shadows = LightShadows.Soft;
        moon.transform.rotation = Quaternion.Euler(50f, 200f, 0f);

        if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath) is VolumeProfile profile)
        {
            Volume volume = new GameObject("PostProcess").AddComponent<Volume>();
            volume.transform.SetParent(lighting, false);
            volume.isGlobal = true;
            volume.sharedProfile = profile;
        }
    }

    // 복도 바닥·벽, 칸 사이 기둥과 횃불, 소품
    private static void BuildCorridor(Transform root, DungeonKit kit)
    {
        GameObject floor = kit != null && kit.Floors != null && kit.Floors.Length > 0 ? kit.Floors[0] : null;
        GameObject wall = kit != null ? kit.Wall : null;
        GameObject torch = kit != null ? kit.Torch : null;

        for (float x = -10f; x <= 10f; x += 4f)
        {
            for (float z = -10f; z <= 2f; z += 4f)
            {
                Place(floor, root, new Vector3(x, 0f, z), 0f);
            }
        }

        // 감옥 줄 양 끝 벽, 감옥 위로 보이는 뒷벽
        Place(wall, root, new Vector3(-8.5f, 0f, 0f), 90f);
        Place(wall, root, new Vector3(8.5f, 0f, 0f), 270f);
        for (float x = -10f; x <= 10f; x += 4f)
        {
            Place(wall, root, new Vector3(x, 0f, 3f), 180f);
        }

        // 칸 사이 기둥 + 횃불 (복도 쪽)
        foreach (float x in new[] { -CellSpacing * 1.5f, -CellSpacing * 0.5f, CellSpacing * 0.5f, CellSpacing * 1.5f })
        {
            Spawn(PiecePath + "pillar.fbx", root, new Vector3(x, 0f, -2.1f), 0f);
            Place(torch, root, new Vector3(x, 2.6f, -2.8f), 180f);
        }

        // 복도 소품: 경비 탁자, 통, 쇠사슬 대신 열쇠 꾸러미
        Spawn(PiecePath + "table_small.fbx", root, new Vector3(-6.8f, 0f, -6.5f), 20f);
        Spawn(PiecePath + "stool.fbx", root, new Vector3(-5.6f, 0f, -6.9f), 60f);
        Spawn(PiecePath + "candle_lit.fbx", root, new Vector3(-6.8f, 1.05f, -6.5f), 0f);
        Spawn(PiecePath + "barrel_small_stack.fbx", root, new Vector3(7f, 0f, -6.2f), 0f);
        Spawn(PiecePath + "barrel_large.fbx", root, new Vector3(6.2f, 0f, -7.6f), 30f);
        Spawn(PiecePath + "keyring_hanging.fbx", root, new Vector3(-8.2f, 2.2f, -4f), 90f);
    }

    // 감옥 안 천장 쪽에서 캐릭터를 비추는 조명 (창살 벽에 막히지 않게 안쪽에 둔다. ClassSelectStage가 세기를 바꾼다)
    private static Light BuildSpot(Transform root, float x, ClassType type)
    {
        Light light = new GameObject("CellLight_" + type).AddComponent<Light>();
        light.transform.SetParent(root, false);
        light.type = LightType.Point;
        light.color = new Color(1f, 0.82f, 0.6f);
        light.range = 5.5f;
        light.intensity = 0.8f;
        light.shadows = LightShadows.None;
        light.transform.position = new Vector3(x, 3f, -0.4f);
        return light;
    }

    private static Camera SetupCamera(Scene scene)
    {
        Camera camera = null;
        foreach (GameObject go in scene.GetRootGameObjects())
        {
            if (go.TryGetComponent(out Camera found))
            {
                camera = found;
                break;
            }
        }

        if (camera == null)
        {
            camera = new GameObject("Main Camera").AddComponent<Camera>();
            camera.tag = "MainCamera";
        }

        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.02f, 0.02f, 0.03f);
        camera.fieldOfView = 40f;
        camera.nearClipPlane = 0.1f;
        camera.farClipPlane = 60f;
        var position = new Vector3(0f, 3.1f, -13.5f);
        camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(new Vector3(0f, 1.6f, 0f) - position));
        if (camera.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>() is { } data)
        {
            data.renderPostProcessing = true;
        }

        return camera;
    }
}
