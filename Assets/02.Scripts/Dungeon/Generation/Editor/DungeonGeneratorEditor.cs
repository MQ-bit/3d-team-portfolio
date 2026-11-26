using System.IO;
using UnityEditor;
using UnityEngine;

namespace BoneBreaker.Generation.Editor
{
    /// <summary>
    /// 생성기 인스펙터에 바로 만들어 보는 버튼과 마지막 결과 요약을 붙인다.
    /// 에디터에서 만든 맵은 씬에 저장되지 않는다 (플레이하면 다시 만든다).
    /// </summary>
    [CustomEditor(typeof(DungeonGenerator))]
    public class DungeonGeneratorEditor : UnityEditor.Editor
    {
        private const string PreviewFolder = "Temp/DungeonPreview";

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var generator = (DungeonGenerator)target;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("만들어 보기", EditorStyles.boldLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("생성"))
                {
                    generator.Generate(generator.Seed);
                }

                if (GUILayout.Button("다음 시드"))
                {
                    ChangeSeed(generator, generator.Seed + 1);
                }

                if (GUILayout.Button("무작위 시드"))
                {
                    ChangeSeed(generator, Random.Range(1, 100000));
                }

                if (GUILayout.Button("지우기"))
                {
                    generator.Clear();
                }
            }

            if (GUILayout.Button("위에서 본 칸 그림 저장 (Temp/DungeonPreview)") && generator.Plan != null)
            {
                Directory.CreateDirectory(PreviewFolder);
                string path = $"{PreviewFolder}/seed_{generator.UsedSeed}.png";
                MapPreview.Save(generator.Plan, path);
                EditorUtility.RevealInFinder(path);
            }

            DrawSummary(generator);
        }

        private static void ChangeSeed(DungeonGenerator generator, int seed)
        {
            Undo.RecordObject(generator, "Change Dungeon Seed");
            generator.SetSeed(seed);
            EditorUtility.SetDirty(generator);
            generator.Generate(seed);
        }

        private static void DrawSummary(DungeonGenerator generator)
        {
            MapPlan plan = generator.Plan;
            if (plan == null)
            {
                EditorGUILayout.HelpBox("아직 만든 맵이 없습니다. '생성'을 누르거나 플레이하세요.", MessageType.Info);
                return;
            }

            MapValidator.Report report = generator.LastReport;
            var roles = new System.Text.StringBuilder();
            foreach (Zone zone in plan.MainPath)
            {
                roles.Append(RoleLetter(zone.Role)).Append(zone.Level).Append(' ');
            }

            EditorGUILayout.HelpBox(
                $"시드 {generator.UsedSeed}  |  메인 길 {plan.MainPath.Count}구역  |  잔가지 {plan.Branches.Count}개  |  넓은 방 {plan.Halls.Count}개  |  높이 변화 {report.LevelChanges}번\n" +
                $"메인 길(역할+높이): {roles}\n" +
                "S 시작 · J 감옥 · B 막힌 벽 · A 전투장 · E 탈출 · N 보통",
                MessageType.None);
        }

        private static char RoleLetter(ZoneRole role)
        {
            switch (role)
            {
                case ZoneRole.Start: return 'S';
                case ZoneRole.Jail: return 'J';
                case ZoneRole.BlockedWall: return 'B';
                case ZoneRole.Arena: return 'A';
                case ZoneRole.Escape: return 'E';
                default: return 'N';
            }
        }
    }
}
