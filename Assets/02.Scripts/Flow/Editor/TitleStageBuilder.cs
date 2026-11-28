using BoneBreaker;
using BoneBreaker.Generation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using static CutsceneBuilderUtility;

/// <summary>
/// 타이틀 3D 배경 무대를 만든다 (11/28 송재현). 직업 선택·던전과 같은 던전 조각·횃불·조명·후처리로
/// 해골 보초가 지키는 닫힌 성문 앞 홀을 깔고, 타이틀 UI(TitleScreen)를 그 위에 반투명하게 얹는다.
/// 메뉴: BoneBreaker/타이틀 무대 만들기. 이미 있으면 지우고 다시 만든다. 배치·조명 값은 모두 연출 값이다.
/// </summary>
public static class TitleStageBuilder
{
    private const string ScenePath = "Assets/01.Scenes/Title.unity";
    private const string KitPath = "Assets/06.ScriptableObjects/Dungeon/DungeonKit.asset";
    private const string PiecePath = "Assets/08.Assets/Dungeon_Pack/Assets/fbx(unity)/";
    private const string SkeletonPath = "Assets/08.Assets/Skeletons/characters/fbx/";
    private const string GeneralClipsPath = "Assets/08.Assets/Skeletons/Animations/fbx/Rig_Medium/Rig_Medium_General.fbx";
    private const string BrazierPath = "Assets/03.Prefabs/Dungeon/Brazier_Lit.prefab";
    private const string VolumeProfilePath = "Assets/03.Prefabs/SkillTestMap/VP_DarkDungeon.asset";
    private const string RootName = "TitleStage";

    private static readonly Vector3 CameraPosition = new(0f, 3.4f, -7.5f);
    private static readonly Vector3 CameraLook = new(0f, 2.0f, 6f);

    [MenuItem("BoneBreaker/타이틀 무대 만들기")]
    public static void Build()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            if (scene.isDirty && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            scene = EditorSceneManager.OpenScene(ScenePath);
        }

        foreach (GameObject go in scene.GetRootGameObjects())
        {
            if (go.name == RootName || go.name == "StageLighting")
            {
                Object.DestroyImmediate(go);
            }
        }

        var root = new GameObject(RootName).transform;
        DungeonKit kit = AssetDatabase.LoadAssetAtPath<DungeonKit>(KitPath);
        SetupLighting();
        BuildHall(root, kit);
        BuildGuards(root);
        SetupCamera(scene);
        SetupTitleScreen();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[TitleStageBuilder] 타이틀 무대를 만들었습니다: " + ScenePath);
    }

    private static void SetupLighting()
    {
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.07f, 0.07f, 0.1f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.02f, 0.02f, 0.03f);
        RenderSettings.fogStartDistance = 12f;
        RenderSettings.fogEndDistance = 26f;

        Transform lighting = new GameObject("StageLighting").transform;
        Light moon = new GameObject("MoonLight").AddComponent<Light>();
        moon.transform.SetParent(lighting, false);
        moon.type = LightType.Directional;
        moon.color = new Color(0.55f, 0.62f, 0.9f);
        moon.intensity = 0.15f;
        moon.shadows = LightShadows.Soft;
        moon.transform.rotation = Quaternion.Euler(50f, 200f, 0f);

        // 성문 너머에서 새어 나오는 보랏빛 (봉인의 빛, 직업 선택 메이지 방과 같은 색)
        Light seal = new GameObject("SealGlow").AddComponent<Light>();
        seal.transform.SetParent(lighting, false);
        seal.type = LightType.Point;
        seal.color = new Color(0.62f, 0.45f, 1f);
        seal.intensity = 6f;
        seal.range = 7f;
        seal.transform.position = new Vector3(0f, 2.2f, 9.2f);

        if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath) is VolumeProfile profile)
        {
            Volume volume = new GameObject("PostProcess").AddComponent<Volume>();
            volume.transform.SetParent(lighting, false);
            volume.isGlobal = true;
            volume.sharedProfile = profile;
        }
    }

    // 바닥 5×4장, 뒤 벽 가운데에 닫힌 아치 성문, 양옆 벽, 기둥·깃발·횃불·화로·잔해
    private static void BuildHall(Transform root, DungeonKit kit)
    {
        Transform hall = new GameObject("Hall").transform;
        hall.SetParent(root, false);
        for (int x = -2; x <= 2; x++)
        {
            for (int z = -1; z <= 2; z++)
            {
                string floor = (x == 0 && z == 1) ? "floor_tile_big_grate.fbx" : z >= 1 && Mathf.Abs(x) == 2 ? "floor_tile_large_rocks.fbx" : "floor_tile_large.fbx";   // 앞줄은 깨끗하게
                Spawn(PiecePath + floor, hall, new Vector3(x * 4f, 0f, z * 4f), 0f);
            }
        }

        // 뒤 벽 (z = 10): 가운데 성문
        for (int x = -2; x <= 2; x++)
        {
            string wall = x == 0 ? "wall_archedwindow_gated.fbx" : x == -1 ? "wall_cracked.fbx" : "wall.fbx";
            Spawn(PiecePath + wall, hall, new Vector3(x * 4f, 0f, 10f), 0f);
        }

        // 양옆 벽 (x = ±10)
        foreach (float side in new[] { -1f, 1f })
        {
            for (int z = 0; z <= 2; z++)
            {
                Spawn(PiecePath + (z == 1 ? "wall_broken.fbx" : "wall.fbx"), hall, new Vector3(10f * side, 0f, z * 4f), 90f * side);
            }
        }

        // 성문 양옆 기둥과 깃발
        foreach (float side in new[] { -1f, 1f })
        {
            Spawn(PiecePath + "pillar_decorated.fbx", hall, new Vector3(2.4f * side, 0f, 9.3f), 0f);
            Spawn(PiecePath + "banner_patternA_red.fbx", hall, new Vector3(5.2f * side, 0f, 9.7f), 0f);
        }

        // 횃불: 뒤 벽과 양옆 벽
        GameObject torch = kit != null ? kit.Torch : null;
        if (torch != null)
        {
            foreach (float side in new[] { -1f, 1f })
            {
                Place(torch, hall, new Vector3(3.6f * side, 2.6f, 9.6f), 180f);
                Place(torch, hall, new Vector3(9.6f * side, 2.6f, 3f), -90f * side);
            }
        }

        // 화로 두 개 (성문 앞 길 양옆)
        if (AssetDatabase.LoadAssetAtPath<GameObject>(BrazierPath) is GameObject brazier)
        {
            Place(brazier, hall, new Vector3(-3.4f, 0f, 5.2f), 0f);
            Place(brazier, hall, new Vector3(3.4f, 0f, 5.2f), 0f);
        }

        // 잔해·소품: 버려진 무기, 통, 상자, 초
        (string asset, Vector3 position, float yaw)[] props =
        {
            ("rubble_large.fbx", new Vector3(-7.2f, 0f, 7.4f), 20f),
            ("rubble_half.fbx", new Vector3(8.4f, 0f, 8.4f), -30f),
            ("sword_shield_broken.fbx", new Vector3(-2.2f, 0f, 2.2f), 35f),
            ("barrel_small_stack.fbx", new Vector3(7.6f, 0f, 8.2f), 200f),
            ("crates_stacked.fbx", new Vector3(-8.2f, 0f, 3.6f), 80f),
            ("candle_triple.fbx", new Vector3(1.4f, 0f, 8.6f), 0f),
            ("candle_melted.fbx", new Vector3(-1.5f, 0f, 8.7f), 0f),
            ("chest.fbx", new Vector3(-6.4f, 0f, 8.6f), 160f),
        };
        foreach ((string asset, Vector3 position, float yaw) in props)
        {
            Spawn(PiecePath + asset, hall, position, yaw);
        }
    }

    // 성문을 지키는 해골 보초 (서 있는 자세로 굳힌다: 대기 동작 첫 장면을 입힌다)
    private static void BuildGuards(Transform root)
    {
        Transform guards = new GameObject("Guards").transform;
        guards.SetParent(root, false);
        AnimationClip idle = Clip("Idle_B");
        (string model, Vector3 position, float yaw, float sampleAt)[] list =
        {
            ("Skeleton_Warrior.fbx", new Vector3(-1.5f, 0f, 7.6f), 175f, 0f),
            ("Skeleton_Warrior.fbx", new Vector3(1.5f, 0f, 7.6f), 185f, 0.4f),
            ("Skeleton_Minion.fbx", new Vector3(-5.2f, 0f, 4.2f), 150f, 0.8f),
            ("Skeleton_Rogue.fbx", new Vector3(5.6f, 0f, 3.6f), 215f, 1.2f),
            ("Skeleton_Mage.fbx", new Vector3(6.4f, 0f, 7.2f), 200f, 0.2f),
        };
        foreach ((string model, Vector3 position, float yaw, float sampleAt) in list)
        {
            GameObject guard = Spawn(SkeletonPath + model, guards, position, yaw);
            if (idle != null)
            {
                idle.SampleAnimation(guard, sampleAt);
            }
        }
    }

    private static AnimationClip Clip(string name)
    {
        foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(GeneralClipsPath))
        {
            if (asset is AnimationClip clip && clip.name == name)
            {
                return clip;
            }
        }

        return null;
    }

    private static void SetupCamera(Scene scene)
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
        camera.fieldOfView = 50f;
        camera.nearClipPlane = 0.1f;
        camera.farClipPlane = 60f;
        camera.transform.SetPositionAndRotation(CameraPosition, Quaternion.LookRotation(CameraLook - CameraPosition));
        if (camera.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>() is { } data)
        {
            data.renderPostProcessing = true;
        }

        if (!camera.TryGetComponent(out TitleCameraDrift _))
        {
            camera.gameObject.AddComponent<TitleCameraDrift>();
        }
    }

    // 타이틀 UI 바탕을 비워 무대가 비치게 한다
    private static void SetupTitleScreen()
    {
        TitleScreen screen = Object.FindFirstObjectByType<TitleScreen>();
        if (screen == null)
        {
            return;
        }

        var serialized = new SerializedObject(screen);
        serialized.FindProperty("_overStage").boolValue = true;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }
}
