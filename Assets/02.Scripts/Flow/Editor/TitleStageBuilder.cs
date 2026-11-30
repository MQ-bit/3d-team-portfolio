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
/// 11/29: 악당이 풀려나기 전, 해골 군단의 평화로운 하루. 뒤 벽 앞에 게임 속·직업 선택과 같은 감옥(Jail_Standalone)이 봉인되어 있고,
/// 열쇠 꾸러미를 찬 해골 경비병(직업 선택 이야기의 그 경비병)이 감옥 앞 봉인석을 닦는다. 보초 둘이 감옥 양옆을 지키고,
/// 졸병(미니언)들은 수다를 떨고, 짐을 나르고, 졸고 있다. 감옥 안에는 플레이어(광전사)가 갇혀 있다.
/// 동작은 실행할 때 TitleStage가 반복한다. 게임에 없는 소품(보물 상자·상자 더미)은 뺐다.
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

        Transform root = new GameObject(RootName).transform;
        DungeonKit kit = AssetDatabase.LoadAssetAtPath<DungeonKit>(KitPath);
        SetupLighting();
        BuildHall(root, kit);
        BuildRoutine(root);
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
        seal.intensity = 3f;
        seal.range = 7f;
        seal.transform.position = new Vector3(0f, 1.6f, 7.6f);   // 감옥 안 (갇힌 악당의 기운)

        // 11/29: 앞에서 은은한 횃불빛을 비춘다 (뒤 횃불만으로는 해골들이 어둡다)
        Light key = new GameObject("FrontKeyLight").AddComponent<Light>();
        key.transform.SetParent(lighting, false);
        key.type = LightType.Point;
        key.color = new Color(1f, 0.72f, 0.48f);
        key.intensity = 2.5f;
        key.range = 13f;
        key.transform.position = new Vector3(0f, 4.5f, 0.5f);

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
            string wall = x == -1 ? "wall_cracked.fbx" : "wall.fbx";   // 11/29: 가운데 창문 문은 빼고 그 앞에 감옥을 둔다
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
            Spawn(PiecePath + "pillar_decorated.fbx", hall, new Vector3(3.1f * side, 0f, 9.3f), 0f);   // 감옥 양옆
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
            Place(brazier, hall, new Vector3(-6.6f, 0f, 8.6f), 0f);   // 직업을 가리지 않게 뒤 구석으로 (11/29)
            Place(brazier, hall, new Vector3(6.6f, 0f, 8.6f), 0f);
        }

        // 잔해·소품: 버려진 무기, 통, 상자, 초
        (string asset, Vector3 position, float yaw)[] props =
        {
            ("rubble_large.fbx", new Vector3(-7.2f, 0f, 7.4f), 20f),
            ("rubble_half.fbx", new Vector3(8.4f, 0f, 8.4f), -30f),
            ("barrel_small_stack.fbx", new Vector3(6.8f, 0f, 6.6f), 200f),   // 짐 나르는 해골 옆 (11/29)
        };
        foreach ((string asset, Vector3 position, float yaw) in props)
        {
            Spawn(PiecePath + asset, hall, position, yaw);
        }
    }

    // 평화로운 해골 군단: 자리·방향·동작. 자리는 홀 기준 (카메라는 -Z에서 +Z 성문 쪽을 본다). 연출 값이다
    private const string SpecialClipsPath = "Assets/08.Assets/Character_Animations/Animations/fbx/Rig_Medium/Rig_Medium_Special.fbx";

    private const string JailPath = "Assets/03.Prefabs/Flow/Jail_Standalone.prefab";
    private const string KeyringPath = PiecePath + "keyring.fbx";
    // 감옥 자리: 앞(+X, 창살)이 카메라(-Z)를 보게 yaw 90. 감옥 상자는 ±2.5m라 뒤 벽(z = 10) 바로 앞에 놓는다
    private static readonly Vector3 JailPosition = new(0f, 0f, 7.3f);
    private const float JailYaw = 90f;

    private static void BuildRoutine(Transform root)
    {
        Transform crew = new GameObject("Skeletons").transform;
        crew.SetParent(root, false);
        TitleStage stage = root.gameObject.AddComponent<TitleStage>();

        // 봉인된 감옥 (게임 속·직업 선택과 같은 프리팹, 봉인석·결계는 실행할 때 JailSeal이 만든다)
        Transform jail = null;
        if (AssetDatabase.LoadAssetAtPath<GameObject>(JailPath) is GameObject jailPrefab)
        {
            jail = Place(jailPrefab, root, JailPosition, JailYaw).transform;
            jail.name = "SealedJail";
        }

        AnimationClip idleA = Clip("Idle_A");
        AnimationClip idleB = Clip("Idle_B");
        AnimationClip wipe = Clip("Interact");
        AnimationClip carry = Clip("PickUp");
        AnimationClip idleLong = SpecialClip("Skeletons_Idle");
        AnimationClip doze = SpecialClip("Skeletons_Inactive_Standing_Pose");

        // 경비병: 봉인석 뒤(봉인석과 문 사이)에 서서 봉인석을 본다 (직업 선택 이야기와 같은 자리)
        Vector3 stone = jail != null ? jail.TransformPoint(JailSeal.StoneLocal) : new Vector3(-1.6f, 0f, 3.95f);
        Vector3 guardAt = jail != null ? jail.TransformPoint(JailSeal.StoneLocal + new Vector3(-0.6f, 0f, 0.75f)) : new Vector3(-0.85f, 0f, 4.55f);
        Vector3 toStone = stone - guardAt;
        float guardYaw = Mathf.Atan2(toStone.x, toStone.z) * Mathf.Rad2Deg;

        AnimationClip taunt = SpecialClip("Skeletons_Taunt");

        // 동작 → 쉬기(쉬는 동작, 최소~최대 초) → 동작을 번갈아 돈다 (11/29: 짧은 동작이 계속 되풀이돼 보이지 않게). 속도도 해골마다 다르게.
        // 짝(group이 같은 해골)은 한 박자로 움직인다: 한 마디 동안 role 0이 동작하면 role 1은 쉬고, 다음 마디는 반대 (TitleStage)
        //  1 청소: 경비병이 봉인석을 닦다가 잠깐 쉬고 다시 닦는다 (11/29: 감독 해골은 카메라에 잘 담기지 않아 뺐다)
        //  2 보초: 감옥 양옆 두 보초가 같은 박자로 선다
        //  3 수다: 한 졸병이 손짓하며 떠들면 다른 졸병은 듣고, 다음엔 반대로
        (string model, Vector3 position, float yaw, AnimationClip clip, float offset, bool loop, AnimationClip rest, Vector2 restSeconds, Vector2 speed, int group, int role)[] list =
        {
            ("Skeleton_Warrior.fbx", guardAt, guardYaw, wipe, 0f, true, idleB, new Vector2(3f, 4.5f), Vector2.one, 1, 0),                                // 봉인석을 닦는 경비병
            ("Skeleton_Warrior.fbx", new Vector3(-3.6f, 0f, 5.6f), 160f, idleLong, 0f, true, idleB, new Vector2(4f, 6f), Vector2.one, 2, 0),             // 감옥 양옆 보초
            ("Skeleton_Warrior.fbx", new Vector3(3.6f, 0f, 5.6f), 200f, idleLong, 0f, true, idleB, new Vector2(4f, 6f), Vector2.one, 2, 0),
            ("Skeleton_Minion.fbx", new Vector3(-5.4f, 0f, 3.6f), 56f, taunt, 0f, true, idleA, new Vector2(1.6f, 2.6f), Vector2.one, 3, 0),             // 졸병 둘: 마주 보고 수다
            ("Skeleton_Minion.fbx", new Vector3(-4.2f, 0f, 4.4f), 236f, taunt, 0f, true, idleA, new Vector2(1.6f, 2.6f), Vector2.one, 3, 1),
            ("Skeleton_Minion.fbx", new Vector3(5.9f, 0f, 5.2f), 50f, carry, 0.5f, true, idleLong, new Vector2(3.5f, 7f), new Vector2(0.85f, 0.95f), 0, 0), // 졸병: 통 더미에서 짐을 꺼낸다
            ("Skeleton_Minion.fbx", new Vector3(5.6f, 0f, 1.4f), 215f, doze, 0f, false, null, Vector2.zero, Vector2.one, 0, 0),                         // 졸병: 꾸벅꾸벅 존다 (멈춘 자세)
        };
        var actors = new System.Collections.Generic.List<(Animator animator, AnimationClip clip, float offset, AnimationClip rest, Vector2 restSeconds, Vector2 speed, int group, int role)>();
        for (int i = 0; i < list.Length; i++)
        {
            (string model, Vector3 position, float yaw, AnimationClip clip, float offset, bool loop, AnimationClip rest, Vector2 restSeconds, Vector2 speed, int group, int role) = list[i];
            GameObject skeleton = Spawn(SkeletonPath + model, crew, position, yaw);
            if (skeleton == null || clip == null)
            {
                continue;
            }

            if (i == 0)
            {
                skeleton.name = "Guard_Cleaner";
                Spawn(KeyringPath, skeleton.transform, new Vector3(0.3f, 0.85f, 0.05f), 90f).transform.localScale = Vector3.one * 0.4f;
            }

            clip.SampleAnimation(skeleton, offset * clip.length);
            if (!loop)
            {
                continue;
            }

            Animator animator = skeleton.GetComponentInChildren<Animator>();
            if (animator == null)
            {
                animator = skeleton.AddComponent<Animator>();
            }

            actors.Add((animator, clip, offset, rest, restSeconds, speed, group, role));
        }

        var serialized = new SerializedObject(stage);
        // 감옥에 갇힌 플레이어 (광전사). 모습은 실행할 때 TitleStage가 감옥 자리에 세운다
        ClassPrefabs prefabs = AssetDatabase.LoadAssetAtPath<ClassPrefabs>("Assets/06.ScriptableObjects/Flow/ClassPrefabs.asset");
        serialized.FindProperty("_classPrefabs").objectReferenceValue = prefabs;
        serialized.FindProperty("_jail").objectReferenceValue = jail != null ? jail.GetComponent<Jail>() : null;
        serialized.FindProperty("_prisonerClass").intValue = (int)ClassType.Berserker;
        serialized.FindProperty("_prisonerClip").objectReferenceValue = PrefabClip(prefabs != null ? prefabs.Get(ClassType.Berserker) : null, "Melee_2H_Idle");
        SerializedProperty actorList = serialized.FindProperty("_actors");
        actorList.arraySize = actors.Count;
        for (int i = 0; i < actors.Count; i++)
        {
            SerializedProperty entry = actorList.GetArrayElementAtIndex(i);
            entry.FindPropertyRelative("Animator").objectReferenceValue = actors[i].animator;
            entry.FindPropertyRelative("Clip").objectReferenceValue = actors[i].clip;
            entry.FindPropertyRelative("Offset").floatValue = actors[i].offset;
            entry.FindPropertyRelative("RestClip").objectReferenceValue = actors[i].rest;
            entry.FindPropertyRelative("RestSeconds").vector2Value = actors[i].restSeconds;
            entry.FindPropertyRelative("Speed").vector2Value = actors[i].speed;
            entry.FindPropertyRelative("Group").intValue = actors[i].group;
            entry.FindPropertyRelative("Role").intValue = actors[i].role;
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    // 직업 프리팹 애니메이터에 들어 있는 동작을 이름으로 찾는다
    private static AnimationClip PrefabClip(GameObject prefab, string name)
    {
        Animator animator = prefab != null ? prefab.GetComponentInChildren<Animator>(true) : null;
        if (animator == null || animator.runtimeAnimatorController == null)
        {
            return null;
        }

        foreach (AnimationClip clip in animator.runtimeAnimatorController.animationClips)
        {
            if (clip != null && clip.name == name)
            {
                return clip;
            }
        }

        return null;
    }

    private static AnimationClip SpecialClip(string name)
    {
        foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(SpecialClipsPath))
        {
            if (asset is AnimationClip clip && clip.name == name)
            {
                return clip;
            }
        }

        return null;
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
