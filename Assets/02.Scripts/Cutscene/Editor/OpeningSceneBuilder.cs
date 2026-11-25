using System.Collections.Generic;
using System.IO;
using BoneBreaker;
using BoneBreaker.Generation;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;
using UnityEngine.UI;
using static CutsceneBuilderUtility;

/// <summary>
/// 오프닝 씬(01.Scenes/Opening)과 Timeline(04.Art/Cutscene/Opening)을 처음부터 만든다. 메뉴: BoneBreaker/Cutscene/Build Opening Scene.
/// 다시 실행하면 씬·Timeline·클립을 덮어쓴다. 씬을 손으로 다듬기 시작한 뒤에는 다시 돌리지 않는다.
/// 장면: 어두운 화면 → 페이드 인 → 해골 경비병이 감방 앞 복도를 서성임 → 바깥에서 큰 소음·진동 → 놀라 출구로 뛰어나가다
/// 허리의 열쇠꾸러미를 떨어뜨림 → 여진에 열쇠가 튕겨 와 자물쇠에 부딪혀 잠금이 풀림 → 감방 문이 열림 → 페이드 아웃.
/// 좌표: 감방은 z 4~8, 복도는 z 0~4, 카메라는 -z 쪽에서 감방을 본다. 출구는 복도 왼쪽 끝(x -10).
/// </summary>
public static class OpeningSceneBuilder
{
    private const string ScenePath = "Assets/01.Scenes/Opening.unity";
    private const string Folder = "Assets/04.Art/Cutscene/Opening";
    private const string KitPath = "Assets/06.ScriptableObjects/Dungeon/DungeonKit.asset";
    private const string PiecePath = "Assets/08.Assets/Dungeon_Pack/Assets/fbx(unity)/";
    private const string GuardModelPath = "Assets/08.Assets/Skeletons/characters/fbx/Skeleton_Warrior.fbx";
    private const string GeneralClipsPath = "Assets/08.Assets/Skeletons/Animations/fbx/Rig_Medium/Rig_Medium_General.fbx";
    private const string MoveClipsPath = "Assets/08.Assets/Skeletons/Animations/fbx/Rig_Medium/Rig_Medium_MovementBasic.fbx";
    private const string ClassPrefabsPath = "Assets/06.ScriptableObjects/Flow/ClassPrefabs.asset";
    private const string SoundManagerPath = "Assets/03.Prefabs/Sound/SoundManager.prefab";
    private const string NextScene = "Dungeon";
    private const string BarsMeshPath = "Assets/04.Art/Meshes/Gate_DoorBars.asset";
    private const string JailPrefabPath = "Assets/03.Prefabs/Flow/Jail.prefab";   // 창살 재질을 게임 속 감옥과 맞춘다
    private const string GimmickDataPath = "Assets/06.ScriptableObjects/Dungeon/GimmickData.asset";
    private const string VolumeProfilePath = "Assets/03.Prefabs/SkillTestMap/VP_DarkDungeon.asset";

    private const float T = 4f;                   // 타일 크기
    private const float GuardZ = 1.7f;            // 경비병이 다니는 줄
    private const float DoorZ = 4f;               // 감방 앞벽(문) 줄

    // ── 시간표 (초) ──
    private const float Duration = 13.2f;
    private const float NoiseTime = 6.3f;
    private const float RunStart = 7.1f;
    private const float KeyDropTime = 7.35f;
    private const float KeyLandTime = 7.7f;
    private const float AftershockTime = 8.3f;
    private const float UnlockTime = 9.1f;
    private const float GateOpenTime = 9.4f;

    [MenuItem("BoneBreaker/Cutscene/Build Opening Scene")]
    public static void Build()
    {
        EnsureFolder(Folder);
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        SetupLighting();
        DungeonKit kit = AssetDatabase.LoadAssetAtPath<DungeonKit>(KitPath);
        var lights = new List<Light>();
        Transform set = BuildRoom(kit, lights);
        Transform bars = BuildGate(set, out Vector3 lockPoint);

        GameObject guardMover = BuildGuard(out GameObject guardModel, out GameObject beltKey);
        // 움직이는 것은 모두 원점에 둔 리그(Animator)의 자식으로 둔다. Animator 자신의 위치 곡선은 루트 모션(상대 이동)이 되기 때문이다
        var keyRig = new GameObject("DroppedKeyRig");
        keyRig.AddComponent<Animator>();
        GameObject droppedKey = Spawn(PiecePath + "keyring.fbx", keyRig.transform, Vector3.zero, 0f);
        droppedKey.name = "DroppedKey";
        droppedKey.transform.localScale = Vector3.one * 0.45f;

        Transform heroPoint = new GameObject("HeroPoint").transform;
        heroPoint.SetPositionAndRotation(new Vector3(-3.4f, 0f, 5.5f), Quaternion.Euler(0f, 170f, 0f));

        Transform cameraRig = BuildCamera(CameraKeys[0].position, CameraKeys[0].rotation, out Transform shakeTarget);
        Light flash = BuildOutsideFlash();
        BuildUi(out CanvasGroup fade, out CanvasGroup skipHint);

        if (AssetDatabase.LoadAssetAtPath<GameObject>(SoundManagerPath) is GameObject soundManager)
        {
            PrefabUtility.InstantiatePrefab(soundManager);
        }

        Transform[] dustPoints = new[] { NewPoint("DustCell", new Vector3(0f, 5.5f, 6f)), NewPoint("DustCorridor", new Vector3(-2f, 5.5f, 2f)) };

        // 연출 오브젝트
        var root = new GameObject("Opening");
        PlayableDirector director = root.AddComponent<PlayableDirector>();
        SignalReceiver receiver = root.AddComponent<SignalReceiver>();
        CutscenePlayer player = AddPlayer(root, director, shakeTarget, fade, skipHint, NextScene, autoPlay: true);
        OpeningCutscene cutscene = root.AddComponent<OpeningCutscene>();
        var serialized = new SerializedObject(cutscene);
        serialized.FindProperty("_player").objectReferenceValue = player;
        serialized.FindProperty("_classPrefabs").objectReferenceValue = AssetDatabase.LoadAssetAtPath<ClassPrefabs>(ClassPrefabsPath);
        serialized.FindProperty("_heroPoint").objectReferenceValue = heroPoint;
        serialized.FindProperty("_bars").objectReferenceValue = bars;
        serialized.FindProperty("_gimmickData").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GimmickData>(GimmickDataPath);
        SetArray(serialized.FindProperty("_dustPoints"), dustPoints);
        serialized.FindProperty("_outsideFlash").objectReferenceValue = flash;
        SetArray(serialized.FindProperty("_torchLights"), lights.ToArray());
        serialized.ApplyModifiedPropertiesWithoutUndo();

        TimelineAsset timeline = BuildTimeline(director, receiver, cutscene, fade, cameraRig, guardMover, guardModel, beltKey,
                                               droppedKey, lockPoint);
        director.playableAsset = timeline;

        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
        Debug.Log("[OpeningSceneBuilder] 오프닝 씬을 만들었습니다: " + ScenePath);
    }

    // ── 조명 ──

    private static void SetupLighting()
    {
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.12f, 0.12f, 0.17f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.02f, 0.02f, 0.03f);
        RenderSettings.fogStartDistance = 12f;
        RenderSettings.fogEndDistance = 26f;

        // 위에서 비스듬히 떨어지는 희미한 달빛 (그림자로 창살 무늬)
        Light moon = new GameObject("MoonLight").AddComponent<Light>();
        moon.type = LightType.Directional;
        moon.color = new Color(0.55f, 0.62f, 0.9f);
        moon.intensity = 0.25f;
        moon.shadows = LightShadows.Soft;
        moon.transform.rotation = Quaternion.Euler(55f, 160f, 0f);

        if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath) is VolumeProfile profile)
        {
            Volume volume = new GameObject("PostProcess").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;
        }
    }

    // ── 방 ──

    private static Transform BuildRoom(DungeonKit kit, List<Light> lights)
    {
        Transform set = new GameObject("Set").transform;
        GameObject floor = kit != null && kit.Floors != null && kit.Floors.Length > 0 ? kit.Floors[0] : null;
        GameObject wall = kit != null ? kit.Wall : null;

        // 바닥: 감방 3칸, 복도 4칸, 출구 바깥 1칸
        foreach (float x in new[] { -4f, 0f, 4f })
        {
            Place(floor, set, new Vector3(x, 0f, 6f), 0f);
        }

        foreach (float x in new[] { -8f, -4f, 0f, 4f })
        {
            Place(floor, set, new Vector3(x, 0f, 2f), 0f);
        }

        Place(floor, set, new Vector3(-12f, 0f, 2f), 0f);

        // 감방 뒷벽·옆벽 (안쪽을 보게)
        foreach (float x in new[] { -4f, 0f, 4f })
        {
            Place(wall, set, new Vector3(x, 0f, 8f), 180f);
        }

        Place(wall, set, new Vector3(-6f, 0f, 6f), 90f);
        Place(wall, set, new Vector3(6f, 0f, 6f), 270f);

        // 감방 앞벽: 창살 창 - 문 - 창살 창 (복도 쪽을 보게)
        Spawn(PiecePath + "wall_gated.fbx", set, new Vector3(-4f, 0f, DoorZ), 180f);
        Spawn(PiecePath + "wall_doorway.fbx", set, new Vector3(0f, 0f, DoorZ), 180f).name = "Doorway";
        Spawn(PiecePath + "wall_gated.fbx", set, new Vector3(4f, 0f, DoorZ), 180f);

        // 복도 양 끝: 왼쪽이 출구, 오른쪽은 막힘
        Spawn(PiecePath + "wall_doorway.fbx", set, new Vector3(-10f, 0f, 2f), 90f);
        Place(wall, set, new Vector3(6f, 0f, 2f), 270f);
        Place(wall, set, new Vector3(-12f, 0f, 4f), 180f);

        // 소품: 경비병 자리(탁자·의자·초), 감방 안(짚 침대·통)
        Spawn(PiecePath + "table_small.fbx", set, new Vector3(4.2f, 0f, 0.9f), 0f);
        Spawn(PiecePath + "stool.fbx", set, new Vector3(3.1f, 0f, 0.8f), 30f);
        Spawn(PiecePath + "candle_lit.fbx", set, new Vector3(4.3f, 1.05f, 0.9f), 0f);
        Spawn(PiecePath + "bed_floor.fbx", set, new Vector3(-3.5f, 0f, 6.8f), 90f);
        Spawn(PiecePath + "barrel_small.fbx", set, new Vector3(4.6f, 0f, 7f), 0f);
        Spawn(PiecePath + "keyring_hanging.fbx", set, new Vector3(5.5f, 2.2f, 3.6f), 180f);

        // 횃불: 감방 앞벽(복도 쪽) 두 개, 감방 안 뒷벽 하나
        GameObject torch = kit != null ? kit.Torch : null;
        foreach ((Vector3 position, float yaw) in new[]
                 {
                     (new Vector3(-2f, 2.6f, DoorZ - 0.5f), 180f),
                     (new Vector3(2f, 2.6f, DoorZ - 0.5f), 180f),
                     (new Vector3(-3f, 2.6f, 7.5f), 180f),
                 })
        {
            GameObject placed = Place(torch, set, position, yaw);
            if (placed != null)
            {
                lights.AddRange(placed.GetComponentsInChildren<Light>());
            }
        }

        return set;
    }

    // ── 감방 문: 게임 속 감옥과 같은 창살 문 (11/25 통일) ──
    // 문틀 모델의 나무문은 끄고, 문 구멍에 맞춘 창살(Gate_DoorBars)을 단다. 창살은 바닥 고리와 사슬로 묶여 자물쇠가 채우고 있고,
    // 자물쇠가 터지면 창살이 위로 올라간다 (사슬·자물쇠는 실행할 때 OpeningCutscene이 JailPadlock으로 단다)

    private const string DoorChild = "wall_doorway_door";

    private static Transform BuildGate(Transform set, out Vector3 lockPoint)
    {
        Transform doorway = set.Find("Doorway");
        Transform door = doorway.Find(DoorChild);
        if (door != null)
        {
            door.gameObject.SetActive(false);
        }

        var bars = new GameObject("Bars");
        bars.transform.SetParent(doorway, false);
        bars.AddComponent<MeshFilter>().sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(BarsMeshPath);
        MeshRenderer renderer = bars.AddComponent<MeshRenderer>();
        GameObject jail = AssetDatabase.LoadAssetAtPath<GameObject>(JailPrefabPath);
        Transform jailBars = jail != null ? jail.transform.Find("Gate/Bars") : null;
        if (jailBars != null && jailBars.TryGetComponent(out MeshRenderer jailRenderer))
        {
            renderer.sharedMaterials = jailRenderer.sharedMaterials;
        }

        // 열쇠가 날아와 부딪힐 곳 = 실행할 때 자물쇠가 달릴 곳
        if (!JailPadlock.TryGetLockPoint(bars.transform, OpeningCutscene.PadlockScale, out lockPoint))
        {
            lockPoint = new Vector3(0f, 1.15f, DoorZ - 0.46f);
        }

        return bars.transform;
    }

    // ── 경비병 ──

    private static GameObject BuildGuard(out GameObject model, out GameObject beltKey)
    {
        var mover = new GameObject("Guard");
        mover.AddComponent<Animator>();
        Transform guardBody = new GameObject("GuardBody").transform;
        guardBody.SetParent(mover.transform, false);
        model = Spawn(GuardModelPath, guardBody, Vector3.zero, 0f);
        model.name = "Skeleton_Warrior";
        Animator body = model.GetComponent<Animator>();
        if (body == null)
        {
            body = model.AddComponent<Animator>();
        }

        body.runtimeAnimatorController = null;
        body.applyRootMotion = false;

        beltKey = Spawn(PiecePath + "keyring.fbx", guardBody, new Vector3(0.3f, 0.85f, 0.05f), 90f);
        beltKey.name = "BeltKey";
        beltKey.transform.localScale = Vector3.one * 0.4f;
        return mover;
    }

    // ── 카메라·불빛·화면 ──

    private static Light BuildOutsideFlash()
    {
        Light light = new GameObject("OutsideFlash").AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.55f, 0.25f);
        light.intensity = 40f;
        light.range = 14f;
        light.transform.position = new Vector3(-13f, 2.5f, 2f);
        return light;
    }

    // ── Timeline ──

    private static readonly (float time, Vector3 position, Quaternion rotation)[] CameraKeys =
    {
        (0f, new Vector3(0.6f, 5.2f, -7.2f), Look(new Vector3(0.6f, 5.2f, -7.2f), new Vector3(0.2f, 1.3f, 4f))),
        (9.2f, new Vector3(0.1f, 4.5f, -5.6f), Look(new Vector3(0.1f, 4.5f, -5.6f), new Vector3(-0.3f, 1.3f, 4f))),
        (Duration, new Vector3(-0.4f, 3.8f, -4.4f), Look(new Vector3(-0.4f, 3.8f, -4.4f), new Vector3(-0.6f, 1.4f, 4f))),
    };

    private static TimelineAsset BuildTimeline(PlayableDirector director, SignalReceiver receiver, OpeningCutscene cutscene,
                                               CanvasGroup fade, Transform cameraRig, GameObject guardMover, GameObject guardModel,
                                               GameObject beltKey, GameObject droppedKey, Vector3 lockPoint)
    {
        string path = Folder + "/Opening.playable";
        AssetDatabase.DeleteAsset(path);
        TimelineAsset timeline = ScriptableObject.CreateInstance<TimelineAsset>();
        AssetDatabase.CreateAsset(timeline, path);
        timeline.durationMode = TimelineAsset.DurationMode.FixedLength;
        timeline.fixedDuration = Duration;

        // 화면 페이드
        var fadeClip = new AnimationClip { name = "Opening_Fade" };
        fadeClip.SetCurve("", typeof(CanvasGroup), "m_Alpha", Smooth((0f, 1f), (0.8f, 1f), (2.6f, 0f), (11.8f, 0f), (13f, 1f)));
        AddAnimation(timeline, director, "Fade", fade.GetComponent<Animator>(), SaveClip(Folder, fadeClip), 0f, Duration);

        // 카메라: 천천히 다가간다
        var cameraClip = new AnimationClip { name = "Opening_Camera" };
        SetTransformCurves(cameraClip, "CameraPivot", CameraKeys);
        AddAnimation(timeline, director, "Camera", cameraRig.GetComponent<Animator>(), SaveClip(Folder, cameraClip), 0f, Duration);

        // 경비병 동선: 오른쪽으로 걷기 → 돌아서 감방 힐끗 → 왼쪽으로 걷기 → 소음에 멈칫 → 출구로 달려 나감
        var guardKeys = new (float, Vector3, float)[]
        {
            (0f, new Vector3(-3.2f, 0f, GuardZ), 90f),
            (2.8f, new Vector3(2.4f, 0f, GuardZ), 90f),
            (3.4f, new Vector3(2.4f, 0f, GuardZ), 270f),
            (3.9f, new Vector3(2.4f, 0f, GuardZ), 330f),
            (4.6f, new Vector3(2.4f, 0f, GuardZ), 270f),
            (6.2f, new Vector3(-0.8f, 0f, GuardZ), 270f),
            (6.45f, new Vector3(-0.85f, 0f, GuardZ - 0.1f), 250f),
            (RunStart, new Vector3(-0.8f, 0f, GuardZ), 270f),
            (9.3f, new Vector3(-12.5f, 0f, GuardZ + 0.2f), 270f),
            (Duration, new Vector3(-12.5f, 0f, GuardZ + 0.2f), 270f),
        };
        var guardClip = new AnimationClip { name = "Opening_GuardPath" };
        SetTransformCurves(guardClip, "GuardBody", ToKeys(guardKeys), linear: true);
        AddAnimation(timeline, director, "Guard Path", guardMover.GetComponent<Animator>(), SaveClip(Folder, guardClip), 0f, Duration);

        // 경비병 몸 동작
        AnimationTrack body = timeline.CreateTrack<AnimationTrack>(null, "Guard Body");
        body.trackOffset = TrackOffset.ApplySceneOffsets;
        director.SetGenericBinding(body, guardModel.GetComponent<Animator>());
        AddBodyClip(body, MoveClipsPath, "Walking_A", 0f, 2.95f);
        AddBodyClip(body, GeneralClipsPath, "Idle_A", 2.75f, 1.95f);
        AddBodyClip(body, MoveClipsPath, "Walking_A", 4.5f, 1.85f);
        AddBodyClip(body, GeneralClipsPath, "Hit_A", 6.2f, 0.95f);
        AddBodyClip(body, MoveClipsPath, "Running_A", 6.95f, Duration - 6.95f);

        // 허리 열쇠는 떨어지는 순간 사라지고, 같은 자리에서 떨어지는 열쇠가 나타난다
        ActivationTrack belt = timeline.CreateTrack<ActivationTrack>(null, "Belt Key");
        director.SetGenericBinding(belt, beltKey);
        belt.CreateDefaultClip().start = 0f;
        SetLastClip(belt, 0f, KeyDropTime);

        Vector3 dropFrom = GuardPosition(guardKeys, KeyDropTime) + new Vector3(0f, 0.85f, -0.3f);
        Vector3 rest = new(-2.3f, 0.03f, 2.05f);
        Vector3 hop = new(-1.5f, 0.03f, 3.0f);
        Vector3 hit = lockPoint + new Vector3(0f, -0.05f, -0.08f);
        Vector3 fallen = new(lockPoint.x - 0.15f, 0.03f, DoorZ - 1.05f);
        var keyClip = new AnimationClip { name = "Opening_KeyBounce" };
        var keyPath = new List<(float, Vector3, Quaternion)>();
        keyPath.Add((KeyDropTime, dropFrom, Quaternion.Euler(0f, 90f, 0f)));
        AddArc(keyPath, KeyDropTime, KeyLandTime, dropFrom, rest + new Vector3(0.1f, 0f, -0.1f), 0.15f, 220f);
        AddArc(keyPath, KeyLandTime, KeyLandTime + 0.25f, rest + new Vector3(0.1f, 0f, -0.1f), rest, 0.18f, 300f);
        keyPath.Add((AftershockTime, rest, keyPath[^1].Item3));
        AddArc(keyPath, AftershockTime, AftershockTime + 0.42f, rest, hop, 0.55f, 520f);
        AddArc(keyPath, AftershockTime + 0.42f, UnlockTime, hop, hit, 0.35f, 600f);
        AddArc(keyPath, UnlockTime, UnlockTime + 0.4f, hit, fallen, 0.15f, 260f);
        keyPath.Add((Duration, fallen, keyPath[^1].Item3));
        SetTransformCurves(keyClip, "DroppedKey", keyPath.ToArray(), linear: true);
        ActivationTrack keyActive = timeline.CreateTrack<ActivationTrack>(null, "Dropped Key");
        director.SetGenericBinding(keyActive, droppedKey);
        keyActive.CreateDefaultClip();
        SetLastClip(keyActive, KeyDropTime, Duration - KeyDropTime);
        AddAnimation(timeline, director, "Dropped Key Path", droppedKey.transform.parent.GetComponent<Animator>(), SaveClip(Folder, keyClip), 0f, Duration);

        // 사건 신호
        SignalTrack signals = timeline.CreateTrack<SignalTrack>(null, "Events");
        director.SetGenericBinding(signals, receiver);
        AddSignal(Folder, signals, receiver, "Opening_BigNoise", NoiseTime, cutscene.OnBigNoise);
        AddSignal(Folder, signals, receiver, "Opening_KeyDrop", KeyLandTime, cutscene.OnKeyDrop);
        AddSignal(Folder, signals, receiver, "Opening_Aftershock", AftershockTime, cutscene.OnAftershock);
        AddSignal(Folder, signals, receiver, "Opening_Unlock", UnlockTime, cutscene.OnUnlock);
        AddSignal(Folder, signals, receiver, "Opening_GateOpen", GateOpenTime, cutscene.OnGateOpen);

        EditorUtility.SetDirty(timeline);
        return timeline;
    }

    // ── 곡선 ──

    private static Vector3 GuardPosition((float time, Vector3 position, float yaw)[] keys, float time)
    {
        for (int i = 0; i < keys.Length - 1; i++)
        {
            if (time >= keys[i].time && time <= keys[i + 1].time)
            {
                float t = Mathf.InverseLerp(keys[i].time, keys[i + 1].time, time);
                return Vector3.Lerp(keys[i].position, keys[i + 1].position, t);
            }
        }

        return keys[^1].position;
    }

}
