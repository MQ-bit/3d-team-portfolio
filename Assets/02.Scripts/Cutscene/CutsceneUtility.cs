using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 오프닝·엔딩 연출이 함께 쓰는 도구: 직업 프리팹을 외형만 남겨 세우기, 코드로 만드는 파티클 그림·머티리얼.
/// </summary>
public static class CutsceneUtility
{
    /// <summary>
    /// 프리팹을 parent 아래에 외형(렌더러·Animator·뼈대)만 남겨 만든다. 비활성 부모 아래에서 만들어 전투·입력 컴포넌트의 Awake가 돌지 않게 한다.
    /// Animator는 컨트롤러를 비워 Timeline이 직접 움직이게 할 수 있다.
    /// </summary>
    public static GameObject SpawnVisual(GameObject prefab, Transform parent, string objectName, bool clearController)
    {
        if (prefab == null || parent == null)
        {
            return null;
        }

        var holder = new GameObject("CutsceneHolder");
        holder.SetActive(false);
        GameObject visual = Object.Instantiate(prefab, parent.position, parent.rotation, holder.transform);
        visual.name = objectName;
        StripToVisual(visual, clearController);
        visual.transform.SetParent(parent, true);
        Object.Destroy(holder);
        return visual;
    }

    // 필요로 하는 쪽부터 지워지도록 여러 번 돈다
    private static void StripToVisual(GameObject root, bool clearController)
    {
        for (int pass = 0; pass < 12; pass++)
        {
            bool removedAny = false;
            Component[] components = root.GetComponentsInChildren<Component>(true);
            for (int i = components.Length - 1; i >= 0; i--)
            {
                Component component = components[i];
                if (component == null || IsVisual(component) || IsRequiredByOther(component))
                {
                    continue;
                }

                Object.DestroyImmediate(component);
                removedAny = true;
            }

            if (!removedAny)
            {
                break;
            }
        }

        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            // 스킬·이펙트용 파티클과 선은 숨긴다
            if (renderer is ParticleSystemRenderer or LineRenderer or TrailRenderer)
            {
                renderer.enabled = false;
            }
        }

        foreach (Animator animator in root.GetComponentsInChildren<Animator>(true))
        {
            animator.applyRootMotion = false;
            animator.updateMode = AnimatorUpdateMode.Normal;
            if (clearController)
            {
                animator.runtimeAnimatorController = null;
            }
        }
    }

    // 같은 오브젝트의 다른 컴포넌트가 [RequireComponent]로 필요로 하면 이번에는 남긴다 (그쪽이 먼저 지워진 뒤 다음 바퀴에 지운다).
    // 미리 거르지 않으면 DestroyImmediate가 실패하며 콘솔에 오류를 남긴다
    private static bool IsRequiredByOther(Component component)
    {
        System.Type type = component.GetType();
        foreach (Component other in component.GetComponents<Component>())
        {
            if (other == null || other == component || IsVisual(other))
            {
                continue;
            }

            foreach (object attribute in other.GetType().GetCustomAttributes(typeof(RequireComponent), true))
            {
                var require = (RequireComponent)attribute;
                if (Requires(require.m_Type0, type) || Requires(require.m_Type1, type) || Requires(require.m_Type2, type))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool Requires(System.Type required, System.Type type)
    {
        return required != null && required.IsAssignableFrom(type);
    }

    private static bool IsVisual(Component component)
    {
        return component is Transform or Animator or Renderer or MeshFilter or ParticleSystem or LODGroup or Light;
    }

    /// <summary>가운데가 진하고 가장자리로 갈수록 투명한 흰 점 (먼지·불빛).</summary>
    public static Texture2D SoftDot(List<Object> owned, int size = 32)
    {
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "CutsceneSoftDot", hideFlags = HideFlags.HideAndDontSave };
        var pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = new Vector2(x + 0.5f - size * 0.5f, y + 0.5f - size * 0.5f).magnitude / (size * 0.5f);
                float a = Mathf.Clamp01(1f - d);
                pixels[y * size + x] = new Color(1f, 1f, 1f, a * a);
            }
        }

        texture.SetPixels(pixels);
        texture.Apply(false);
        owned.Add(texture);
        return texture;
    }

    /// <summary>프로젝트 파티클 머티리얼(Berserker_Ember 등)과 같은 투명 설정의 URP 파티클 머티리얼.</summary>
    public static Material ParticleMaterial(Texture texture, bool additive, List<Object> owned)
    {
        var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null)
        {
            shader = Shader.Find("Sprites/Default");
        }

        var material = new Material(shader) { name = additive ? "CutsceneAdditive" : "CutsceneAlpha", hideFlags = HideFlags.HideAndDontSave };
        material.mainTexture = texture;
        if (material.HasProperty("_BaseMap"))
        {
            material.SetTexture("_BaseMap", texture);
        }

        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", additive ? 2f : 0f);
        material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        material.SetFloat("_DstBlendAlpha", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_ZWrite", 0f);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = (int)RenderQueue.Transparent;
        owned.Add(material);
        return material;
    }

    /// <summary>Emit으로만 뿜는 먼지 파티클 (실제 시간으로 움직인다).</summary>
    public static ParticleSystem DustSystem(Transform parent, Material material, Vector3 boxSize, Color colorA, Color colorB,
                                            Vector2 lifetime, Vector2 speed, Vector2 size, float gravity)
    {
        var go = new GameObject("Dust");
        go.transform.SetParent(parent, false);
        ParticleSystem system = go.AddComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        ParticleSystem.MainModule main = system.main;
        main.playOnAwake = false;
        main.loop = true;
        main.useUnscaledTime = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime.x, lifetime.y);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
        main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
        main.startColor = new ParticleSystem.MinMaxGradient(colorA, colorB);
        main.gravityModifier = gravity;
        main.maxParticles = 300;

        ParticleSystem.EmissionModule emission = system.emission;
        emission.rateOverTime = 0f;

        ParticleSystem.ShapeModule shape = system.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = boxSize;

        ParticleSystem.ColorOverLifetimeModule color = system.colorOverLifetime;
        color.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
        color.color = gradient;

        ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        system.Play();
        return system;
    }
}
