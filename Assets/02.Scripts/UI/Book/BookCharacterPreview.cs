using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

internal static class BookCharacterPreview
{
    private const int PreviewLayer = 31;
    private const int Width = 512;
    private const int Height = 640;

    public static Texture2D Capture(GameObject prefab, Color background)
    {
        var sourceRoot = new GameObject("Book preview source") { hideFlags = HideFlags.HideAndDontSave };
        sourceRoot.SetActive(false);
        try
        {
            GameObject model = Object.Instantiate(prefab, sourceRoot.transform, false);
            model.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            Animator animator = model.GetComponentInChildren<Animator>(true);
            if (animator != null && animator.runtimeAnimatorController != null)
            {
                foreach (AnimationClip clip in animator.runtimeAnimatorController.animationClips)
                {
                    if (clip.name.IndexOf("idle", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        clip.SampleAnimation(animator.gameObject, 0f);
                        break;
                    }
                }
            }

            return RenderModel(model, background);
        }
        finally
        {
            Object.Destroy(sourceRoot);
        }
    }

    private static Texture2D RenderModel(GameObject character, Color background)
    {
        var stage = new GameObject("Book character capture") { hideFlags = HideFlags.HideAndDontSave };
        stage.transform.position = new Vector3(6000f, 6000f, 0f);
        var bakedMeshes = new List<Mesh>();
        RenderTexture texture = null;
        Texture2D preview = null;
        RenderTexture previousTarget = RenderTexture.active;
        try
        {
            var toFront = Quaternion.Inverse(character.transform.rotation);
            var renderers = new List<(MeshRenderer Renderer, bool IsBody)>();
            foreach (Renderer source in character.GetComponentsInChildren<Renderer>(true))
            {
                if (!source.enabled || source.forceRenderingOff || source.shadowCastingMode == ShadowCastingMode.ShadowsOnly
                    || !IsVisibleInPrefab(source.transform, character.transform))
                {
                    continue;
                }

                Mesh mesh;
                if (source is SkinnedMeshRenderer skinned && skinned.sharedMesh != null)
                {
                    mesh = new Mesh();
                    bakedMeshes.Add(mesh);
                    skinned.BakeMesh(mesh);
                    mesh.RecalculateBounds();
                }
                else if (source is MeshRenderer && source.TryGetComponent(out MeshFilter filter))
                {
                    mesh = filter.sharedMesh;
                }
                else
                {
                    continue;
                }

                if (mesh == null)
                {
                    continue;
                }

                var visual = new GameObject("Character mesh", typeof(MeshFilter), typeof(MeshRenderer)) { layer = PreviewLayer };
                visual.transform.SetParent(stage.transform, false);
                visual.transform.localPosition = toFront * (source.transform.position - character.transform.position);
                visual.transform.localRotation = toFront * source.transform.rotation;
                visual.transform.localScale = source.transform.lossyScale;
                visual.GetComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer renderer = visual.GetComponent<MeshRenderer>();
                renderer.sharedMaterials = source.sharedMaterials;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderers.Add((renderer, source is SkinnedMeshRenderer));
            }

            if (renderers.Count == 0)
            {
                return null;
            }

            var cameraObject = new GameObject("Book character camera", typeof(Camera));
            cameraObject.transform.SetParent(stage.transform, false);
            Camera camera = cameraObject.GetComponent<Camera>();
            camera.enabled = false;
            camera.orthographic = true;
            camera.aspect = (float)Width / Height;
            camera.transform.rotation = Quaternion.LookRotation(new Vector3(-0.32f, -0.10f, -1f));
            camera.cullingMask = 1 << PreviewLayer;
            camera.useOcclusionCulling = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            // 배경은 투명으로 찍어 초상화 카드 바탕과 뒤의 직업색 빛이 그대로 비치게 한다
            background.a = 0f;
            camera.backgroundColor = background;
            camera.allowHDR = false;
            camera.allowMSAA = false;

            // Fit using view-aligned mesh bounds so hands and weapons remain inside the preview.
            var toView = Quaternion.Inverse(camera.transform.rotation);
            Vector3 min = Vector3.one * float.PositiveInfinity;
            Vector3 max = Vector3.one * float.NegativeInfinity;
            Vector3 bodyMin = min;
            Vector3 bodyMax = max;
            bool hasBody = false;
            foreach ((MeshRenderer renderer, bool isBody) in renderers)
            {
                Bounds bounds = renderer.GetComponent<MeshFilter>().sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = bounds.center + Vector3.Scale(bounds.extents,
                        new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                    Vector3 view = toView * (renderer.transform.TransformPoint(corner) - stage.transform.position);
                    min = Vector3.Min(min, view);
                    max = Vector3.Max(max, view);
                    if (isBody)
                    {
                        bodyMin = Vector3.Min(bodyMin, view);
                        bodyMax = Vector3.Max(bodyMax, view);
                        hasBody = true;
                    }
                }
            }

            Vector3 bodyCenter = hasBody ? (bodyMin + bodyMax) * 0.5f : (min + max) * 0.5f;
            float foot = hasBody ? bodyMin.y : min.y;
            Vector3 size = max - min;
            float halfWidth = Mathf.Max(bodyCenter.x - min.x, max.x - bodyCenter.x);
            const float footOffset = 0.72f;
            float halfHeight = Mathf.Max(
                (max.y - foot) / (footOffset + 0.90f),
                (foot - min.y) / (0.95f - footOffset),
                halfWidth / (camera.aspect * 0.92f),
                0.1f);
            camera.orthographicSize = halfHeight;
            camera.transform.localPosition = camera.transform.rotation *
                new Vector3(bodyCenter.x, foot + halfHeight * footOffset, min.z - 2f);
            camera.farClipPlane = size.z + 4f;

            float lightScale = Mathf.Max(size.y, 0.5f);
            Vector3 subject = camera.transform.rotation * bodyCenter;
            AddLight(stage.transform, subject + camera.transform.rotation * new Vector3(-0.55f, 0.8f, -0.8f) * lightScale,
                new Color(1f, 0.98f, 0.96f), 1.9f, lightScale);
            AddLight(stage.transform, subject + camera.transform.rotation * new Vector3(0.65f, 0.25f, -0.55f) * lightScale,
                new Color(0.94f, 0.97f, 1f), 0.7f, lightScale);

            texture = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32);
            camera.targetTexture = texture;
            BookPageCapture.Render(camera, texture);
            RenderTexture.active = texture;
            preview = new Texture2D(Width, Height, TextureFormat.RGBA32, false)
            {
                name = "Book full body snapshot",
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            preview.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
            preview.Apply(false, true);
            return preview;
        }
        catch
        {
            if (preview != null)
            {
                Object.Destroy(preview);
            }

            throw;
        }
        finally
        {
            RenderTexture.active = previousTarget;
            stage.SetActive(false);
            Object.Destroy(stage);
            if (texture != null)
            {
                RenderTexture.ReleaseTemporary(texture);
            }
            foreach (Mesh mesh in bakedMeshes)
            {
                Object.Destroy(mesh);
            }
        }
    }

    private static bool IsVisibleInPrefab(Transform visual, Transform model)
    {
        for (Transform node = visual; node != model; node = node.parent)
        {
            if (!node.gameObject.activeSelf)
            {
                return false;
            }
        }

        return true;
    }

    private static void AddLight(Transform stage, Vector3 position, Color color, float intensity, float scale)
    {
        var lightObject = new GameObject("Book character light", typeof(Light));
        lightObject.transform.SetParent(stage, false);
        lightObject.transform.localPosition = position;
        Light light = lightObject.GetComponent<Light>();
        light.type = LightType.Point;
        light.color = color;
        light.range = scale * 3f;
        light.intensity = intensity * scale * scale;
        light.cullingMask = 1 << PreviewLayer;
    }
}
