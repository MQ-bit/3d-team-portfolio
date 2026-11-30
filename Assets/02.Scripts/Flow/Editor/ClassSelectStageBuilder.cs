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
/// 떨어진 세 봉인실 (11/27): 게임 속 감옥(Jail_Standalone) 셋을 복도 없이 어둠 속에 떨어뜨려 놓고, 감옥마다 앞에 작은 방
/// (바닥·양옆 벽·횃불·소품, 방마다 다르게)을 붙인다. 방 사이는 어둠이라 던전 곳곳의 떨어진 방을 한 화면에 모아 본 것처럼 보인다.
/// 칸마다 위에서 비추는 조명. 캐릭터는 실행할 때 ClassSelectStage가 세운다.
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
    private const string GuardModelPath = "Assets/08.Assets/Skeletons/characters/fbx/Skeleton_Warrior.fbx";
    private const string GeneralClipsPath = "Assets/08.Assets/Skeletons/Animations/fbx/Rig_Medium/Rig_Medium_General.fbx";
    private const string MoveClipsPath = "Assets/08.Assets/Skeletons/Animations/fbx/Rig_Medium/Rig_Medium_MovementBasic.fbx";

    // 11/27: 세 봉인실은 던전 곳곳에 떨어져 있다 (컨셉 기획서 2장). 복도로 잇지 않고, 따로 된 작은 방 셋을 어둠 속에 띄운다.
    // 양옆 방은 조금 앞으로 나와 카메라 쪽으로 살짝 돈다. 방 사이는 바닥·벽이 없는 어둠이고, 방마다 바닥·소품·불빛 색이 다르다.
    private static readonly Vector3[] RoomPositions = { new(-8.3f, 0f, 0.2f), new(0f, 0f, 2.4f), new(8.3f, 0f, 0.2f) };
    private static readonly Vector3 CameraPosition = new(0f, 3.3f, -13.4f);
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
        GameObject jailPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(JailPath);
        var slots = new List<(ClassType type, Jail jail, Light spot)>();
        for (int i = 0; i < Order.Length; i++)
        {
            // 감옥 앞(+X)이 카메라를 똑바로 보게 돌린다 (옆 방도 안이 들여다보이게)
            Vector3 toCamera = CameraPosition - RoomPositions[i];
            float yaw = Mathf.Atan2(-toCamera.z, toCamera.x) * Mathf.Rad2Deg;   // 감옥 +X = (cos, -sin)
            GameObject jailObject = Place(jailPrefab, root, RoomPositions[i], yaw);
            jailObject.name = "Cell_" + Order[i];
            BuildRoom(jailObject.transform, kit, i);
            Light spot = BuildSpot(root, jailObject.transform, Order[i], i);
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
        ClassSelectStory story = BuildStory(root, stage, screen, camera);
        if (screen != null)
        {
            var screenSerialized = new SerializedObject(screen);
            screenSerialized.FindProperty("_stage").objectReferenceValue = stage;
            screenSerialized.FindProperty("_story").objectReferenceValue = story;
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

    // 방마다 다른 바닥·소품·횃불 색 (감옥 기준 좌표: 앞 = +X, 옆 = ±Z. 감옥 상자는 ±2.5, 방 바닥은 그 앞 2.5 ~ 6.5)
    private static readonly string[] RoomFloors = { "floor_dirt_large.fbx", "floor_tile_large.fbx", "floor_wood_large_dark.fbx" };
    private static readonly Color[] RoomTorchColors = { new(1f, 0.55f, 0.3f), new(1f, 0.78f, 0.45f), new(0.6f, 0.55f, 1f) };
    private static readonly (string asset, Vector3 position, float yaw)[][] RoomProps =
    {
        // 광전사: 흙바닥, 짚 침대, 부서진 칼과 방패, 통 (소품은 창살을 가리지 않게 양옆 벽에 붙이고, 문 왼쪽 앞 봉인석 자리는 비운다)
        new[]
        {
            ("bed_floor.fbx", new Vector3(3.6f, 0f, 1.7f), 0f),
            ("sword_shield_broken.fbx", new Vector3(5.0f, 0f, 2.05f), 60f),
            ("barrel_small.fbx", new Vector3(5.7f, 0f, -2.05f), 0f),
        },
        // 쌍석궁(Ranger): 돌바닥, 쌓인 상자, 술통
        new[]
        {
            ("crates_stacked.fbx", new Vector3(3.4f, 0f, 1.9f), 90f),
            ("box_small.fbx", new Vector3(5.3f, 0f, 2.0f), 15f),
            ("stool.fbx", new Vector3(5.8f, 0f, -2.0f), 30f),
        },
        // 메이지: 어두운 나무 바닥, 초가 놓인 선반, 세 갈래 초, 병
        new[]
        {
            ("shelf_small_candles.fbx", new Vector3(3.5f, 0f, 2.2f), 180f),
            ("candle_triple.fbx", new Vector3(5.3f, 0f, 2.05f), 0f),
            ("bottle_A_green.fbx", new Vector3(5.7f, 0f, -2.1f), 0f),
        },
    };

    // 감옥 앞에 작은 방을 붙인다: 바닥 한 장, 양옆 벽, 벽 횃불, 소품. 방 밖은 아무것도 없어 어둠으로 끊긴다
    private static void BuildRoom(Transform jail, DungeonKit kit, int index)
    {
        Transform room = new GameObject("Room").transform;
        room.SetParent(jail, false);
        GameObject wall = kit != null ? kit.Wall : null;
        GameObject torch = kit != null ? kit.Torch : null;

        PlaceLocal(Spawn(PiecePath + RoomFloors[index], room, Vector3.zero, 0f), new Vector3(4.5f, 0f, 0f), 0f);
        foreach (float side in new[] { -1f, 1f })
        {
            PlaceLocal(Place(wall, room, Vector3.zero, 0f), new Vector3(4.5f, 0f, 2.5f * side), side > 0f ? 180f : 0f);
            GameObject placed = PlaceLocal(Place(torch, room, Vector3.zero, 0f), new Vector3(3.3f, 2.5f, 2.2f * side), side > 0f ? 180f : 0f);
            if (placed != null)
            {
                foreach (Light light in placed.GetComponentsInChildren<Light>())
                {
                    light.color = RoomTorchColors[index];
                }
            }
        }

        foreach ((string asset, Vector3 position, float yaw) in RoomProps[index])
        {
            PlaceLocal(Spawn(PiecePath + asset, room, Vector3.zero, 0f), position, yaw);
        }
    }

    private static GameObject PlaceLocal(GameObject placed, Vector3 localPosition, float localYaw)
    {
        if (placed != null)
        {
            placed.transform.localPosition = localPosition;
            placed.transform.localRotation = Quaternion.Euler(0f, localYaw, 0f);
        }

        return placed;
    }

    // 이야기 연출 (11/27, 옛 오프닝을 대신한다): 봉인실을 청소하는 해골 경비병, 자막·카메라 연출 (컨셉 기획서 2장)
    private static ClassSelectStory BuildStory(Transform root, ClassSelectStage stage, ClassSelectScreen screen, Camera camera)
    {
        var guard = new GameObject("Guard");
        guard.transform.SetParent(root, false);
        GameObject model = Spawn(GuardModelPath, guard.transform, Vector3.zero, 0f);
        Animator animator = null;
        if (model != null)
        {
            model.name = "Skeleton_Warrior";
            animator = model.GetComponent<Animator>();
            if (animator == null)
            {
                animator = model.AddComponent<Animator>();
            }

            animator.runtimeAnimatorController = null;
            animator.applyRootMotion = false;
            Spawn(PiecePath + "keyring.fbx", model.transform, new Vector3(0.3f, 0.85f, 0.05f), 90f).transform.localScale = Vector3.one * 0.4f;
        }

        guard.SetActive(false);

        ClassSelectStory story = root.gameObject.AddComponent<ClassSelectStory>();
        var serialized = new SerializedObject(story);
        serialized.FindProperty("_stage").objectReferenceValue = stage;
        serialized.FindProperty("_screen").objectReferenceValue = screen;
        serialized.FindProperty("_camera").objectReferenceValue = camera;
        serialized.FindProperty("_guard").objectReferenceValue = guard.transform;
        serialized.FindProperty("_guardAnimator").objectReferenceValue = animator;
        serialized.FindProperty("_guardWalk").objectReferenceValue = Clip(MoveClipsPath, "Walking_A");
        serialized.FindProperty("_guardIdle").objectReferenceValue = Clip(GeneralClipsPath, "Idle_B");
        serialized.FindProperty("_guardWipe").objectReferenceValue = Clip(GeneralClipsPath, "Interact");
        serialized.FindProperty("_guardFlinch").objectReferenceValue = Clip(GeneralClipsPath, "Hit_A");
        serialized.FindProperty("_guardRun").objectReferenceValue = Clip(MoveClipsPath, "Running_A");
        serialized.ApplyModifiedPropertiesWithoutUndo();
        return story;
    }

    private static AnimationClip Clip(string path, string name)
    {
        foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
        {
            if (asset is AnimationClip clip && clip.name == name)
            {
                return clip;
            }
        }

        Debug.LogWarning($"[ClassSelectStageBuilder] {path}에 {name} 클립이 없습니다.");
        return null;
    }

    // 감옥 안 천장 쪽에서 캐릭터를 비추는 조명 (창살 벽에 막히지 않게 안쪽에 둔다. ClassSelectStage가 세기를 바꾼다). 방마다 빛 색이 조금 다르다
    private static readonly Color[] CellLightColors = { new(1f, 0.75f, 0.55f), new(1f, 0.86f, 0.66f), new(0.8f, 0.76f, 1f) };

    private static Light BuildSpot(Transform root, Transform jail, ClassType type, int index)
    {
        Light light = new GameObject("CellLight_" + type).AddComponent<Light>();
        light.transform.SetParent(root, false);
        light.type = LightType.Point;
        light.color = CellLightColors[index];
        light.range = 5.5f;
        light.intensity = 0.8f;
        light.shadows = LightShadows.None;
        light.transform.position = jail.TransformPoint(new Vector3(0.4f, 3f, 0f));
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
        camera.fieldOfView = 55f;
        camera.nearClipPlane = 0.1f;
        camera.farClipPlane = 60f;
        Vector3 position = CameraPosition;
        camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(new Vector3(0f, 1.6f, -0.5f) - position));
        if (camera.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>() is { } data)
        {
            data.renderPostProcessing = true;
        }

        return camera;
    }
}
