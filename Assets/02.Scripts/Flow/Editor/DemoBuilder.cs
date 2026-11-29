using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace BoneBreaker.EditorTools
{
    /// <summary>
    /// 시연용 Windows 빌드 (11/29). Build Settings에 켜 둔 씬(타이틀 → 직업 선택 → 오프닝 → 던전 → 엔딩)을 정식 빌드로 만든다.
    /// 개발 빌드가 아니라 디버그 키(DebugCheats·PlayerSwitcher)는 동작하지 않고, 비상 메뉴(F12)만 남는다.
    /// 결과물: 프로젝트 폴더/Builds/BoneBreaker_날짜_시간/BoneBreaker.exe (Builds는 git에서 무시된다)
    /// 메뉴: Tools/Build/시연 빌드 (Windows). 에디터를 닫은 상태에서는 배치 모드로도 부를 수 있다:
    ///   Unity.exe -batchmode -quit -projectPath . -executeMethod BoneBreaker.EditorTools.DemoBuilder.BuildFromCommandLine -logFile build.log
    /// </summary>
    public static class DemoBuilder
    {
        [MenuItem("Tools/Build/시연 빌드 (Windows)")]
        private static void BuildFromMenu()
        {
            BuildReport report = Build();
            if (report != null && report.summary.result == BuildResult.Succeeded)
            {
                EditorUtility.RevealInFinder(report.summary.outputPath);
            }
        }

        public static void BuildFromCommandLine()
        {
            BuildReport report = Build();
            EditorApplication.Exit(report != null && report.summary.result == BuildResult.Succeeded ? 0 : 1);
        }

        private static BuildReport Build()
        {
            string[] scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
            if (scenes.Length == 0)
            {
                Debug.LogError("[DemoBuilder] Build Settings에 켜 둔 씬이 없습니다.");
                return null;
            }

            string projectRoot = Path.GetDirectoryName(Application.dataPath);
            string folder = Path.Combine(projectRoot, "Builds", $"{PlayerSettings.productName}_{DateTime.Now:MMdd_HHmm}");
            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = Path.Combine(folder, PlayerSettings.productName + ".exe"),
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None,   // 정식 빌드 (Development Build 아님)
            };

            Debug.Log($"[DemoBuilder] 빌드 시작: {string.Join(" → ", scenes.Select(Path.GetFileNameWithoutExtension))}");
            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;
            if (summary.result == BuildResult.Succeeded)
            {
                Debug.Log($"[DemoBuilder] 빌드 성공: {summary.outputPath} ({summary.totalSize / (1024f * 1024f):0} MB, {summary.totalTime.TotalSeconds:0}초)");
            }
            else
            {
                Debug.LogError($"[DemoBuilder] 빌드 실패: {summary.result}, 오류 {summary.totalErrors}개");
            }

            return report;
        }
    }
}
