using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace BoneBreaker.EditorTools
{
    /// <summary>
    /// 사운드 에디터 메뉴 (BoneBreaker/Sound).
    /// - 기본 에셋 만들기: 소리 목록·전체 설정·스킬 소리 짝·매니저 프리팹이 없을 때만 만든다.
    /// - 이름표 점검: SoundId 상수와 큐 에셋의 짝, 아직 소리 파일이 없는 이름표를 보여 준다.
    /// - 직접 붙은 AudioSource 찾기: 매니저 밖에서 소리를 내는 곳을 찾는다.
    /// 큐 에셋은 Project 창에서 Create/BoneBreaker/Sound/Sound Cue로 자기 파트 폴더에 만든다. 소리 목록은 SoundLibraryBuilder가 자동으로 채운다.
    /// </summary>
    public static class SoundAssetGenerator
    {
        private const string SoundRoot = SoundLibraryBuilder.SoundRoot;
        private const string PrefabFolder = "Assets/03.Prefabs/Sound";
        private const string PrefabPath = PrefabFolder + "/SoundManager.prefab";

        [MenuItem("BoneBreaker/Sound/기본 에셋 만들기 (없는 것만)")]
        public static void CreateDefaults()
        {
            SoundLibrary library = LoadOrCreate<SoundLibrary>(SoundLibraryBuilder.LibraryPath, out _);

            SoundSettings settings = LoadOrCreate<SoundSettings>(SoundRoot + "/SoundSettings.asset", out bool settingsCreated);
            if (settingsCreated)
            {
                settings.EditorSetDucks(DefaultDucks());
                EditorUtility.SetDirty(settings);
            }

            SkillSoundMap skillMap = LoadOrCreate<SkillSoundMap>(SoundRoot + "/SkillSoundMap.asset", out bool mapCreated);
            if (mapCreated)
            {
                FillSkillMap(skillMap);
                EditorUtility.SetDirty(skillMap);
            }

            CreatePrefab(library, settings, skillMap);
            AssetDatabase.SaveAssets();
            SoundLibraryBuilder.Rebuild();
        }

        [MenuItem("BoneBreaker/Sound/스킬 소리 짝 기본값으로 되돌리기")]
        public static void ResetSkillMap()
        {
            SkillSoundMap skillMap = AssetDatabase.LoadAssetAtPath<SkillSoundMap>(SoundRoot + "/SkillSoundMap.asset");
            if (skillMap == null)
            {
                return;
            }

            FillSkillMap(skillMap);
            EditorUtility.SetDirty(skillMap);
            AssetDatabase.SaveAssetIfDirty(skillMap);
        }

        [MenuItem("BoneBreaker/Sound/이름표 점검")]
        public static void CheckIds()
        {
            SoundLibraryBuilder.Rebuild();
            SoundLibrary library = AssetDatabase.LoadAssetAtPath<SoundLibrary>(SoundLibraryBuilder.LibraryPath);
            if (library == null)
            {
                Debug.LogWarning("[Sound] 소리 목록 에셋이 없습니다. '기본 에셋 만들기'를 먼저 누르세요.");
                return;
            }

            var ids = new HashSet<string>();
            foreach (FieldInfo field in typeof(SoundId).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                if (field.IsLiteral && field.FieldType == typeof(string) && field.GetRawConstantValue() is string value &&
                    value.Length > 0)
                {
                    ids.Add(value);
                }
            }

            var keys = new HashSet<string>();
            var withClip = new HashSet<string>();
            foreach (SoundCue cue in library.Cues)
            {
                if (cue == null)
                {
                    continue;
                }

                string key = SoundLibrary.ParseKey(cue.name, out _);
                keys.Add(key);
                if (cue.HasClip)
                {
                    withClip.Add(key);
                }
            }

            var noCue = new List<string>();
            var empty = new List<string>();
            foreach (string id in ids)
            {
                if (!keys.Contains(id))
                {
                    noCue.Add(id);
                }
                else if (!withClip.Contains(id))
                {
                    empty.Add(id);
                }
            }

            var noId = new List<string>();
            foreach (string key in keys)
            {
                if (!ids.Contains(key))
                {
                    noId.Add(key);
                }
            }

            noCue.Sort();
            empty.Sort();
            noId.Sort();
            string report = $"[Sound] 이름표 {ids.Count}개 — 소리 있음 {ids.Count - noCue.Count - empty.Count}, 소리 파일 없음 {empty.Count}, 큐 없음 {noCue.Count}, 이름표 없는 큐 {noId.Count}";
            if (noCue.Count > 0)
            {
                report += "\n\n큐가 없는 이름표 (큐 이름 오타이거나 아직 안 만듦):\n" + string.Join("\n", noCue);
            }

            if (noId.Count > 0)
            {
                report += "\n\n이름표가 없는 큐 (SoundId 파일에 상수를 추가하세요):\n" + string.Join("\n", noId);
            }

            if (empty.Count > 0)
            {
                report += "\n\n아직 소리 파일이 없는 이름표:\n" + string.Join("\n", empty);
            }

            if (noCue.Count > 0 || noId.Count > 0)
            {
                Debug.LogWarning(report);
            }
            else
            {
                Debug.Log(report);
            }
        }

        [MenuItem("BoneBreaker/Sound/직접 붙은 AudioSource 찾기")]
        public static void FindStraySources()
        {
            var found = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/03.Prefabs" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path == PrefabPath)
                {
                    continue;
                }

                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab != null && prefab.GetComponentsInChildren<AudioSource>(true).Length > 0)
                {
                    found.Add(path);
                }
            }

            foreach (AudioSource source in Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (source.GetComponentInParent<SoundManager>(true) == null)
                {
                    found.Add("(열린 씬) " + source.gameObject.scene.name + " / " + source.name);
                }
            }

            Debug.Log(found.Count == 0
                ? "[Sound] 매니저 밖에 붙은 AudioSource가 없습니다."
                : $"[Sound] 매니저 밖 AudioSource {found.Count}곳 — SoundManager.Play로 바꿔 주세요.\n" + string.Join("\n", found));
        }

        private static SoundSettings.DuckSettings[] DefaultDucks()
        {
            const SoundCategory w = SoundCategory.Warning;
            const SoundCategory c = SoundCategory.Character;
            const SoundCategory p = SoundCategory.Companion;
            const SoundCategory e = SoundCategory.Enemy;
            const SoundCategory g = SoundCategory.World;
            const SoundCategory b = SoundCategory.BGM;
            return new[]
            {
                Duck(DuckPreset.Warning, new[] { c, p, e, g, b }, -6f, 0f, 0.05f, 0.5f, 0.3f),
                Duck(DuckPreset.Impact, new[] { e, p }, -3f, 0f, 0.02f, 0.15f, 0.2f),
                Duck(DuckPreset.Hurt, new[] { e, p, g }, -4f, 0f, 0.02f, 0.2f, 0.3f),
                Duck(DuckPreset.Ultimate, new[] { e, p, b }, -4f, 0f, 0.05f, 0.6f, 0.5f),
                Duck(DuckPreset.BigEvent, new[] { b }, -8f, 0f, 0.1f, 1.5f, 1f),
                Duck(DuckPreset.Death, new[] { w, c, p, e, g, b }, -12f, -10f, 0.2f, -1f, 1f)
            };
        }

        private static SoundSettings.DuckSettings Duck(DuckPreset preset, SoundCategory[] targets, float db, float bgmDb,
            float attack, float hold, float release)
        {
            return new SoundSettings.DuckSettings
            {
                Preset = preset,
                Targets = targets,
                Decibels = db,
                BgmDecibels = bgmDb,
                AttackSeconds = attack,
                HoldSeconds = hold,
                ReleaseSeconds = release
            };
        }

        // 스킬 슬롯은 06.ScriptableObjects/Skills의 Slot 값 기준 (광전사 Q=도약 강타 등)
        // 11/29 (송재현): 시전 시작에 맞지 않는 소리는 스킬 코드가 그 순간에 직접 낸다
        // (광전사 Q 도약·착지, 광전사 E 베기 시작, 쌍석궁 Q 발사, 쌍석궁 E 발사·낙하·줄별 착탄, 메이지 Q 발사·도착, 메이지 E 폭풍 형성·폭발)
        private static void FillSkillMap(SkillSoundMap map)
        {
            const string none = SoundId.None;
            map.EditorSet(ClassType.Berserker, SkillSlot.Q, none, none, none);
            map.EditorSet(ClassType.Berserker, SkillSlot.E, none, none, SoundId.Skill_Whirlwind_Hit);
            map.EditorSet(ClassType.Berserker, SkillSlot.R, SoundId.Skill_Berserk, none, none);
            map.EditorSet(ClassType.Crossbow, SkillSlot.Q, SoundId.Skill_HungeringBolt_Charge, none, SoundId.Skill_HungeringBolt_Hit);
            map.EditorSet(ClassType.Crossbow, SkillSlot.E, none, none, SoundId.Skill_ArrowRain_Hit);
            map.EditorSet(ClassType.Crossbow, SkillSlot.R, none, SoundId.Skill_Strafe_Loop, SoundId.Skill_Strafe_Hit);
            map.EditorSet(ClassType.Mage, SkillSlot.Q, SoundId.Skill_Venom_Cast, none, SoundId.Skill_Venom_Hit);
            map.EditorSet(ClassType.Mage, SkillSlot.E, SoundId.Skill_Storm_Cast, none, SoundId.Skill_Storm_Hit);
            map.EditorSet(ClassType.Mage, SkillSlot.R, SoundId.Skill_Orb_Cast, none, none);
        }

        private static void CreatePrefab(SoundLibrary library, SoundSettings settings, SkillSoundMap skillMap)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null)
            {
                return;
            }

            EnsureFolder(PrefabFolder);
            var root = new GameObject("SoundManager");
            try
            {
                SoundManager manager = root.AddComponent<SoundManager>();
                var managerObject = new SerializedObject(manager);
                managerObject.FindProperty("_library").objectReferenceValue = library;
                managerObject.FindProperty("_settings").objectReferenceValue = settings;
                managerObject.ApplyModifiedPropertiesWithoutUndo();

                SoundEventBridge bridge = root.AddComponent<SoundEventBridge>();
                var bridgeObject = new SerializedObject(bridge);
                bridgeObject.FindProperty("_skillMap").objectReferenceValue = skillMap;
                bridgeObject.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static T LoadOrCreate<T>(string path, out bool created) where T : ScriptableObject
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            created = asset == null;
            if (created)
            {
                EnsureFolder(Path.GetDirectoryName(path)?.Replace('\\', '/'));
                asset = ScriptableObject.CreateInstance<T>();
                AssetDatabase.CreateAsset(asset, path);
            }

            return asset;
        }

        private static void EnsureFolder(string folder)
        {
            if (string.IsNullOrEmpty(folder) || AssetDatabase.IsValidFolder(folder))
            {
                return;
            }

            string parent = Path.GetDirectoryName(folder)?.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }
    }
}
