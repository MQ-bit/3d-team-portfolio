using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Playables;
using UnityEngine.Rendering.Universal;
using UnityEngine.Timeline;
using UnityEngine.UI;

/// <summary>
/// 컷신 씬 빌더(OpeningSceneBuilder·EndingSceneBuilder)가 함께 쓰는 도구: 배치, 카메라·화면 덮개, Timeline 트랙·클립·신호, 곡선, 에셋 저장.
/// 움직이는 물체는 원점에 둔 리그(Animator)의 자식으로 두고 자식 경로로 곡선을 만든다. Animator 자신의 위치 곡선은 루트 모션(상대 이동)이 되기 때문이다.
/// </summary>
public static class CutsceneBuilderUtility
{
    public static void Bar(Transform parent, Material material, Vector3 local, Vector3 scale, PrimitiveType type, float rollX)
    {
        var bar = GameObject.CreatePrimitive(type);
        Object.DestroyImmediate(bar.GetComponent<Collider>());
        bar.transform.SetParent(parent, false);
        bar.transform.localPosition = local;
        bar.transform.localRotation = Quaternion.Euler(rollX, 0f, 0f);
        bar.transform.localScale = scale;
        bar.GetComponent<MeshRenderer>().sharedMaterial = material;
    }


    /// <summary>원점에 둔 리그(Animator) → CameraPivot(Timeline이 움직임) → Camera(진동). rig를 돌려준다.</summary>
    public static Transform BuildCamera(Vector3 startPosition, Quaternion startRotation, out Transform shakeTarget)
    {
        var rig = new GameObject("CameraRig");
        rig.AddComponent<Animator>();
        var cameraObject = new GameObject("Camera");
        cameraObject.tag = "MainCamera";
        Transform pivot = new GameObject("CameraPivot").transform;
        pivot.SetParent(rig.transform, false);
        cameraObject.transform.SetParent(pivot, false);
        Camera camera = cameraObject.AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.black;
        camera.fieldOfView = 40f;
        camera.nearClipPlane = 0.1f;
        camera.farClipPlane = 60f;
        cameraObject.AddComponent<AudioListener>();
        UniversalAdditionalCameraData data = cameraObject.GetComponent<UniversalAdditionalCameraData>() ??
                                             cameraObject.AddComponent<UniversalAdditionalCameraData>();
        data.renderPostProcessing = true;
        shakeTarget = cameraObject.transform;
        pivot.SetPositionAndRotation(startPosition, startRotation);
        return rig.transform;
    }


    public static void BuildUi(out CanvasGroup fade, out CanvasGroup skipHint)
    {
        var canvasObject = new GameObject("CutsceneUI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        var fadeObject = new GameObject("Fade", typeof(RectTransform), typeof(Image), typeof(CanvasGroup), typeof(Animator));
        Stretch((RectTransform)fadeObject.transform, canvasObject.transform);
        fadeObject.GetComponent<Image>().color = Color.black;
        fadeObject.GetComponent<Image>().raycastTarget = false;
        fade = fadeObject.GetComponent<CanvasGroup>();
        fade.alpha = 1f;
        fade.blocksRaycasts = false;

        var hintObject = new GameObject("SkipHint", typeof(RectTransform), typeof(Text), typeof(CanvasGroup));
        var hintRect = (RectTransform)hintObject.transform;
        hintRect.SetParent(canvasObject.transform, false);
        hintRect.anchorMin = hintRect.anchorMax = hintRect.pivot = new Vector2(1f, 0f);
        hintRect.anchoredPosition = new Vector2(-48f, 40f);
        hintRect.sizeDelta = new Vector2(600f, 50f);
        Text text = hintObject.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 28;
        text.alignment = TextAnchor.LowerRight;
        text.color = new Color(1f, 1f, 1f, 0.75f);
        text.text = "한 번 더 누르면 건너뜁니다";
        text.raycastTarget = false;
        skipHint = hintObject.GetComponent<CanvasGroup>();
        skipHint.alpha = 0f;
        skipHint.blocksRaycasts = false;
    }

    /// <summary>검은 덮개와 같은 캔버스에, 그 아래에 그려지는 색 덮개(Timeline이 투명도를 움직인다)를 더한다. 번쩍임·흰 화면 페이드용.</summary>
    public static CanvasGroup AddOverlay(CanvasGroup fade, string overlayName, Color color)
    {
        var overlay = new GameObject(overlayName, typeof(RectTransform), typeof(Image), typeof(CanvasGroup), typeof(Animator));
        Stretch((RectTransform)overlay.transform, fade.transform.parent);
        overlay.transform.SetSiblingIndex(fade.transform.GetSiblingIndex());
        Image image = overlay.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        CanvasGroup group = overlay.GetComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = false;
        return group;
    }

    public static void Stretch(RectTransform rect, Transform parent)
    {
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    /// <summary>root에 CutscenePlayer를 붙이고 연결한다. Timeline은 실제 시간으로 한 번 재생하고 끝나면 멈춘다.</summary>
    public static CutscenePlayer AddPlayer(GameObject root, PlayableDirector director, Transform shakeTarget, CanvasGroup fade,
                                           CanvasGroup skipHint, string nextScene, bool autoPlay)
    {
        director.playOnAwake = false;
        director.extrapolationMode = DirectorWrapMode.None;
        director.timeUpdateMode = DirectorUpdateMode.UnscaledGameTime;

        CutscenePlayer player = root.AddComponent<CutscenePlayer>();
        var serialized = new SerializedObject(player);
        serialized.FindProperty("_director").objectReferenceValue = director;
        serialized.FindProperty("_autoPlay").boolValue = autoPlay;
        serialized.FindProperty("_shakeTarget").objectReferenceValue = shakeTarget;
        serialized.FindProperty("_fade").objectReferenceValue = fade;
        serialized.FindProperty("_skipHint").objectReferenceValue = skipHint;
        serialized.FindProperty("_nextScene").stringValue = nextScene;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        return player;
    }

    public static Quaternion Look(Vector3 from, Vector3 to) => Quaternion.LookRotation(to - from, Vector3.up);

    public static void AddAnimation(TimelineAsset timeline, PlayableDirector director, string trackName, Animator target,
                                     AnimationClip clip, float start, float duration)
    {
        AnimationTrack track = timeline.CreateTrack<AnimationTrack>(null, trackName);
        track.trackOffset = TrackOffset.ApplyTransformOffsets;
        director.SetGenericBinding(track, target);
        TimelineClip timelineClip = track.CreateClip(clip);
        timelineClip.start = start;
        timelineClip.duration = duration;
    }

    public static void AddBodyClip(AnimationTrack track, string fbxPath, string clipName, float start, float duration)
    {
        AnimationClip source = null;
        foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(fbxPath))
        {
            if (asset is AnimationClip clip && clip.name == clipName)
            {
                source = clip;
            }
        }

        if (source == null)
        {
            Debug.LogWarning($"[CutsceneBuilder] {fbxPath}에 {clipName} 클립이 없습니다.");
            return;
        }

        TimelineClip timelineClip = track.CreateClip(source);
        timelineClip.start = start;
        timelineClip.duration = duration;
        timelineClip.displayName = clipName;
        if (timelineClip.asset is AnimationPlayableAsset playable)
        {
            playable.loop = AnimationPlayableAsset.LoopMode.On;
            playable.removeStartOffset = true;
        }
    }

    public static void SetLastClip(TrackAsset track, float start, float duration)
    {
        foreach (TimelineClip clip in track.GetClips())
        {
            clip.start = start;
            clip.duration = duration;
        }
    }

    public static void AddSignal(string folder, SignalTrack track, SignalReceiver receiver, string signalName, float time, UnityAction action)
    {
        string path = $"{folder}/{signalName}.signal";
        AssetDatabase.DeleteAsset(path);
        SignalAsset signal = ScriptableObject.CreateInstance<SignalAsset>();
        AssetDatabase.CreateAsset(signal, path);
        SignalEmitter emitter = track.CreateMarker<SignalEmitter>(time);
        emitter.asset = signal;
        emitter.retroactive = false;
        emitter.emitOnce = true;

        var reaction = new UnityEvent();
        UnityEventTools.AddPersistentListener(reaction, action);
        receiver.AddReaction(signal, reaction);
    }

    public static (float, Vector3, Quaternion)[] ToKeys((float time, Vector3 position, float yaw)[] keys)
    {
        var result = new (float, Vector3, Quaternion)[keys.Length];
        for (int i = 0; i < keys.Length; i++)
        {
            result[i] = (keys[i].time, keys[i].position, Quaternion.Euler(0f, keys[i].yaw, 0f));
        }

        return result;
    }

    // 포물선으로 튀어 가며 돈다. 시작 점은 이미 들어 있다고 보고 중간·끝 점만 넣는다
    public static void AddArc(List<(float, Vector3, Quaternion)> keys, float start, float end, Vector3 from, Vector3 to,
                               float height, float spinDegrees, Vector3? tumble = null)
    {
        Quaternion startRotation = keys.Count > 0 ? keys[^1].Item3 : Quaternion.identity;
        const int steps = 8;
        for (int i = 1; i <= steps; i++)
        {
            float t = i / (float)steps;
            Vector3 position = Vector3.Lerp(from, to, t) + Vector3.up * (4f * height * t * (1f - t));
            Vector3 extra = tumble ?? Vector3.zero;
            Quaternion rotation = startRotation * Quaternion.Euler(extra.x * t, spinDegrees * t + extra.y * t, extra.z * t);
            keys.Add((Mathf.Lerp(start, end, t), position, rotation));
        }
    }

    public static void SetTransformCurves(AnimationClip clip, string path, (float time, Vector3 position, Quaternion rotation)[] keys, bool linear = false)
    {
        var curves = new AnimationCurve[7];
        for (int c = 0; c < curves.Length; c++)
        {
            curves[c] = new AnimationCurve();
        }

        Quaternion previous = keys[0].rotation;
        foreach ((float time, Vector3 position, Quaternion rotation) in keys)
        {
            // 쿼터니언 부호를 이어서 보간이 먼 쪽으로 돌지 않게 한다
            Quaternion q = Quaternion.Dot(previous, rotation) < 0f ? new Quaternion(-rotation.x, -rotation.y, -rotation.z, -rotation.w) : rotation;
            previous = q;
            float[] values = { position.x, position.y, position.z, q.x, q.y, q.z, q.w };
            for (int c = 0; c < curves.Length; c++)
            {
                curves[c].AddKey(new Keyframe(time, values[c]));
            }
        }

        for (int c = 0; c < curves.Length; c++)
        {
            for (int k = 0; k < curves[c].length; k++)
            {
                if (linear)
                {
                    AnimationUtility.SetKeyLeftTangentMode(curves[c], k, AnimationUtility.TangentMode.Linear);
                    AnimationUtility.SetKeyRightTangentMode(curves[c], k, AnimationUtility.TangentMode.Linear);
                }
                else
                {
                    AnimationUtility.SetKeyLeftTangentMode(curves[c], k, AnimationUtility.TangentMode.ClampedAuto);
                    AnimationUtility.SetKeyRightTangentMode(curves[c], k, AnimationUtility.TangentMode.ClampedAuto);
                }
            }
        }

        string[] properties = { "m_LocalPosition.x", "m_LocalPosition.y", "m_LocalPosition.z", "m_LocalRotation.x", "m_LocalRotation.y", "m_LocalRotation.z", "m_LocalRotation.w" };
        for (int c = 0; c < curves.Length; c++)
        {
            clip.SetCurve(path, typeof(Transform), properties[c], curves[c]);
        }

        clip.EnsureQuaternionContinuity();
    }

    public static AnimationCurve Smooth(params (float time, float value)[] keys)
    {
        var curve = new AnimationCurve();
        foreach ((float time, float value) in keys)
        {
            curve.AddKey(new Keyframe(time, value));
        }

        for (int k = 0; k < curve.length; k++)
        {
            AnimationUtility.SetKeyLeftTangentMode(curve, k, AnimationUtility.TangentMode.ClampedAuto);
            AnimationUtility.SetKeyRightTangentMode(curve, k, AnimationUtility.TangentMode.ClampedAuto);
        }

        return curve;
    }

    public static AnimationClip SaveClip(string folder, AnimationClip clip)
    {
        string path = $"{folder}/{clip.name}.anim";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(clip, path);
        return clip;
    }

    public static Material SaveMaterial(string folder, string materialName, Color color, float metallic, float smoothness)
    {
        string path = $"{folder}/{materialName}.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = materialName };
            AssetDatabase.CreateAsset(material, path);
        }

        material.SetColor("_BaseColor", color);
        material.SetFloat("_Metallic", metallic);
        material.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(material);
        return material;
    }

    public static GameObject Place(GameObject prefab, Transform parent, Vector3 position, float yaw)
    {
        if (prefab == null)
        {
            return null;
        }

        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        instance.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        return instance;
    }

    public static GameObject Spawn(string assetPath, Transform parent, Vector3 position, float yaw)
    {
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
        if (asset == null)
        {
            Debug.LogWarning("[CutsceneBuilder] 에셋이 없습니다: " + assetPath);
            return new GameObject(Path.GetFileNameWithoutExtension(assetPath));
        }

        var instance = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
        instance.transform.localPosition = position;
        instance.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        return instance;
    }

    public static Transform NewPoint(string pointName, Vector3 position)
    {
        Transform point = new GameObject(pointName).transform;
        point.position = position;
        return point;
    }

    public static void SetArray(SerializedProperty property, Object[] values)
    {
        property.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++)
        {
            property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }
    }

    public static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
        {
            return;
        }

        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
