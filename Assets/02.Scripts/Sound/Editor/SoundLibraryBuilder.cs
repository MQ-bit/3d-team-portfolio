using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace BoneBreaker.EditorTools
{
    /// <summary>
    /// 소리 목록(SoundLibrary)을 큐 에셋에서 자동으로 만든다. 06.ScriptableObjects/Sound 아래에서 큐가 생기거나 지워지거나 옮겨지면 다시 만든다.
    /// 그래서 새 소리는 자기 파트 폴더에 큐를 만들기만 하면 목록에 들어간다 (소리 목록 에셋을 직접 고치지 않는다).
    /// </summary>
    [InitializeOnLoad]
    public sealed class SoundLibraryBuilder : AssetPostprocessor, IPreprocessBuildWithReport
    {
        public const string SoundRoot = "Assets/06.ScriptableObjects/Sound";
        public const string LibraryPath = SoundRoot + "/SoundLibrary.asset";

        private static bool _scheduled;

        // 에셋이 바뀐 직후의 다시 만들기는 에디터가 다음 틱에 돌린다. Unity 창이 뒤에 있어 늦어져도
        // 플레이 시작·빌드 직전에 한 번 더 만들어 빠진 큐가 없게 한다
        static SoundLibraryBuilder()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingEditMode)
                {
                    Rebuild();
                }
            };
        }

        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            Rebuild();
        }

        [MenuItem("BoneBreaker/Sound/소리 목록 다시 만들기")]
        public static void Rebuild()
        {
            _scheduled = false;
            SoundLibrary library = AssetDatabase.LoadAssetAtPath<SoundLibrary>(LibraryPath);
            if (library == null)
            {
                return;
            }

            var cues = new List<SoundCue>();
            var paths = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:SoundCue", new[] { SoundRoot }))
            {
                paths.Add(AssetDatabase.GUIDToAssetPath(guid));
            }

            // 경로 순으로 넣어 에셋 내용이 늘 같은 순서가 되게 한다 (머지 때 차이를 줄인다)
            paths.Sort(System.StringComparer.Ordinal);
            foreach (string path in paths)
            {
                SoundCue cue = AssetDatabase.LoadAssetAtPath<SoundCue>(path);
                if (cue != null)
                {
                    cues.Add(cue);
                }
            }

            if (SameCues(library.Cues, cues))
            {
                return;
            }

            library.EditorSetCues(cues);
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssetIfDirty(library);
            Debug.Log($"[Sound] 소리 목록을 다시 만들었습니다 (큐 {cues.Count}개).");
        }

        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (_scheduled)
            {
                return;
            }

            if (Touches(imported) || Touches(deleted) || Touches(moved) || Touches(movedFrom))
            {
                _scheduled = true;
                EditorApplication.delayCall += Rebuild;
            }
        }

        private static bool Touches(string[] paths)
        {
            foreach (string path in paths)
            {
                if (path.StartsWith(SoundRoot + "/") && path.EndsWith(".asset") && path != LibraryPath)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool SameCues(IReadOnlyList<SoundCue> current, List<SoundCue> next)
        {
            if (current == null || current.Count != next.Count)
            {
                return false;
            }

            for (int i = 0; i < next.Count; i++)
            {
                if (current[i] != next[i])
                {
                    return false;
                }
            }

            return true;
        }
    }
}
