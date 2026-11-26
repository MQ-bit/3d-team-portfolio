using System.Collections.Generic;
using System.Linq;
using BoneBreaker;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 광전사 대지 베기(우클릭) 도끼 궤적 굽기. Berserker 프리팹을 인스턴스로 띄워 Heavy 애니메이션을 60fps로 재생하면서
/// 실제 런타임과 같은 BladeRibbon을 돌려, 프레임마다 완성된 리본 메시를 저장한다. 결과는 BakedSweepData로 프리팹에 연결된다.
/// 모션(클립·windup 수치)이나 궤적 모양을 바꿨으면 이 메뉴를 다시 실행한다.
/// </summary>
public static class BerserkerHeavySweepBaker
{
    private const string PrefabPath = "Assets/03.Prefabs/Player/Berserker.prefab";
    private const string OutputDir = "Assets/04.Art/Berserker/Baked";
    private const string OutputPath = OutputDir + "/BerserkerHeavySweep.asset";
    private const float Fps = 60f;

    [MenuItem("Tools/Player/Bake Berserker heavy trail")]
    public static void Bake()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        Mesh[] frames;
        float startOffset;
        GameObject go = Object.Instantiate(prefab);
        try
        {
            frames = Record(go, out startOffset);
        }
        finally
        {
            Object.DestroyImmediate(go);
        }

        BakedSweepData data = Save(frames, startOffset);
        Assign(data);
        Debug.Log($"Berserker heavy trail baked: {frames.Length} frames -> {OutputPath}");
    }

    private static Mesh[] Record(GameObject go, out float startOffset)
    {
        go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        var serialized = new SerializedObject(go.GetComponent<BerserkerAttack>());
        var stats = (ClassStatsData)serialized.FindProperty("_classStats").objectReferenceValue;
        var source = (TrailRenderer)serialized.FindProperty("_axeTrails").GetArrayElementAtIndex(0).objectReferenceValue;
        float hit = stats.GetSkill(SkillSlot.Heavy).Get(Stat.Windup, 1);
        float from = Mathf.Max(0f, hit - BerserkerSwingTrail.HeavyLead);
        float until = hit + BerserkerSwingTrail.HeavyTail;
        float end = until + BerserkerSwingTrail.HeavyLifetime;

        Animator animator = go.GetComponentInChildren<Animator>();
        animator.Rebind();
        for (int i = 0; i < 4; i++)
            animator.Update(0.05f);
        animator.SetTrigger("Heavy");

        var ribbon = new BerserkerSwingTrail.BladeRibbon(go.transform, source, source.transform.localPosition);
        ribbon.SetLifetime(BerserkerSwingTrail.HeavyLifetime);
        ribbon.SetBand(BerserkerSwingTrail.HeavyBandInner, BerserkerSwingTrail.HeavyBandOuter);
        Gradient gradient = BerserkerSwingTrail.CreateGradient();
        var frames = new List<Mesh>();
        float step = 1f / Fps;
        int first = Mathf.CeilToInt(from * Fps);
        for (int i = 0; i * step <= end; i++)
        {
            float t = i * step;
            animator.Update(step);
            ribbon.Update(t >= from && t < until, t, gradient, from, hit, until);
            if (i < first)
                continue;

            Mesh frame = Object.Instantiate(ribbon.Mesh);
            frame.name = $"sweep_{frames.Count:D3}";
            frames.Add(frame);
        }

        ribbon.Dispose();
        startOffset = first * step;
        return frames.ToArray();
    }

    // 에셋 GUID를 유지하려고 기존 파일은 지우지 않고 안의 메시만 갈아 끼운다 (지우면 프리팹 참조가 끊긴다)
    private static BakedSweepData Save(Mesh[] frames, float startOffset)
    {
        if (!AssetDatabase.IsValidFolder(OutputDir))
            AssetDatabase.CreateFolder("Assets/04.Art/Berserker", "Baked");

        BakedSweepData data = AssetDatabase.LoadAssetAtPath<BakedSweepData>(OutputPath);
        if (data == null)
        {
            data = ScriptableObject.CreateInstance<BakedSweepData>();
            AssetDatabase.CreateAsset(data, OutputPath);
        }

        foreach (Mesh old in AssetDatabase.LoadAllAssetsAtPath(OutputPath).OfType<Mesh>())
            Object.DestroyImmediate(old, true);
        foreach (Mesh frame in frames)
            AssetDatabase.AddObjectToAsset(frame, data);

        data.Set(frames, Fps, startOffset);
        EditorUtility.SetDirty(data);
        AssetDatabase.SaveAssets();
        return data;
    }

    private static void Assign(BakedSweepData data)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            var serialized = new SerializedObject(root.GetComponent<BerserkerAttack>());
            serialized.FindProperty("_heavySweep").objectReferenceValue = data;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }
}
