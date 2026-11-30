using System.Collections.Generic;
using BoneBreaker;
using BoneBreaker.Generation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;
using static CutsceneBuilderUtility;

/// <summary>
/// 탈출 엔딩 씬(01.Scenes/Ending)과 Timeline(04.Art/Cutscene/Ending)을 처음부터 만든다. 메뉴: BoneBreaker/Cutscene/Build Ending Scene.
/// 다시 실행하면 씬·Timeline·클립을 덮어쓴다. 씬을 손으로 다듬기 시작한 뒤에는 다시 돌리지 않는다.
/// 장면: 어두운 화면 → 페이드 인 → 세 직업이 탈출문 앞으로 걸어옴(문 아래로 빛이 샘) → 광전사가 무기를 내려쳐 문을 박살 냄
/// (번쩍임·진동·나무 조각·먼지) → 바깥 빛이 쏟아져 들어옴 → 셋이 빛 속으로 걸어 나감 → 흰 화면으로 페이드.
/// 좌표: 방은 z 0~8, 탈출문은 북쪽 벽(z 8) 가운데, 바깥은 z 8 너머. 카메라는 방 안 오른쪽 앞에서 문을 비스듬히 본다.
/// </summary>
public static class EndingSceneBuilder
{
    private const string ScenePath = "Assets/01.Scenes/Ending.unity";
    private const string Folder = "Assets/04.Art/Cutscene/Ending";
    private const string KitPath = "Assets/06.ScriptableObjects/Dungeon/DungeonKit.asset";
    private const string PiecePath = "Assets/08.Assets/Dungeon_Pack/Assets/fbx(unity)/";
    private const string ClipRoot = "Assets/08.Assets/Character_Animations/Animations/fbx/Rig_Medium/";
    private const string ClassPrefabsPath = "Assets/06.ScriptableObjects/Flow/ClassPrefabs.asset";
    private const string SoundManagerPath = "Assets/03.Prefabs/Sound/SoundManager.prefab";
    private const string VolumeProfilePath = "Assets/03.Prefabs/SkillTestMap/VP_DarkDungeon.asset";
    private const string NextScene = "ClassSelect";
    private const string DoorChild = "wall_doorway_door";

    private const float DoorZ = 8f;

    // ── 시간표 (초) ──
    private const float Duration = 11.4f;
    private const float AttackStart = 3.35f;
    private const float ChopImpact = 0.62f;                 // Melee_2H_Attack_Chop에서 무기가 내려꽂히는 시점
    private const float SmashTime = AttackStart + ChopImpact;
    private const float ExitStart = 6.0f;

    private static readonly (float time, Vector3 position, Quaternion rotation)[] CameraKeys =
    {
        (0f, new Vector3(7.2f, 3.6f, -2.2f), Look(new Vector3(7.2f, 3.6f, -2.2f), new Vector3(0f, 1.2f, 5.5f))),
        (3.2f, new Vector3(6.2f, 3.2f, -0.6f), Look(new Vector3(6.2f, 3.2f, -0.6f), new Vector3(-0.2f, 1.4f, 6.8f))),
        (SmashTime + 0.8f, new Vector3(5.7f, 3.0f, 0.2f), Look(new Vector3(5.7f, 3.0f, 0.2f), new Vector3(-0.2f, 1.5f, 7.6f))),
        (Duration, new Vector3(3.8f, 3.1f, 2.4f), Look(new Vector3(3.8f, 3.1f, 2.4f), new Vector3(0f, 1.6f, 12f))),
    };

    [MenuItem("BoneBreaker/Cutscene/Build Ending Scene")]
    public static void Build()
    {
        EnsureFolder(Folder);
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        SetupLighting();
        DungeonKit kit = AssetDatabase.LoadAssetAtPath<DungeonKit>(KitPath);
        Transform set = BuildRoom(kit);
        Transform doorway = set.Find("EscapeDoorway");
        GameObject door = doorway.Find(DoorChild).gameObject;
        Material wood = SaveMaterial(Folder, "M_Ending_Wood", new Color(0.42f, 0.13f, 0.09f), 0f, 0.15f);
        Rigidbody[] planks = BuildPlanks(wood);
        BuildOutside();
        Light burst = BuildLights();
        GameObject doorGlow = BuildDoorGlow();
        GameObject shafts = BuildShafts();

        Transform impact = NewPoint("ImpactPoint", new Vector3(0f, 1.3f, DoorZ - 0.45f));
        impact.rotation = Quaternion.identity;

        Transform heroesRig = new GameObject("HeroesRig").transform;
        heroesRig.gameObject.AddComponent<Animator>();
        var slots = new Dictionary<ClassType, Transform>();
        foreach (ClassType classType in new[] { ClassType.Berserker, ClassType.Crossbow, ClassType.Mage })
        {
            Transform slot = new GameObject(classType + "Slot").transform;
            slot.SetParent(heroesRig, false);
            slots[classType] = slot;
        }

        Transform cameraRig = BuildCamera(CameraKeys[0].position, CameraKeys[0].rotation, out Transform shakeTarget);
        shakeTarget.GetComponent<Camera>().fieldOfView = 38f;
        BuildUi(out CanvasGroup fade, out CanvasGroup skipHint);
        CanvasGroup white = AddOverlay(fade, "WhiteFade", new Color(1f, 0.97f, 0.9f));

        if (AssetDatabase.LoadAssetAtPath<GameObject>(SoundManagerPath) is GameObject soundManager)
        {
            PrefabUtility.InstantiatePrefab(soundManager);
        }

        // 연출 오브젝트
        var root = new GameObject("Ending");
        PlayableDirector director = root.AddComponent<PlayableDirector>();
        SignalReceiver receiver = root.AddComponent<SignalReceiver>();
        CutscenePlayer player = AddPlayer(root, director, shakeTarget, fade, skipHint, NextScene, autoPlay: false);
        EndingCutscene cutscene = root.AddComponent<EndingCutscene>();
        var serialized = new SerializedObject(cutscene);
        serialized.FindProperty("_player").objectReferenceValue = player;
        serialized.FindProperty("_classPrefabs").objectReferenceValue = AssetDatabase.LoadAssetAtPath<ClassPrefabs>(ClassPrefabsPath);
        SerializedProperty heroes = serialized.FindProperty("_heroes");
        heroes.arraySize = slots.Count;
        int index = 0;
        foreach (KeyValuePair<ClassType, Transform> pair in slots)
        {
            SerializedProperty element = heroes.GetArrayElementAtIndex(index++);
            element.FindPropertyRelative("Class").intValue = (int)pair.Key;
            element.FindPropertyRelative("Slot").objectReferenceValue = pair.Value;
            element.FindPropertyRelative("BodyTrack").stringValue = BodyTrack(pair.Key);
        }

        serialized.FindProperty("_door").objectReferenceValue = door;
        SetArray(serialized.FindProperty("_planks"), planks);
        serialized.FindProperty("_impactPoint").objectReferenceValue = impact;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        director.playableAsset = BuildTimeline(director, receiver, cutscene, fade, white, cameraRig, heroesRig, burst, doorGlow, shafts);

        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
        Debug.Log("[EndingSceneBuilder] 엔딩 씬을 만들었습니다: " + ScenePath);
    }

    private static string BodyTrack(ClassType classType) => classType + " Body";

    // ── 조명 ──

    private static void SetupLighting()
    {
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.1f, 0.1f, 0.15f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.03f, 0.03f, 0.04f);
        RenderSettings.fogStartDistance = 14f;
        RenderSettings.fogEndDistance = 40f;

        if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath) is VolumeProfile profile)
        {
            Volume volume = new GameObject("PostProcess").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;
        }
    }

    // 바깥 햇빛(그림자를 드리워 문이 막고 있을 때는 들어오지 않는다) + 문이 부서지는 순간 번쩍이는 빛
    private static Light BuildLights()
    {
        Light sun = new GameObject("OutsideSun").AddComponent<Light>();
        sun.type = LightType.Spot;
        sun.color = new Color(1f, 0.9f, 0.72f);
        sun.intensity = 90f;
        sun.range = 30f;
        sun.spotAngle = 75f;
        sun.innerSpotAngle = 40f;
        sun.shadows = LightShadows.Soft;
        sun.transform.position = new Vector3(0.4f, 4.5f, 15f);
        sun.transform.rotation = Look(sun.transform.position, new Vector3(0f, 0f, 3.5f));

        Light burst = new GameObject("SmashBurst").AddComponent<Light>();
        burst.type = LightType.Point;
        burst.color = new Color(1f, 0.85f, 0.6f);
        burst.intensity = 0f;
        burst.range = 12f;
        burst.transform.position = new Vector3(0f, 1.8f, DoorZ - 1.2f);
        burst.gameObject.AddComponent<Animator>();
        return burst;
    }

    // ── 방 ──

    private static Transform BuildRoom(DungeonKit kit)
    {
        Transform set = new GameObject("Set").transform;
        GameObject floor = kit != null && kit.Floors != null && kit.Floors.Length > 0 ? kit.Floors[0] : null;
        GameObject wall = kit != null ? kit.Wall : null;

        foreach (float x in new[] { -4f, 0f, 4f })
        {
            foreach (float z in new[] { 2f, 6f })
            {
                Place(floor, set, new Vector3(x, 0f, z), 0f);
            }
        }

        // 북쪽 벽: 벽 - 탈출문 - 벽 (방 안쪽을 보게)
        Place(wall, set, new Vector3(-4f, 0f, DoorZ), 180f);
        Spawn(PiecePath + "wall_doorway.fbx", set, new Vector3(0f, 0f, DoorZ), 180f).name = "EscapeDoorway";
        Place(wall, set, new Vector3(4f, 0f, DoorZ), 180f);

        foreach (float z in new[] { 2f, 6f })
        {
            // 카메라가 있는 동쪽·남쪽은 벽을 두지 않는다 (잘라 낸 무대)
            Place(wall, set, new Vector3(-6f, 0f, z), 90f);
        }

        // 소품과 횃불
        Spawn(PiecePath + "barrel_large.fbx", set, new Vector3(-4.8f, 0f, 7f), 0f);
        Spawn(PiecePath + "crates_stacked.fbx", set, new Vector3(4.6f, 0f, 6.8f), 20f);
        Spawn(PiecePath + "rubble_half.fbx", set, new Vector3(-3.2f, 0f, 6.9f), 0f);
        Spawn(PiecePath + "banner_red.fbx", set, new Vector3(-2.5f, 2.8f, DoorZ - 0.5f), 180f);
        Spawn(PiecePath + "banner_red.fbx", set, new Vector3(2.5f, 2.8f, DoorZ - 0.5f), 180f);
        GameObject torch = kit != null ? kit.Torch : null;
        Place(torch, set, new Vector3(-5.5f, 2.6f, 4f), 90f);

        // 나무 조각이 떨어질 바닥
        BoxCollider ground = new GameObject("CutsceneGround").AddComponent<BoxCollider>();
        ground.center = new Vector3(0f, -0.25f, 10f);
        ground.size = new Vector3(40f, 0.5f, 40f);
        return set;
    }

    // 문 너머 바깥: 흙바닥, 바위, 눈부신 하늘 판
    private static void BuildOutside()
    {
        Transform outside = new GameObject("Outside").transform;
        foreach (float z in new[] { 10f, 14f, 18f })
        {
            foreach (float x in new[] { -4f, 0f, 4f })
            {
                Spawn(PiecePath + "floor_dirt_large.fbx", outside, new Vector3(x, 0f, z), 0f);
            }
        }

        Spawn(PiecePath + "rubble_half.fbx", outside, new Vector3(-5.5f, 0f, 12f), 40f);
        Spawn(PiecePath + "rubble_half.fbx", outside, new Vector3(5.8f, 0f, 15f), 200f);

        Material sky = SaveUnlit("M_Ending_Sky", new Color(3.2f, 2.9f, 2.4f), false, null);
        var backdrop = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Object.DestroyImmediate(backdrop.GetComponent<Collider>());
        backdrop.name = "SkyGlow";
        backdrop.transform.SetParent(outside, false);
        backdrop.transform.position = new Vector3(0f, 6f, 24f);
        backdrop.transform.localScale = new Vector3(60f, 30f, 1f);
        backdrop.GetComponent<MeshRenderer>().sharedMaterial = sky;
    }

    // 닫힌 문 아래로 새어 나오는 빛줄기 (부서지면 끈다)
    private static GameObject BuildDoorGlow()
    {
        Texture2D gradient = SaveGradient("T_Ending_LightFade");
        Material glow = SaveUnlit("M_Ending_DoorGlow", new Color(1.6f, 1.3f, 0.9f, 0.8f), true, gradient);
        var strip = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Object.DestroyImmediate(strip.GetComponent<Collider>());
        strip.name = "DoorGlow";
        strip.transform.position = new Vector3(0f, 0.02f, DoorZ - 0.95f);
        strip.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        strip.transform.localScale = new Vector3(1.9f, 0.9f, 1f);
        strip.GetComponent<MeshRenderer>().sharedMaterial = glow;
        return strip;
    }

    // 문이 열린 뒤 공중에 보이는 빛줄기 (가산 판 여러 장)
    private static GameObject BuildShafts()
    {
        Texture2D gradient = SaveGradient("T_Ending_LightFade");
        Material shaft = SaveUnlit("M_Ending_Shaft", new Color(1.2f, 1.05f, 0.8f, 0.35f), true, gradient);
        var root = new GameObject("LightShafts");
        foreach ((Vector3 position, Vector3 euler, Vector3 scale) in new[]
                 {
                     (new Vector3(0f, 1.4f, DoorZ - 2.6f), new Vector3(62f, 0f, 0f), new Vector3(2.1f, 5.6f, 1f)),
                     (new Vector3(-0.3f, 1.5f, DoorZ - 2.4f), new Vector3(62f, 0f, 8f), new Vector3(1.2f, 5.2f, 1f)),
                     (new Vector3(0.35f, 1.3f, DoorZ - 2.7f), new Vector3(60f, 0f, -7f), new Vector3(1.0f, 5.8f, 1f)),
                     (new Vector3(0f, 0.03f, DoorZ - 2.6f), new Vector3(90f, 0f, 0f), new Vector3(2.2f, 5.2f, 1f)),
                 })
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(quad.GetComponent<Collider>());
            quad.name = "Shaft";
            quad.transform.SetParent(root.transform, false);
            quad.transform.SetPositionAndRotation(position, Quaternion.Euler(euler));
            quad.transform.localScale = scale;
            MeshRenderer renderer = quad.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = shaft;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        return root;
    }

    // 문짝 자리를 채우는 나무 조각들 (처음엔 꺼져 있다가 부서질 때 튕겨 나간다)
    private static Rigidbody[] BuildPlanks(Material wood)
    {
        Transform root = new GameObject("DoorPlanks").transform;
        var random = new System.Random(5);
        var planks = new List<Rigidbody>();
        const int columns = 5;
        const float width = 1.9f;
        float[] rows = { 0f, 0.85f, 1.75f, 2.6f };
        for (int c = 0; c < columns; c++)
        {
            float x = -width * 0.5f + width * (c + 0.5f) / columns;
            for (int r = 0; r < rows.Length - 1; r++)
            {
                float bottom = rows[r] + (r > 0 ? (float)(random.NextDouble() * 0.2 - 0.1) : 0f);
                float top = rows[r + 1] + (r < rows.Length - 2 ? (float)(random.NextDouble() * 0.2 - 0.1) : 0f);
                var plank = GameObject.CreatePrimitive(PrimitiveType.Cube);
                plank.name = "Plank";
                plank.transform.SetParent(root, false);
                plank.transform.position = new Vector3(x, (bottom + top) * 0.5f, DoorZ);
                plank.transform.localScale = new Vector3(width / columns - 0.03f, top - bottom - 0.03f, 0.12f);
                plank.transform.rotation = Quaternion.Euler(0f, 0f, (float)(random.NextDouble() * 6.0 - 3.0));
                plank.GetComponent<MeshRenderer>().sharedMaterial = wood;
                Rigidbody body = plank.AddComponent<Rigidbody>();
                body.mass = 2f;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                planks.Add(body);
            }
        }

        return planks.ToArray();
    }

    // ── Timeline ──

    private static TimelineAsset BuildTimeline(PlayableDirector director, SignalReceiver receiver, EndingCutscene cutscene,
                                               CanvasGroup fade, CanvasGroup white, Transform cameraRig, Transform heroesRig,
                                               Light burst, GameObject doorGlow, GameObject shafts)
    {
        string path = Folder + "/Ending.playable";
        AssetDatabase.DeleteAsset(path);
        TimelineAsset timeline = ScriptableObject.CreateInstance<TimelineAsset>();
        AssetDatabase.CreateAsset(timeline, path);
        timeline.durationMode = TimelineAsset.DurationMode.FixedLength;
        timeline.fixedDuration = Duration;

        // 검은 화면에서 시작, 끝에 흰 화면 다음 검게
        var fadeClip = new AnimationClip { name = "Ending_Fade" };
        fadeClip.SetCurve("", typeof(CanvasGroup), "m_Alpha", Smooth((0f, 1f), (0.4f, 1f), (1.6f, 0f), (Duration - 0.5f, 0f), (Duration, 1f)));
        AddAnimation(timeline, director, "Fade", fade.GetComponent<Animator>(), SaveClip(Folder, fadeClip), 0f, Duration);

        // 부서지는 순간의 번쩍임, 마지막 흰 화면
        var whiteClip = new AnimationClip { name = "Ending_White" };
        whiteClip.SetCurve("", typeof(CanvasGroup), "m_Alpha", Linear(
            (0f, 0f), (SmashTime - 0.01f, 0f), (SmashTime + 0.04f, 0.85f), (SmashTime + 0.5f, 0f),
            (9.3f, 0f), (10.7f, 1f), (Duration, 1f)));
        AddAnimation(timeline, director, "White", white.GetComponent<Animator>(), SaveClip(Folder, whiteClip), 0f, Duration);

        var cameraClip = new AnimationClip { name = "Ending_Camera" };
        SetTransformCurves(cameraClip, "CameraPivot", CameraKeys);
        AddAnimation(timeline, director, "Camera", cameraRig.GetComponent<Animator>(), SaveClip(Folder, cameraClip), 0f, Duration);

        // 세 사람의 동선 (한 클립에 슬롯 셋)
        var pathClip = new AnimationClip { name = "Ending_HeroPaths" };
        SetHeroPaths(pathClip);
        AddAnimation(timeline, director, "Hero Paths", heroesRig.GetComponent<Animator>(), SaveClip(Folder, pathClip), 0f, Duration);

        // 몸 동작 (Animator는 재생 직전에 EndingCutscene이 연결한다)
        string melee = ClipRoot + "Rig_Medium_CombatMelee.fbx";
        string general = ClipRoot + "Rig_Medium_General.fbx";
        string move = ClipRoot + "Rig_Medium_MovementBasic.fbx";

        AnimationTrack berserker = BodyTrack(timeline, ClassType.Berserker);
        AddBodyClip(berserker, melee, "Melee_2H_Idle", 0f, 0.45f);
        AddBodyClip(berserker, move, "Walking_A", 0.4f, 2.65f);
        AddBodyClip(berserker, melee, "Melee_2H_Idle", 3.0f, AttackStart - 3.0f);
        AddBodyClip(berserker, melee, "Melee_2H_Attack_Chop", AttackStart, 1.63f, loop: false);
        AddBodyClip(berserker, melee, "Melee_2H_Idle", AttackStart + 1.63f, ExitStart - AttackStart - 1.63f);
        AddBodyClip(berserker, move, "Walking_A", ExitStart, Duration - ExitStart);

        AnimationTrack rogue = BodyTrack(timeline, ClassType.Crossbow);
        AddBodyClip(rogue, general, "Idle_A", 0f, 0.65f);
        AddBodyClip(rogue, move, "Walking_A", 0.6f, 2.65f);
        AddBodyClip(rogue, general, "Idle_A", 3.2f, SmashTime - 3.2f);
        AddBodyClip(rogue, general, "Hit_B", SmashTime, 0.87f, loop: false);
        AddBodyClip(rogue, general, "Idle_A", SmashTime + 0.87f, ExitStart + 0.4f - SmashTime - 0.87f);
        AddBodyClip(rogue, move, "Walking_A", ExitStart + 0.4f, Duration - ExitStart - 0.4f);

        AnimationTrack mage = BodyTrack(timeline, ClassType.Mage);
        AddBodyClip(mage, general, "Idle_A", 0f, 0.85f);
        AddBodyClip(mage, move, "Walking_A", 0.8f, 2.65f);
        AddBodyClip(mage, general, "Idle_A", 3.4f, SmashTime - 3.4f);
        AddBodyClip(mage, general, "Hit_B", SmashTime + 0.05f, 0.87f, loop: false);
        AddBodyClip(mage, general, "Idle_A", SmashTime + 0.92f, ExitStart + 0.8f - SmashTime - 0.92f);
        AddBodyClip(mage, move, "Walking_A", ExitStart + 0.8f, Duration - ExitStart - 0.8f);

        // 부서지는 순간 번쩍이는 빛
        var burstClip = new AnimationClip { name = "Ending_Burst" };
        burstClip.SetCurve("", typeof(Light), "m_Intensity", Linear(
            (0f, 0f), (SmashTime - 0.01f, 0f), (SmashTime + 0.05f, 80f), (SmashTime + 1.2f, 6f), (Duration, 6f)));
        AddAnimation(timeline, director, "Burst Light", burst.GetComponent<Animator>(), SaveClip(Folder, burstClip), 0f, Duration);

        // 문 아래 빛줄기는 부서지면 끄고, 공중 빛줄기는 그때부터 켠다
        Activate(timeline, director, "Door Glow", doorGlow, 0f, SmashTime);
        Activate(timeline, director, "Light Shafts", shafts, SmashTime, Duration - SmashTime);

        SignalTrack signals = timeline.CreateTrack<SignalTrack>(null, "Events");
        director.SetGenericBinding(signals, receiver);
        AddSignal(Folder, signals, receiver, "Ending_WindUp", AttackStart + 0.1f, cutscene.OnWindUp);
        AddSignal(Folder, signals, receiver, "Ending_Smash", SmashTime, cutscene.OnSmash);
        AddSignal(Folder, signals, receiver, "Ending_Exit", ExitStart, cutscene.OnExit);

        EditorUtility.SetDirty(timeline);
        return timeline;
    }

    private static AnimationTrack BodyTrack(TimelineAsset timeline, ClassType classType)
    {
        AnimationTrack track = timeline.CreateTrack<AnimationTrack>(null, BodyTrack(classType));
        track.trackOffset = TrackOffset.ApplySceneOffsets;
        return track;
    }

    private static void AddBodyClip(AnimationTrack track, string fbxPath, string clipName, float start, float duration, bool loop = true)
    {
        CutsceneBuilderUtility.AddBodyClip(track, fbxPath, clipName, start, duration);
        if (loop)
        {
            return;
        }

        foreach (TimelineClip clip in track.GetClips())
        {
            if (Mathf.Approximately((float)clip.start, start) && clip.asset is AnimationPlayableAsset playable)
            {
                playable.loop = AnimationPlayableAsset.LoopMode.Off;
            }
        }
    }

    private static void Activate(TimelineAsset timeline, PlayableDirector director, string trackName, GameObject target, float start, float duration)
    {
        ActivationTrack track = timeline.CreateTrack<ActivationTrack>(null, trackName);
        director.SetGenericBinding(track, target);
        track.CreateDefaultClip();
        SetLastClip(track, start, duration);
        target.SetActive(start <= 0f);
    }

    // 세 사람의 동선. 양옆 동료는 문 앞(z 7.1)에서 문 폭 안쪽 줄(x ±0.4)로 모인 뒤 한 줄로 문을 지나 밖으로 나간다
    // (예전에는 대각선으로 곧장 가서 문틀 옆 벽을 살짝 뚫고 지나갔다). 걷기 시작·끝 시각은 그대로라 몸 동작과 맞는다
    private static void SetHeroPaths(AnimationClip pathClip)
    {
        SetTransformCurves(pathClip, "BerserkerSlot", Walk(
            (0.4f, new Vector3(0.2f, 0f, 1.0f)), (3.0f, new Vector3(0f, 0f, 5.6f)), (AttackStart + 0.2f, new Vector3(0f, 0f, 5.6f)),
            (AttackStart + 0.7f, new Vector3(0f, 0f, 5.95f)), (ExitStart, new Vector3(0f, 0f, 5.95f)),
            (ExitStart + 2.0f, new Vector3(0f, 0f, 9.6f)), (Duration, new Vector3(0.3f, 0f, 15.5f))), linear: true);
        SetTransformCurves(pathClip, "CrossbowSlot", Walk(
            (0.6f, new Vector3(-1.6f, 0f, 0.4f)), (3.2f, new Vector3(-2.1f, 0f, 4.9f)), (SmashTime, new Vector3(-2.1f, 0f, 4.9f)),
            (SmashTime + 0.25f, new Vector3(-2.2f, 0f, 4.65f)), (ExitStart + 0.4f, new Vector3(-2.2f, 0f, 4.65f)),
            (ExitStart + 1.7f, new Vector3(-0.4f, 0f, DoorZ - 0.9f)), (ExitStart + 2.6f, new Vector3(-0.4f, 0f, DoorZ + 1.0f)),
            (Duration, new Vector3(-1.0f, 0f, 14.2f))), linear: true);
        SetTransformCurves(pathClip, "MageSlot", Walk(
            (0.8f, new Vector3(1.8f, 0f, 0.2f)), (3.4f, new Vector3(2.5f, 0f, 4.7f)), (SmashTime, new Vector3(2.5f, 0f, 4.7f)),
            (SmashTime + 0.25f, new Vector3(2.6f, 0f, 4.45f)), (ExitStart + 0.8f, new Vector3(2.6f, 0f, 4.45f)),
            (ExitStart + 2.2f, new Vector3(0.4f, 0f, DoorZ - 0.9f)), (ExitStart + 3.0f, new Vector3(0.4f, 0f, DoorZ + 1.0f)),
            (Duration, new Vector3(1.2f, 0f, 13.8f))), linear: true);
    }

    /// <summary>엔딩 씬을 다시 만들지 않고 동선 클립(Ending_HeroPaths)만 고쳐 쓴다 (씬에 붙인 결과 화면 설정을 지키려고).</summary>
    [MenuItem("BoneBreaker/Cutscene/Rebuild Ending Hero Paths")]
    public static void RebuildHeroPaths()
    {
        string path = Folder + "/Ending_HeroPaths.anim";
        AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (clip == null)
        {
            Debug.LogError("[EndingSceneBuilder] 동선 클립이 없습니다: " + path);
            return;
        }

        clip.ClearCurves();
        SetHeroPaths(clip);
        EditorUtility.SetDirty(clip);
        AssetDatabase.SaveAssets();
        Debug.Log("[EndingSceneBuilder] 엔딩 동선을 고쳤습니다: " + path);
    }

    // 점들을 지나는 동선. 걸어가는 방향을 바라보고, 멈추거나 반 발짝 물러설 때는 보던 방향을 그대로 본다
    private static (float, Vector3, Quaternion)[] Walk(params (float time, Vector3 position)[] points)
    {
        const float minTurnDistance = 0.6f;
        var keys = new List<(float, Vector3, Quaternion)>();
        Quaternion facing = Quaternion.identity;
        for (int i = 0; i < points.Length; i++)
        {
            Vector3 next = i + 1 < points.Length ? points[i + 1].position : points[i].position;
            Vector3 direction = next - points[i].position;
            direction.y = 0f;
            if (direction.magnitude >= minTurnDistance)
            {
                facing = Quaternion.LookRotation(direction);
            }

            if (i == 0 && points[0].time > 0f)
            {
                keys.Add((0f, points[0].position, facing));
            }

            keys.Add((points[i].time, points[i].position, facing));
        }

        if (points[^1].time < Duration)
        {
            keys.Add((Duration, points[^1].position, facing));
        }

        return keys.ToArray();
    }

    private static AnimationCurve Linear(params (float time, float value)[] keys)
    {
        var curve = new AnimationCurve();
        foreach ((float time, float value) in keys)
        {
            curve.AddKey(new Keyframe(time, value));
        }

        for (int k = 0; k < curve.length; k++)
        {
            AnimationUtility.SetKeyLeftTangentMode(curve, k, AnimationUtility.TangentMode.Linear);
            AnimationUtility.SetKeyRightTangentMode(curve, k, AnimationUtility.TangentMode.Linear);
        }

        return curve;
    }

    // ── 에셋 ──

    // 한쪽 끝(위)에서 진하고 반대쪽으로 갈수록 사라지는 빛 그림. 좌우 가장자리도 부드럽게 흐린다
    private static Texture2D SaveGradient(string textureName)
    {
        string path = $"{Folder}/{textureName}.asset";
        Texture2D existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (existing != null)
        {
            return existing;
        }

        const int size = 64;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = textureName, wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float along = (y + 0.5f) / size;
                float across = Mathf.Abs((x + 0.5f) / size * 2f - 1f);
                float a = along * along * Mathf.SmoothStep(1f, 0f, across);
                pixels[y * size + x] = new Color(1f, 1f, 1f, a);
            }
        }

        texture.SetPixels(pixels);
        texture.Apply(false);
        AssetDatabase.CreateAsset(texture, path);
        return texture;
    }

    // URP Unlit: 하늘 판은 불투명, 빛줄기는 가산 투명
    private static Material SaveUnlit(string materialName, Color color, bool additive, Texture texture)
    {
        string path = $"{Folder}/{materialName}.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(Shader.Find(additive ? "Universal Render Pipeline/Particles/Unlit" : "Universal Render Pipeline/Unlit")) { name = materialName };
            AssetDatabase.CreateAsset(material, path);
        }

        material.SetColor("_BaseColor", color);
        if (texture != null)
        {
            material.SetTexture("_BaseMap", texture);
        }

        if (additive)
        {
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 2f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.One);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_Cull", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
        }

        EditorUtility.SetDirty(material);
        return material;
    }
}
