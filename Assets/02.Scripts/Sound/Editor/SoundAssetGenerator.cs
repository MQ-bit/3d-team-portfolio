using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace BoneBreaker.EditorTools
{
    /// <summary>
    /// 「사운드 큐 설계표」 값으로 빈 큐·소리 목록·설정·스킬 소리 짝·매니저 프리팹을 만든다 (메뉴 BoneBreaker/Sound).
    /// 이미 있는 에셋은 덮어쓰지 않는다 (볼륨을 고친 뒤 다시 눌러도 안전). 새 이름표를 추가했을 때 다시 누르면 빠진 것만 만든다.
    /// </summary>
    public static class SoundAssetGenerator
    {
        private const string CueRoot = "Assets/06.ScriptableObjects/Sound";
        private const string PrefabFolder = "Assets/03.Prefabs/Sound";
        private const string PrefabPath = PrefabFolder + "/SoundManager.prefab";

        private const SoundCategory W = SoundCategory.Warning;
        private const SoundCategory C = SoundCategory.Character;
        private const SoundCategory E = SoundCategory.Enemy;
        private const SoundCategory G = SoundCategory.World;
        private const SoundCategory U = SoundCategory.UI;
        private const SoundCategory B = SoundCategory.BGM;

        private const SoundPriority Low = SoundPriority.Low;
        private const SoundPriority Nor = SoundPriority.Normal;
        private const SoundPriority Hi = SoundPriority.High;
        private const SoundPriority Ess = SoundPriority.Essential;

        // 2D 표시 (거리 무시)
        private const float D2 = 0f;

        private readonly struct Row
        {
            public readonly SoundId Id;
            public readonly string Folder;
            public readonly SoundCategory Category;
            public readonly SoundPriority Priority;
            public readonly float Volume;
            public readonly float Interval;
            public readonly int Max;
            public readonly float Distance;
            public readonly float Pitch;
            public readonly bool Loop;
            public readonly DuckPreset Duck;
            public readonly bool PlayerOnly;
            public readonly bool PerClass;

            public Row(SoundId id, string folder, SoundCategory category, SoundPriority priority, float volume,
                float interval, int max, float distance, float pitch, bool loop = false,
                DuckPreset duck = DuckPreset.None, bool playerOnly = false, bool perClass = false)
            {
                Id = id;
                Folder = folder;
                Category = category;
                Priority = priority;
                Volume = volume;
                Interval = interval;
                Max = max;
                Distance = distance;
                Pitch = pitch;
                Loop = loop;
                Duck = duck;
                PlayerOnly = playerOnly;
                PerClass = perClass;
            }
        }

        // 「사운드 큐 설계표 (값 가안)」 그대로
        private static readonly Row[] Rows =
        {
            // 플레이어 (김문규)
            new Row(SoundId.Player_BasicSwing, "Player", C, Nor, 0.6f, 0.06f, 3, 20f, 0.06f, perClass: true),
            new Row(SoundId.Player_BasicHit, "Player", C, Hi, 0.8f, 0.05f, 3, 25f, 0.05f, perClass: true),
            new Row(SoundId.Player_HeavySwing, "Player", C, Hi, 0.8f, 0.1f, 2, 25f, 0.04f, perClass: true),
            new Row(SoundId.Player_HeavyHit, "Player", C, Hi, 1f, 0.08f, 2, 25f, 0.04f, duck: DuckPreset.Impact, perClass: true),
            new Row(SoundId.Player_Dodge, "Player", C, Nor, 0.6f, 0.2f, 1, 20f, 0.05f, perClass: true),
            new Row(SoundId.Player_Hurt, "Player", C, Hi, 0.9f, 0.15f, 1, 25f, 0.05f, duck: DuckPreset.Hurt),
            new Row(SoundId.Player_GrabStart, "Player", W, Ess, 1f, 0.5f, 1, D2, 0f, duck: DuckPreset.Warning),
            new Row(SoundId.Player_GrabLoop, "Player", W, Ess, 0.7f, 0f, 1, D2, 0f, loop: true),
            new Row(SoundId.Player_Footstep, "Player", C, Low, 0.25f, 0.25f, 2, 10f, 0.08f, playerOnly: true),
            // 사망 효과가 게임 소리를 모두 줄이므로 자기 자신은 UI 분류로 둔다
            new Row(SoundId.Player_Death, "Player", U, Ess, 1f, 0f, 1, D2, 0f, duck: DuckPreset.Death),

            // 스킬 (송재욱)
            new Row(SoundId.Skill_LeapSlam_Jump, "Skill", C, Nor, 0.6f, 0.3f, 1, 25f, 0.03f),
            new Row(SoundId.Skill_LeapSlam_Land, "Skill", C, Hi, 1f, 0.3f, 1, 30f, 0.03f, duck: DuckPreset.Impact),
            new Row(SoundId.Skill_Whirlwind_Loop, "Skill", C, Hi, 0.7f, 0f, 1, 25f, 0f, loop: true),
            new Row(SoundId.Skill_Whirlwind_Hit, "Skill", C, Nor, 0.5f, 0.12f, 2, 25f, 0.06f),
            new Row(SoundId.Skill_Berserk, "Skill", C, Hi, 1f, 1f, 1, 30f, 0f, duck: DuckPreset.Ultimate),
            new Row(SoundId.Skill_HungeringBolt_Fire, "Skill", C, Hi, 0.8f, 0.2f, 1, 25f, 0.03f),
            new Row(SoundId.Skill_HungeringBolt_Hit, "Skill", C, Hi, 0.8f, 0.08f, 2, 25f, 0.05f),
            new Row(SoundId.Skill_ArrowRain_Cast, "Skill", C, Nor, 0.7f, 0.3f, 1, 25f, 0.03f),
            new Row(SoundId.Skill_ArrowRain_Loop, "Skill", C, Nor, 0.6f, 0f, 2, 25f, 0f, loop: true),
            new Row(SoundId.Skill_ArrowRain_Hit, "Skill", C, Low, 0.4f, 0.15f, 2, 20f, 0.06f),
            new Row(SoundId.Skill_Strafe_Loop, "Skill", C, Hi, 0.8f, 0f, 1, 30f, 0f, loop: true, duck: DuckPreset.Ultimate),
            new Row(SoundId.Skill_Strafe_Hit, "Skill", C, Nor, 0.5f, 0.1f, 2, 25f, 0.06f),
            new Row(SoundId.Skill_Beam_Charge, "Skill", C, Nor, 0.6f, 0.3f, 1, 25f, 0f),
            new Row(SoundId.Skill_Beam_Loop, "Skill", C, Hi, 0.8f, 0f, 1, 25f, 0f, loop: true),
            new Row(SoundId.Skill_Beam_Hit, "Skill", C, Nor, 0.5f, 0.15f, 2, 25f, 0.06f),
            new Row(SoundId.Skill_Storm_Cast, "Skill", C, Nor, 0.7f, 0.3f, 1, 25f, 0.03f),
            new Row(SoundId.Skill_Storm_Loop, "Skill", C, Nor, 0.6f, 0f, 1, 25f, 0f, loop: true),
            new Row(SoundId.Skill_Storm_Hit, "Skill", C, Low, 0.4f, 0.15f, 2, 20f, 0.06f),
            new Row(SoundId.Skill_Orb_Cast, "Skill", C, Hi, 0.9f, 1f, 1, 30f, 0f, duck: DuckPreset.Ultimate),
            new Row(SoundId.Skill_Orb_Pull, "Skill", C, Nor, 0.6f, 0f, 1, 30f, 0f, loop: true),
            new Row(SoundId.Skill_Orb_Explode, "Skill", C, Hi, 1f, 0.3f, 1, 35f, 0.03f, duck: DuckPreset.Impact),
            new Row(SoundId.Combo_Hit, "Skill", C, Hi, 1f, 0.1f, 2, 25f, 0f),

            // UI
            new Row(SoundId.UI_Command, "UI", U, Hi, 0.7f, 0.1f, 1, D2, 0f),
            new Row(SoundId.UI_SkillReady, "UI", U, Nor, 0.4f, 0.2f, 1, D2, 0f),
            new Row(SoundId.UI_Denied, "UI", U, Low, 0.4f, 0.3f, 1, D2, 0f),
            new Row(SoundId.UI_LevelUp, "UI", U, Hi, 0.9f, 0.5f, 1, D2, 0f, duck: DuckPreset.BigEvent),
            new Row(SoundId.UI_ExpPickup, "UI", U, Low, 0.25f, 0.06f, 3, D2, 0f),
            new Row(SoundId.UI_Click, "UI", U, Nor, 0.6f, 0.05f, 1, D2, 0f),
            new Row(SoundId.UI_PingWheel, "UI", U, Low, 0.4f, 0.1f, 1, D2, 0f),
            new Row(SoundId.UI_Ping, "UI", U, Hi, 0.7f, 0.15f, 2, D2, 0f),

            // 배경음악
            new Row(SoundId.BGM_Explore, "BGM", B, Nor, 1f, 0f, 1, D2, 0f, loop: true),
            new Row(SoundId.BGM_Combat, "BGM", B, Nor, 1f, 0f, 1, D2, 0f, loop: true),
            new Row(SoundId.BGM_Holdout, "BGM", B, Nor, 1f, 0f, 1, D2, 0f, loop: true),

            // 적 (김호준)
            new Row(SoundId.Enemy_Hurt, "Enemy", E, Low, 0.5f, 0.08f, 3, 20f, 0.08f),
            new Row(SoundId.Enemy_Death, "Enemy", E, Nor, 0.6f, 0.1f, 3, 25f, 0.06f),
            new Row(SoundId.Enemy_BruteCharge, "Enemy", W, Ess, 1f, 0.3f, 2, 35f, 0.03f, duck: DuckPreset.Warning),
            new Row(SoundId.Enemy_RoguePounce, "Enemy", W, Ess, 1f, 0.3f, 2, 30f, 0.03f, duck: DuckPreset.Warning),
            new Row(SoundId.Enemy_BombDrop, "Enemy", E, Nor, 0.6f, 0.2f, 2, 25f, 0.05f),
            new Row(SoundId.Enemy_BombFuse, "Enemy", W, Ess, 0.8f, 0f, 3, 30f, 0f, loop: true, duck: DuckPreset.Warning),
            new Row(SoundId.Enemy_BombBlast, "Enemy", E, Hi, 1f, 0.1f, 2, 35f, 0.04f, duck: DuckPreset.Impact),
            new Row(SoundId.World_Break, "Enemy", G, Low, 0.6f, 0.05f, 3, 20f, 0.06f),

            // 맵·기믹·동료 (송재현)
            new Row(SoundId.Gimmick_JailChain, "Gimmick", G, Hi, 0.8f, 0.5f, 1, 25f, 0.04f),
            new Row(SoundId.Gimmick_JailBars, "Gimmick", G, Hi, 0.9f, 0.5f, 1, 25f, 0.03f),
            new Row(SoundId.Gimmick_CompanionJoin, "Gimmick", U, Hi, 0.9f, 1f, 1, D2, 0f, duck: DuckPreset.BigEvent),
            new Row(SoundId.Gimmick_WallActivate, "Gimmick", G, Nor, 0.8f, 0.5f, 1, 25f, 0.03f),
            new Row(SoundId.Gimmick_WallOpen, "Gimmick", G, Hi, 0.9f, 1f, 1, 40f, 0.03f),
            new Row(SoundId.Gimmick_ExitOpen, "Gimmick", G, Hi, 1f, 1f, 1, D2, 0f, duck: DuckPreset.BigEvent),
            new Row(SoundId.Gimmick_TrapWarn, "Gimmick", W, Ess, 0.6f, 0.2f, 4, 15f, 0.04f),
            new Row(SoundId.Gimmick_TrapSpike, "Gimmick", G, Nor, 0.7f, 0.1f, 4, 15f, 0.05f),
            new Row(SoundId.Gimmick_Lever, "Gimmick", G, Hi, 0.9f, 0.5f, 1, 25f, 0f),
            new Row(SoundId.Gimmick_HoldoutStart, "Gimmick", W, Ess, 1f, 1f, 1, D2, 0f, duck: DuckPreset.BigEvent),
            new Row(SoundId.Companion_Downed, "Gimmick", G, Hi, 0.9f, 0.5f, 2, 40f, 0.03f, duck: DuckPreset.BigEvent),
            new Row(SoundId.Companion_Revive, "Gimmick", G, Hi, 0.8f, 0.5f, 2, 30f, 0f)
        };

        [MenuItem("BoneBreaker/Sound/설계표로 에셋 만들기 (빠진 것만)")]
        public static void Generate()
        {
            SoundLibrary library = LoadOrCreate<SoundLibrary>(CueRoot + "/SoundLibrary.asset");
            int created = 0;
            foreach (Row row in Rows)
            {
                SoundLibrary.Entry entry = library.EditorGetOrAdd(row.Id);
                if (entry.Cue == null)
                {
                    entry.Cue = CreateCue(row, CueName(row.Id, null), ref created);
                }

                if (row.PerClass)
                {
                    if (entry.Berserker == null)
                    {
                        entry.Berserker = CreateCue(row, CueName(row.Id, ClassType.Berserker), ref created);
                    }

                    if (entry.Crossbow == null)
                    {
                        entry.Crossbow = CreateCue(row, CueName(row.Id, ClassType.Crossbow), ref created);
                    }

                    if (entry.Mage == null)
                    {
                        entry.Mage = CreateCue(row, CueName(row.Id, ClassType.Mage), ref created);
                    }
                }
            }

            EditorUtility.SetDirty(library);

            SoundSettings settings = LoadOrCreate<SoundSettings>(CueRoot + "/SoundSettings.asset", out bool settingsCreated);
            if (settingsCreated)
            {
                settings.EditorSetDucks(DefaultDucks());
                EditorUtility.SetDirty(settings);
            }

            SkillSoundMap skillMap = LoadOrCreate<SkillSoundMap>(CueRoot + "/SkillSoundMap.asset", out bool mapCreated);
            if (mapCreated)
            {
                FillSkillMap(skillMap);
                EditorUtility.SetDirty(skillMap);
            }

            bool prefabCreated = CreatePrefab(library, settings, skillMap);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Sound] 큐 {created}개 새로 만듦. 설정 {(settingsCreated ? "새로 만듦" : "유지")}, " +
                      $"스킬 소리 짝 {(mapCreated ? "새로 만듦" : "유지")}, 프리팹 {(prefabCreated ? "새로 만듦" : "유지")}.");
        }

        [MenuItem("BoneBreaker/Sound/아직 소리가 없는 이름표 보기")]
        public static void ListEmpty()
        {
            SoundLibrary library = AssetDatabase.LoadAssetAtPath<SoundLibrary>(CueRoot + "/SoundLibrary.asset");
            if (library == null)
            {
                Debug.LogWarning("[Sound] 소리 목록 에셋이 없습니다. 먼저 '설계표로 에셋 만들기'를 누르세요.");
                return;
            }

            var empty = new List<string>();
            int filled = 0;
            foreach (SoundLibrary.Entry entry in library.Entries)
            {
                bool any = HasClip(entry.Cue) || HasClip(entry.Berserker) || HasClip(entry.Crossbow) || HasClip(entry.Mage);
                if (any)
                {
                    filled++;
                }
                else
                {
                    empty.Add(entry.Id.ToString());
                }
            }

            Debug.Log($"[Sound] 소리 있음 {filled}개 / 없음 {empty.Count}개\n" + string.Join("\n", empty));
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

        private static string CueName(SoundId id, ClassType? classType)
        {
            string name = id.ToString();
            string baseName = name.StartsWith("BGM_") ? name : "SFX_" + name;
            return classType.HasValue ? baseName + "_" + classType.Value : baseName;
        }

        private static SoundCue CreateCue(Row row, string name, ref int created)
        {
            string folder = CueRoot + "/" + row.Folder;
            EnsureFolder(folder);
            string path = folder + "/" + name + ".asset";
            SoundCue existing = AssetDatabase.LoadAssetAtPath<SoundCue>(path);
            if (existing != null)
            {
                return existing;
            }

            SoundCue cue = ScriptableObject.CreateInstance<SoundCue>();
            bool is2D = row.Distance <= 0f;
            cue.EditorInit(row.Category, row.Priority, row.Volume, row.Pitch, row.Interval, row.Max, is2D,
                is2D ? 25f : row.Distance, row.Loop, row.Duck, row.PlayerOnly);
            if (row.Id == SoundId.UI_ExpPickup)
            {
                cue.EditorInitRamp(0.02f, 0.2f, 1f);
            }

            AssetDatabase.CreateAsset(cue, path);
            created++;
            return cue;
        }

        private static SoundSettings.DuckSettings[] DefaultDucks()
        {
            SoundCategory[] game = { W, C, SoundCategory.Companion, E, G };
            return new[]
            {
                Duck(DuckPreset.Warning, new[] { C, SoundCategory.Companion, E, G, B }, -6f, 0f, 0.05f, 0.5f, 0.3f),
                Duck(DuckPreset.Impact, new[] { E, SoundCategory.Companion }, -3f, 0f, 0.02f, 0.15f, 0.2f),
                Duck(DuckPreset.Hurt, new[] { E, SoundCategory.Companion, G }, -4f, 0f, 0.02f, 0.2f, 0.3f),
                Duck(DuckPreset.Ultimate, new[] { E, SoundCategory.Companion, B }, -4f, 0f, 0.05f, 0.6f, 0.5f),
                Duck(DuckPreset.BigEvent, new[] { B }, -8f, 0f, 0.1f, 1.5f, 1f),
                Duck(DuckPreset.Death, new[] { game[0], game[1], game[2], game[3], game[4], B }, -12f, -10f, 0.2f, -1f, 1f)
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

        // 스킬 슬롯은 06.ScriptableObjects/Skills의 Slot 값 기준 (Q=도약 강타 등)
        private static void FillSkillMap(SkillSoundMap map)
        {
            const SoundId none = SoundId.None;
            map.EditorSet(ClassType.Berserker, SkillSlot.Q, SoundId.Skill_LeapSlam_Jump, none, none);
            map.EditorSet(ClassType.Berserker, SkillSlot.E, none, SoundId.Skill_Whirlwind_Loop, SoundId.Skill_Whirlwind_Hit);
            map.EditorSet(ClassType.Berserker, SkillSlot.R, SoundId.Skill_Berserk, none, none);
            map.EditorSet(ClassType.Crossbow, SkillSlot.Q, SoundId.Skill_HungeringBolt_Fire, none, SoundId.Skill_HungeringBolt_Hit);
            map.EditorSet(ClassType.Crossbow, SkillSlot.E, SoundId.Skill_ArrowRain_Cast, none, SoundId.Skill_ArrowRain_Hit);
            map.EditorSet(ClassType.Crossbow, SkillSlot.R, none, SoundId.Skill_Strafe_Loop, SoundId.Skill_Strafe_Hit);
            map.EditorSet(ClassType.Mage, SkillSlot.Q, SoundId.Skill_Beam_Charge, none, SoundId.Skill_Beam_Hit);
            map.EditorSet(ClassType.Mage, SkillSlot.E, SoundId.Skill_Storm_Cast, SoundId.Skill_Storm_Loop, SoundId.Skill_Storm_Hit);
            map.EditorSet(ClassType.Mage, SkillSlot.R, SoundId.Skill_Orb_Cast, none, none);
        }

        private static bool CreatePrefab(SoundLibrary library, SoundSettings settings, SkillSoundMap skillMap)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null)
            {
                return false;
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

            return true;
        }

        private static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            return LoadOrCreate<T>(path, out _);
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

        private static bool HasClip(SoundCue cue)
        {
            return cue != null && cue.HasClip;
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
