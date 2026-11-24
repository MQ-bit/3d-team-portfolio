using System.Collections.Generic;
using BoneBreaker;
using BoneBreaker.Generation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 씬에 미리 놓인 바닥 메시의 Renderer에 바닥 렌더링 레이어(Ground)를 붙인다.
/// 바닥 데칼(인디케이터·균열·마법진 등)은 이 레이어가 붙은 표면에만 그려지므로, 고정 맵·테스트 씬의 바닥도 표시해야 데칼이 보인다.
/// 동적 맵은 DungeonBuilder가 만들 때 붙이므로 따로 할 필요 없다.
///
/// 바닥으로 보는 것:
///   1) DungeonKit의 걷는 조각(Floors, FoundationFront·Corner, StairsCenter)과 같은 메시를 쓰는 Renderer
///   2) 같은 오브젝트에 Ground 물리 레이어의 일반 콜라이더가 붙은 Renderer (테스트 씬의 Plane 등)
/// 씬을 새로 짓거나 바닥을 더 놓은 뒤 메뉴를 다시 실행한다. 이미 붙은 Renderer는 그대로 둔다.
/// </summary>
public static class GroundRenderingLayerMarker
{
    private const string KitPath = "Assets/06.ScriptableObjects/Dungeon/DungeonKit.asset";

    [MenuItem("Tools/BoneBreaker/바닥 렌더링 레이어 표시 (열린 씬)")]
    private static void MarkOpenScenes()
    {
        int total = 0;
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene scene = SceneManager.GetSceneAt(i);
            if (scene.isLoaded)
            {
                total += Mark(scene);
            }
        }

        Debug.Log($"[GroundRenderingLayerMarker] 바닥 Renderer {total}개에 Ground 렌더링 레이어를 붙였다");
    }

    /// <summary>scene의 바닥 Renderer에 Ground 렌더링 레이어를 붙이고, 새로 붙인 개수를 돌려준다. 바뀌면 씬을 더티로 표시한다.</summary>
    public static int Mark(Scene scene)
    {
        uint groundMask = GameLayers.GroundRenderingLayerMask;
        if (groundMask == 0)
        {
            Debug.LogError("[GroundRenderingLayerMarker] Rendering Layers에 'Ground'가 없다 (Project Settings > Tags and Layers)");
            return 0;
        }

        HashSet<Mesh> floorMeshes = FloorMeshes();
        int marked = 0;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (MeshRenderer meshRenderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if ((meshRenderer.renderingLayerMask & groundMask) != 0 || !IsFloor(meshRenderer, floorMeshes))
                {
                    continue;
                }

                Undo.RecordObject(meshRenderer, "바닥 렌더링 레이어 표시");
                meshRenderer.renderingLayerMask |= groundMask;
                PrefabUtility.RecordPrefabInstancePropertyModifications(meshRenderer);
                marked++;
            }
        }

        if (marked > 0)
        {
            EditorSceneManager.MarkSceneDirty(scene);
        }

        return marked;
    }

    private static bool IsFloor(MeshRenderer meshRenderer, HashSet<Mesh> floorMeshes)
    {
        if (meshRenderer.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null && floorMeshes.Contains(filter.sharedMesh))
        {
            return true;
        }

        foreach (Collider collider in meshRenderer.GetComponents<Collider>())
        {
            if (!collider.isTrigger && collider.gameObject.layer == GameLayers.Ground)
            {
                return true;
            }
        }

        return false;
    }

    private static HashSet<Mesh> FloorMeshes()
    {
        var meshes = new HashSet<Mesh>();
        DungeonKit kit = AssetDatabase.LoadAssetAtPath<DungeonKit>(KitPath);
        if (kit == null)
        {
            Debug.LogWarning($"[GroundRenderingLayerMarker] {KitPath}가 없어 Ground 물리 레이어 콜라이더로만 바닥을 찾는다");
            return meshes;
        }

        var pieces = new List<GameObject>();
        if (kit.Floors != null)
        {
            pieces.AddRange(kit.Floors);
        }

        pieces.Add(kit.FoundationFront);
        pieces.Add(kit.FoundationCorner);
        pieces.Add(kit.StairsCenter);
        foreach (GameObject piece in pieces)
        {
            if (piece == null)
            {
                continue;
            }

            foreach (MeshFilter filter in piece.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh != null)
                {
                    meshes.Add(filter.sharedMesh);
                }
            }
        }

        return meshes;
    }
}
