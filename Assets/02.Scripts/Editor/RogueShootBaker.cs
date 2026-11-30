using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Rogue 쌍석궁 사격 모션 굽기. 소스 프리팹(Rogue_Procedural: 컨트롤러 + RogueMotionBake 컴포넌트)을 시나리오별로 재생하면서
/// 본 회전을 프레임마다 기록해 클립으로 만들고, 컴포넌트 없이 같은 모션이 나오는 컨트롤러(Rogue)를 구성한다.
/// 모션을 더 고치려면 Rogue_Procedural의 RogueMotionBake 수치를 바꾼 뒤 이 메뉴를 다시 실행한다.
/// </summary>
public static class RogueShootBaker
{
    private const string SourcePrefabPath = "Assets/03.Prefabs/Player/Rogue_Procedural.prefab";
    private const string SourceControllerPath = "Assets/04.Art/Rogue/Rogue_Dual.controller";
    private const string OutputDir = "Assets/04.Art/Rogue/Baked";
    private const string OutputControllerPath = "Assets/04.Art/Rogue/Rogue.controller";

    private const float Fps = 60f;
    private const float StepSeconds = 1f / Fps;

    // 평타 모션 한 주기(0.25 × 1.6초)와 우클릭 부채꼴 사격 길이(기획서: 준비 0.18초 + 복귀 0.22초, 판정은 0.18초 시점)
    private const float ShootSeconds = 0.4f;
    private const float HeavySeconds = 0.4f;

    private static readonly string[] ArmChain = { "upperarm", "lowerarm", "wrist", "hand", "handslot" };
    private static readonly BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

    private enum Scenario { Hold, ShootRight, ShootLeft, Heavy }

    [MenuItem("Tools/Player/Bake Rogue shoot")]
    public static void Bake()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SourcePrefabPath);
        if (!AssetDatabase.IsValidFolder(OutputDir))
            AssetDatabase.CreateFolder("Assets/04.Art/Rogue", "Baked");

        // 팔은 덮어쓰는 레이어(절대 회전), 몸통(척추·가슴·머리)은 가산 레이어(변화량만)라 달리기 기울기가 유지된다
        AnimationClip hold = BakeClip(prefab, "Rogue_Hold", Scenario.Hold, ArmPaths(prefab), RogueMotionBake.BreathSeconds, true, false);
        AnimationClip shootR = BakeClip(prefab, "Rogue_ShootR", Scenario.ShootRight, ArmPaths(prefab), ShootSeconds, false, false);
        AnimationClip shootL = BakeClip(prefab, "Rogue_ShootL", Scenario.ShootLeft, ArmPaths(prefab), ShootSeconds, false, false);
        AnimationClip heavy = BakeClip(prefab, "Rogue_Heavy", Scenario.Heavy, ArmPaths(prefab), HeavySeconds, false, false);
        AnimationClip torsoR = MakeAdditive(BakeClip(prefab, "Rogue_TorsoR", Scenario.ShootRight, TorsoPaths(prefab), ShootSeconds, false, true));
        AnimationClip torsoL = MakeAdditive(BakeClip(prefab, "Rogue_TorsoL", Scenario.ShootLeft, TorsoPaths(prefab), ShootSeconds, false, true));
        AnimationClip torsoHeavy = MakeAdditive(BakeClip(prefab, "Rogue_TorsoHeavy", Scenario.Heavy, TorsoPaths(prefab), HeavySeconds, false, true));

        AvatarMask armMask = BuildMask("ArmsRogue", true);
        AvatarMask torsoMask = BuildMask("TorsoRogue", false);
        BuildController(armMask, torsoMask, hold, shootR, shootL, heavy, torsoR, torsoL, torsoHeavy);
        AssetDatabase.SaveAssets();
        Debug.Log("Rogue shoot baked: " + OutputControllerPath);
    }

    // ---------------------------------------------------------------- 본 목록

    private static List<Transform> ArmPaths(GameObject prefab)
    {
        Transform model = prefab.transform.Find("Model");
        var bones = new List<Transform>();
        foreach (string side in new[] { "r", "l" })
        {
            foreach (string bone in ArmChain)
                bones.Add(model.GetComponentsInChildren<Transform>(true).First(t => t.name == bone + "." + side));
        }

        return bones;
    }

    private static List<Transform> TorsoPaths(GameObject prefab)
    {
        Transform model = prefab.transform.Find("Model");
        return new[] { "spine", "chest", "head" }
            .Select(name => model.GetComponentsInChildren<Transform>(true).First(t => t.name == name))
            .ToList();
    }

    // 클립 첫 프레임(쏘기 직전 = 기본 자세)을 기준 포즈로 삼아, 가산 레이어가 그 차이(반동 변화량)만 얹게 한다
    private static AnimationClip MakeAdditive(AnimationClip clip)
    {
        AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.hasAdditiveReferencePose = true;
        settings.additiveReferencePoseClip = clip;
        settings.additiveReferencePoseTime = 0f;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        EditorUtility.SetDirty(clip);
        return clip;
    }

    // ---------------------------------------------------------------- 기록과 클립 만들기

    // rotationOnly: 위치·크기 커브는 만들지 않는다 (가산 레이어용: 변화량은 회전만 필요하다)
    private static AnimationClip BakeClip(GameObject prefab, string name, Scenario scenario, List<Transform> sourceBones, float seconds, bool loop, bool rotationOnly)
    {
        GameObject go = Object.Instantiate(prefab);
        try
        {
            go.transform.rotation = Quaternion.identity;
            Transform model = go.transform.Find("Model");
            Animator animator = model.GetComponent<Animator>();
            RogueMotionBake comp = go.GetComponent<RogueMotionBake>();
            animator.Rebind();
            for (int i = 0; i < 4; i++)
                animator.Update(0.05f);

            float[] kickStart = (float[])typeof(RogueMotionBake).GetField("_kickStart", Private).GetValue(comp);
            float[] kickLength = (float[])typeof(RogueMotionBake).GetField("_kickLength", Private).GetValue(comp);
            float kickSeconds = (float)typeof(RogueMotionBake).GetField("_kickSeconds", Private).GetValue(comp);
            kickStart[0] = kickStart[1] = -100f;
            kickLength[0] = kickLength[1] = kickSeconds;

            // 소스와 같은 순서의 본을 인스턴스에서 찾는다
            var bones = sourceBones.Select(b => model.GetComponentsInChildren<Transform>(true).First(t => t.name == b.name)).ToList();

            switch (scenario)
            {
                case Scenario.ShootRight:
                    kickStart[RogueMotionBake.Right] = 0f;
                    animator.SetInteger("ComboIndex", 0);
                    animator.SetTrigger("Attack");
                    animator.Update(0.0001f);
                    break;
                case Scenario.ShootLeft:
                    kickStart[RogueMotionBake.Left] = 0f;
                    animator.SetInteger("ComboIndex", 1);
                    animator.SetTrigger("Attack");
                    animator.Update(0.0001f);
                    break;
                case Scenario.Heavy:
                    // 밑바탕 애니메이션은 대기 자세 그대로 두고, 부채꼴 동작은 컴포넌트가 만든다 (소스 컨트롤러의 Heavy 클립은 쓰지 않는다)
                    comp.StartFan(0f);
                    break;
            }

            int frames = Mathf.RoundToInt(seconds * Fps);
            var curves = new Dictionary<string, AnimationCurve>();
            for (int i = 0; i <= frames; i++)
            {
                float t = i * StepSeconds;
                if (i > 0)
                    animator.Update(scenario == Scenario.Hold ? 0f : StepSeconds);
                comp.Apply(t);

                foreach (Transform bone in bones)
                {
                    string path = AnimationUtility.CalculateTransformPath(bone, model);
                    if (!rotationOnly)
                    {
                        Add(curves, path, "m_LocalPosition.x", t, bone.localPosition.x);
                        Add(curves, path, "m_LocalPosition.y", t, bone.localPosition.y);
                        Add(curves, path, "m_LocalPosition.z", t, bone.localPosition.z);
                    }

                    Add(curves, path, "m_LocalRotation.x", t, bone.localRotation.x);
                    Add(curves, path, "m_LocalRotation.y", t, bone.localRotation.y);
                    Add(curves, path, "m_LocalRotation.z", t, bone.localRotation.z);
                    Add(curves, path, "m_LocalRotation.w", t, bone.localRotation.w);
                    if (!rotationOnly)
                    {
                        Add(curves, path, "m_LocalScale.x", t, bone.localScale.x);
                        Add(curves, path, "m_LocalScale.y", t, bone.localScale.y);
                        Add(curves, path, "m_LocalScale.z", t, bone.localScale.z);
                    }
                }
            }

            var clip = new AnimationClip { name = name, frameRate = Fps };
            foreach (KeyValuePair<string, AnimationCurve> pair in curves)
            {
                int split = pair.Key.LastIndexOf('|');
                clip.SetCurve(pair.Key.Substring(0, split), typeof(Transform), pair.Key.Substring(split + 1), pair.Value);
            }

            clip.EnsureQuaternionContinuity();
            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = loop;
            AnimationUtility.SetAnimationClipSettings(clip, settings);

            string assetPath = $"{OutputDir}/{name}.anim";
            AnimationClip existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(assetPath);
            if (existing != null)
            {
                EditorUtility.CopySerialized(clip, existing);
                Object.DestroyImmediate(clip);
                return existing;
            }

            AssetDatabase.CreateAsset(clip, assetPath);
            return clip;
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
    }

    private static void Add(Dictionary<string, AnimationCurve> curves, string path, string property, float time, float value)
    {
        string key = path + "|" + property;
        if (!curves.TryGetValue(key, out AnimationCurve curve))
            curves[key] = curve = new AnimationCurve();
        curve.AddKey(time, value);
    }

    // ---------------------------------------------------------------- 마스크와 컨트롤러

    // 팔 마스크: 양팔(손까지, 자식 포함). 몸통 마스크: 척추·가슴·머리(자식 제외). 하체와 다리는 기본 레이어가 맡는다.
    private static AvatarMask BuildMask(string name, bool arms)
    {
        string path = $"{OutputDir}/{name}.mask";
        AvatarMask mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(path);
        if (mask == null)
        {
            mask = new AvatarMask();
            AssetDatabase.CreateAsset(mask, path);
        }

        GameObject model = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/08.Assets/Character_Basic/Characters/fbx/Rogue.fbx"));
        try
        {
            Transform T(string n) => model.GetComponentsInChildren<Transform>(true).First(t => t.name == n);
            mask.transformCount = 0;
            if (arms)
            {
                mask.AddTransformPath(T("upperarm.r"), true);
                mask.AddTransformPath(T("upperarm.l"), true);
            }
            else
            {
                mask.AddTransformPath(T("spine"), false);
                mask.AddTransformPath(T("chest"), false);
                mask.AddTransformPath(T("head"), false);
            }
        }
        finally
        {
            Object.DestroyImmediate(model);
        }

        EditorUtility.SetDirty(mask);
        return mask;
    }

    private static void BuildController(AvatarMask armMask, AvatarMask torsoMask, AnimationClip hold, AnimationClip shootR, AnimationClip shootL,
                                        AnimationClip heavy, AnimationClip torsoR, AnimationClip torsoL, AnimationClip torsoHeavy)
    {
        // 기본 레이어(Idle/Run)와 FullBody(회피)는 소스 컨트롤러 것을 그대로 쓴다.
        // 컨트롤러 에셋은 지우지 않고 유지한다(지우면 GUID가 바뀌어 프리팹 참조가 끊긴다). 사격 레이어만 다시 만든다.
        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(OutputControllerPath) == null)
            AssetDatabase.CopyAsset(SourceControllerPath, OutputControllerPath);
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(OutputControllerPath);

        string[] shootLayers = { "ArmR", "ArmL", "BothArms", "Upper", "Arms", "Torso" };
        for (int i = controller.layers.Length - 1; i >= 0; i--)
        {
            if (shootLayers.Contains(controller.layers[i].name))
                controller.RemoveLayer(i);
        }

        // 팔: 덮어쓰는 레이어
        AnimatorStateMachine arms = AddLayer(controller, "Arms", armMask, AnimatorLayerBlendingMode.Override);
        AnimatorState holdState = arms.AddState("Hold");
        holdState.motion = hold;
        arms.defaultState = holdState;
        AddShootState(arms, holdState, "ShootR", shootR, 0);
        AddShootState(arms, holdState, "ShootL", shootL, 1);

        AnimatorState heavyState = arms.AddState("Heavy");
        heavyState.motion = heavy;
        AddReturn(heavyState, holdState);
        AnimatorStateTransition heavyAny = arms.AddAnyStateTransition(heavyState);
        heavyAny.duration = 0f;
        heavyAny.canTransitionToSelf = false;
        heavyAny.AddCondition(AnimatorConditionMode.If, 0, "Heavy");

        // 몸통: 가산 레이어 (달리기 기울기 위에 반동 변화량만 얹는다)
        AnimatorStateMachine torso = AddLayer(controller, "Torso", torsoMask, AnimatorLayerBlendingMode.Additive);
        AnimatorState idle = torso.AddState("Idle");
        torso.defaultState = idle;
        AddShootState(torso, idle, "TorsoR", torsoR, 0);
        AddShootState(torso, idle, "TorsoL", torsoL, 1);

        AnimatorState torsoHeavyState = torso.AddState("TorsoHeavy");
        torsoHeavyState.motion = torsoHeavy;
        AddReturn(torsoHeavyState, idle);
        AnimatorStateTransition torsoHeavyAny = torso.AddAnyStateTransition(torsoHeavyState);
        torsoHeavyAny.duration = 0f;
        torsoHeavyAny.canTransitionToSelf = false;
        torsoHeavyAny.AddCondition(AnimatorConditionMode.If, 0, "Heavy");

        // 순서: 사격 레이어 < Skill(스킬, 베이커가 만들지 않는 레이어) < FullBody(회피, 맨 위)
        // 사격 레이어를 다시 붙이면 Skill이 그 아래로 밀리므로 여기서 FullBody 바로 아래로 되돌린다.
        List<AnimatorControllerLayer> ordered = controller.layers.ToList();
        AnimatorControllerLayer full = ordered.First(l => l.name == "FullBody");
        ordered.Remove(full);
        AnimatorControllerLayer skill = ordered.FirstOrDefault(l => l.name == "Skill");
        if (skill != null)
        {
            ordered.Remove(skill);
            ordered.Add(skill);
        }

        ordered.Add(full);
        controller.layers = ordered.ToArray();

        EditorUtility.SetDirty(controller);
    }

    private static AnimatorStateMachine AddLayer(AnimatorController controller, string name, AvatarMask mask, AnimatorLayerBlendingMode blending)
    {
        controller.AddLayer(name);
        AnimatorControllerLayer[] layers = controller.layers;
        AnimatorControllerLayer layer = layers[layers.Length - 1];
        layer.avatarMask = mask;
        layer.defaultWeight = 1f;
        layer.blendingMode = blending;
        controller.layers = layers;
        return controller.layers.Last().stateMachine;
    }

    private static AnimatorState AddShootState(AnimatorStateMachine machine, AnimatorState hold, string name, AnimationClip clip, int comboIndex)
    {
        AnimatorState state = machine.AddState(name);
        state.motion = clip;
        state.speedParameterActive = true;      // 공속 배율: RogueAttack이 AttackSpeed를 채운다
        state.speedParameter = "AttackSpeed";
        AddReturn(state, hold);

        AnimatorStateTransition any = machine.AddAnyStateTransition(state);
        any.duration = 0f;
        any.canTransitionToSelf = true;
        any.AddCondition(AnimatorConditionMode.If, 0, "Attack");
        any.AddCondition(AnimatorConditionMode.Equals, comboIndex, "ComboIndex");
        return state;
    }

    private static void AddReturn(AnimatorState from, AnimatorState to)
    {
        AnimatorStateTransition back = from.AddTransition(to);
        back.hasExitTime = true;
        back.exitTime = 1f;
        back.duration = 0.05f;
    }
}
