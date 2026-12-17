using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Idempotent Editor utility to build/update Assets/Resources/Audio/SFXDatabase.asset
/// from Assets/Audio/SFX/DOANTOTNGHIEP2026_SFX_Catalog.csv and Assets/Audio/SFX/*.ogg.
/// Preserves existing manually tuned values while filling missing AudioClips and new entries.
/// </summary>
public static class SFXDatabaseBuilder
{
    private const string CatalogAssetPath = "Assets/Audio/SFX/DOANTOTNGHIEP2026_SFX_Catalog.csv";
    private const string SfxFolderPath = "Assets/Audio/SFX";
    private const string DatabaseAssetPath = "Assets/Resources/Audio/SFXDatabase.asset";

    private readonly struct SfxPreset
    {
        public readonly SFXId Id;
        public readonly SFXCategory Category;
        public readonly float BaseVolume;
        public readonly Vector2 PitchRange;
        public readonly Vector2 VolumeVarRange;
        public readonly float Cooldown;
        public readonly int Priority;
        public readonly int MaxVoices;
        public readonly bool IsSpatial;
        public readonly float MaxDistance;
        public readonly bool Loop;

        public SfxPreset(
            SFXId id,
            SFXCategory category,
            float baseVolume,
            Vector2 pitchRange,
            Vector2 volumeVarRange,
            float cooldown,
            int priority,
            int maxVoices,
            bool isSpatial,
            float maxDistance = 18f,
            bool loop = false)
        {
            Id = id;
            Category = category;
            BaseVolume = baseVolume;
            PitchRange = pitchRange;
            VolumeVarRange = volumeVarRange;
            Cooldown = cooldown;
            Priority = priority;
            MaxVoices = maxVoices;
            IsSpatial = isSpatial;
            MaxDistance = maxDistance;
            Loop = loop;
        }
    }

    private static readonly Dictionary<string, SfxPreset> PresetsByFileName = new Dictionary<string, SfxPreset>(StringComparer.OrdinalIgnoreCase)
    {
        // UI & Inventory
        { "sfx_ui_click.ogg", new SfxPreset(SFXId.UiClick, SFXCategory.UI, 0.75f, new Vector2(0.98f, 1.02f), new Vector2(0.96f, 1.0f), 0.03f, 200, 3, false) },
        { "sfx_ui_error.ogg", new SfxPreset(SFXId.UiError, SFXCategory.UI, 0.80f, new Vector2(0.99f, 1.01f), new Vector2(0.98f, 1.0f), 0.18f, 210, 2, false) },
        { "sfx_item_pickup.ogg", new SfxPreset(SFXId.ItemPickup, SFXCategory.Economy, 0.80f, new Vector2(0.96f, 1.05f), new Vector2(0.94f, 1.0f), 0.04f, 150, 4, false) },

        // Economy
        { "sfx_shop_buy.ogg", new SfxPreset(SFXId.ShopBuy, SFXCategory.Economy, 0.85f, new Vector2(0.98f, 1.02f), new Vector2(0.96f, 1.0f), 0.06f, 180, 2, false) },
        { "sfx_coin_payout.ogg", new SfxPreset(SFXId.CoinPayout, SFXCategory.Economy, 0.90f, new Vector2(0.99f, 1.01f), new Vector2(0.98f, 1.0f), 0.25f, 220, 1, false) },
        { "sfx_bin_deposit.ogg", new SfxPreset(SFXId.BinDeposit, SFXCategory.Economy, 0.85f, new Vector2(0.96f, 1.04f), new Vector2(0.94f, 1.0f), 0.06f, 160, 3, true, 16f) },

        // Chests & Construction
        { "sfx_chest_open.ogg", new SfxPreset(SFXId.ChestOpen, SFXCategory.Structure, 0.85f, new Vector2(0.97f, 1.03f), new Vector2(0.95f, 1.0f), 0.08f, 170, 2, true, 16f) },
        { "sfx_chest_close.ogg", new SfxPreset(SFXId.ChestClose, SFXCategory.Structure, 0.85f, new Vector2(0.97f, 1.03f), new Vector2(0.95f, 1.0f), 0.08f, 170, 2, true, 16f) },
        { "sfx_place_structure.ogg", new SfxPreset(SFXId.PlaceStructure, SFXCategory.Structure, 0.90f, new Vector2(0.96f, 1.04f), new Vector2(0.95f, 1.0f), 0.08f, 175, 3, true, 18f) },
        { "sfx_reclaim_structure.ogg", new SfxPreset(SFXId.ReclaimStructure, SFXCategory.Structure, 0.90f, new Vector2(0.96f, 1.04f), new Vector2(0.95f, 1.0f), 0.08f, 175, 3, true, 18f) },

        // Farming Tools
        { "sfx_hoe.ogg", new SfxPreset(SFXId.Hoe, SFXCategory.FarmingTool, 0.85f, new Vector2(0.94f, 1.06f), new Vector2(0.92f, 1.0f), 0.06f, 140, 4, true, 16f) },
        { "sfx_water.ogg", new SfxPreset(SFXId.Water, SFXCategory.FarmingTool, 0.55f, new Vector2(0.96f, 1.04f), new Vector2(0.94f, 1.0f), 0.06f, 140, 4, true, 16f) },
        { "sfx_plant.ogg", new SfxPreset(SFXId.Plant, SFXCategory.FarmingTool, 0.80f, new Vector2(0.95f, 1.06f), new Vector2(0.92f, 1.0f), 0.05f, 135, 4, true, 14f) },
        { "sfx_harvest.ogg", new SfxPreset(SFXId.Harvest, SFXCategory.FarmingTool, 0.85f, new Vector2(0.96f, 1.05f), new Vector2(0.94f, 1.0f), 0.05f, 150, 4, true, 16f) },
        { "sfx_fertilizer.ogg", new SfxPreset(SFXId.Fertilizer, SFXCategory.FarmingTool, 0.80f, new Vector2(0.95f, 1.05f), new Vector2(0.93f, 1.0f), 0.05f, 135, 4, true, 14f) },
        { "sfx_shovel.ogg", new SfxPreset(SFXId.Shovel, SFXCategory.FarmingTool, 0.85f, new Vector2(0.94f, 1.06f), new Vector2(0.92f, 1.0f), 0.06f, 140, 4, true, 16f) },
        { "sfx_sickle.ogg", new SfxPreset(SFXId.Sickle, SFXCategory.FarmingTool, 0.78f, new Vector2(0.95f, 1.05f), new Vector2(0.94f, 1.0f), 0.06f, 140, 4, true, 16f) },

        // Wood & Mining
        { "sfx_axe.ogg", new SfxPreset(SFXId.Axe, SFXCategory.ResourceGather, 0.85f, new Vector2(0.94f, 1.06f), new Vector2(0.93f, 1.0f), 0.06f, 150, 4, true, 18f) },
        { "sfx_pickaxe.ogg", new SfxPreset(SFXId.Pickaxe, SFXCategory.ResourceGather, 0.75f, new Vector2(0.94f, 1.06f), new Vector2(0.93f, 1.0f), 0.06f, 150, 4, true, 18f) },
        { "sfx_tree_fall.ogg", new SfxPreset(SFXId.TreeFall, SFXCategory.ResourceDestroy, 0.58f, new Vector2(0.95f, 1.05f), new Vector2(0.95f, 1.0f), 0.12f, 185, 3, true, 22f) },
        { "sfx_rock_break.ogg", new SfxPreset(SFXId.RockBreak, SFXCategory.ResourceDestroy, 0.72f, new Vector2(0.95f, 1.05f), new Vector2(0.95f, 1.0f), 0.10f, 180, 3, true, 20f) },
        { "sfx_bush_cut.ogg", new SfxPreset(SFXId.BushCut, SFXCategory.ResourceDestroy, 0.78f, new Vector2(0.95f, 1.05f), new Vector2(0.94f, 1.0f), 0.08f, 165, 3, true, 16f) },
        { "sfx_wood_break.ogg", new SfxPreset(SFXId.WoodBreak, SFXCategory.ResourceDestroy, 0.88f, new Vector2(0.95f, 1.05f), new Vector2(0.94f, 1.0f), 0.08f, 170, 3, true, 18f) },

        // Fishing
        { "sfx_cast.ogg", new SfxPreset(SFXId.Cast, SFXCategory.Fishing, 0.85f, new Vector2(0.96f, 1.04f), new Vector2(0.95f, 1.0f), 0.08f, 175, 2, true, 16f) },
        { "sfx_bite.ogg", new SfxPreset(SFXId.Bite, SFXCategory.Fishing, 0.90f, new Vector2(0.98f, 1.02f), new Vector2(0.96f, 1.0f), 0.10f, 205, 2, false) },
        { "sfx_hook.ogg", new SfxPreset(SFXId.Hook, SFXCategory.Fishing, 0.90f, new Vector2(0.98f, 1.03f), new Vector2(0.96f, 1.0f), 0.08f, 200, 2, false) },
        { "sfx_reel.ogg", new SfxPreset(SFXId.Reel, SFXCategory.Fishing, 0.65f, new Vector2(1.0f, 1.0f), new Vector2(1.0f, 1.0f), 0.0f, 195, 1, false, 18f, true) },
        { "sfx_fish_caught.ogg", new SfxPreset(SFXId.FishCaught, SFXCategory.Fishing, 0.92f, new Vector2(0.99f, 1.01f), new Vector2(0.98f, 1.0f), 0.15f, 220, 1, false) },
        { "sfx_fish_escape.ogg", new SfxPreset(SFXId.FishEscape, SFXCategory.Fishing, 0.88f, new Vector2(0.98f, 1.02f), new Vector2(0.96f, 1.0f), 0.15f, 205, 1, false) },

        // Combat
        { "sfx_sword_swing.ogg", new SfxPreset(SFXId.SwordSwing, SFXCategory.Combat, 0.85f, new Vector2(0.94f, 1.06f), new Vector2(0.93f, 1.0f), 0.05f, 170, 3, true, 16f) },
        { "sfx_enemy_hit.ogg", new SfxPreset(SFXId.EnemyHit, SFXCategory.Combat, 0.88f, new Vector2(0.94f, 1.06f), new Vector2(0.94f, 1.0f), 0.04f, 180, 4, true, 18f) },
        { "sfx_enemy_die.ogg", new SfxPreset(SFXId.EnemyDie, SFXCategory.Combat, 0.90f, new Vector2(0.95f, 1.05f), new Vector2(0.95f, 1.0f), 0.08f, 190, 3, true, 20f) },
        { "sfx_player_hurt.ogg", new SfxPreset(SFXId.PlayerHurt, SFXCategory.Combat, 0.92f, new Vector2(0.97f, 1.03f), new Vector2(0.96f, 1.0f), 0.15f, 225, 2, false) },
        { "sfx_knockout.ogg", new SfxPreset(SFXId.Knockout, SFXCategory.Combat, 0.95f, new Vector2(0.99f, 1.01f), new Vector2(0.98f, 1.0f), 0.50f, 240, 1, false) },

        // Ranch
        { "sfx_animal_eat.ogg", new SfxPreset(SFXId.AnimalEat, SFXCategory.Ranch, 0.82f, new Vector2(0.95f, 1.05f), new Vector2(0.92f, 1.0f), 0.12f, 145, 3, true, 16f) },
        { "sfx_animal_harvest.ogg", new SfxPreset(SFXId.AnimalHarvest, SFXCategory.Ranch, 0.85f, new Vector2(0.97f, 1.04f), new Vector2(0.95f, 1.0f), 0.08f, 165, 3, true, 16f) },
        { "sfx_animal_pet.ogg", new SfxPreset(SFXId.AnimalPet, SFXCategory.Ranch, 0.85f, new Vector2(0.96f, 1.05f), new Vector2(0.94f, 1.0f), 0.10f, 160, 2, true, 14f) },
        { "sfx_tame_success.ogg", new SfxPreset(SFXId.TameSuccess, SFXCategory.Ranch, 0.92f, new Vector2(0.99f, 1.01f), new Vector2(0.98f, 1.0f), 0.25f, 215, 1, false) },
        { "sfx_feed_trough.ogg", new SfxPreset(SFXId.FeedTrough, SFXCategory.Ranch, 0.88f, new Vector2(0.96f, 1.04f), new Vector2(0.95f, 1.0f), 0.12f, 170, 2, true, 18f) },

        // World & Footsteps (Grass/Stone ~ -30.2 dBFS reference; Wood +3.11 dB -> ~0.70 relative gain)
        { "sfx_footstep_grass.ogg", new SfxPreset(SFXId.FootstepGrass, SFXCategory.Footstep, 0.85f, new Vector2(0.98f, 1.02f), new Vector2(0.92f, 1.0f), 0.18f, 66, 4, true, 14f) },
        { "sfx_footstep_wood.ogg", new SfxPreset(SFXId.FootstepWood, SFXCategory.Footstep, 0.60f, new Vector2(0.98f, 1.02f), new Vector2(0.92f, 1.0f), 0.18f, 60, 4, true, 14f) },
        { "sfx_footstep_stone.ogg", new SfxPreset(SFXId.FootstepStone, SFXCategory.Footstep, 0.85f, new Vector2(0.98f, 1.02f), new Vector2(0.92f, 1.0f), 0.18f, 60, 4, true, 14f) },
        { "sfx_water_wade.ogg", new SfxPreset(SFXId.WaterWade, SFXCategory.Footstep, 0.78f, new Vector2(0.98f, 1.02f), new Vector2(0.92f, 1.0f), 0.20f, 65, 4, true, 14f) },
        { "sfx_day_transition.ogg", new SfxPreset(SFXId.DayTransition, SFXCategory.ProgressionWorld, 0.90f, new Vector2(0.99f, 1.01f), new Vector2(0.98f, 1.0f), 1.0f, 245, 1, false) },
        { "sfx_level_up.ogg", new SfxPreset(SFXId.LevelUp, SFXCategory.ProgressionWorld, 0.92f, new Vector2(0.99f, 1.01f), new Vector2(0.98f, 1.0f), 0.25f, 235, 1, false) }
    };

    [MenuItem("Farming Tools/Audio/Setup SFX System")]
    public static void SetupSfxSystem()
    {
        List<string> catalogFileNames = ReadCatalogFileNames(CatalogAssetPath);
        Dictionary<string, AudioClip> clipMap = ScanAudioClips(SfxFolderPath, out List<string> duplicateClips);

        EnsureDirectoryExists("Assets/Resources");
        EnsureDirectoryExists("Assets/Resources/Audio");

        SFXDatabase db = AssetDatabase.LoadAssetAtPath<SFXDatabase>(DatabaseAssetPath);
        bool isNewDb = db == null;
        if (isNewDb)
        {
            db = ScriptableObject.CreateInstance<SFXDatabase>();
            AssetDatabase.CreateAsset(db, DatabaseAssetPath);
        }
        else
        {
            Undo.RecordObject(db, "Update SFX Database");
        }

        List<SFXDefinition> entries = db.MutableEntries;
        Dictionary<SFXId, SFXDefinition> existingById = new Dictionary<SFXId, SFXDefinition>();
        for (int i = 0; i < entries.Count; i++)
        {
            SFXDefinition def = entries[i];
            if (def != null && def.id != SFXId.None && !existingById.ContainsKey(def.id))
            {
                existingById.Add(def.id, def);
            }
        }

        int addedCount = 0;
        int updatedClipCount = 0;
        List<string> missingClips = new List<string>();
        List<string> unmappedCatalog = new List<string>();

        foreach (string fileName in catalogFileNames)
        {
            if (!PresetsByFileName.TryGetValue(fileName, out SfxPreset preset))
            {
                unmappedCatalog.Add(fileName);
                continue;
            }

            clipMap.TryGetValue(fileName, out AudioClip clip);
            if (clip == null)
            {
                missingClips.Add(fileName);
            }

            if (existingById.TryGetValue(preset.Id, out SFXDefinition existing))
            {
                existing.clipFileName = fileName;
                if (existing.clip == null && clip != null)
                {
                    existing.clip = clip;
                    updatedClipCount++;
                }
            }
            else
            {
                SFXDefinition created = new SFXDefinition
                {
                    id = preset.Id,
                    clipFileName = fileName,
                    clip = clip,
                    category = preset.Category,
                    baseVolume = preset.BaseVolume,
                    pitchRange = preset.PitchRange,
                    volumeVariationRange = preset.VolumeVarRange,
                    cooldown = preset.Cooldown,
                    priority = preset.Priority,
                    maxSimultaneousVoices = preset.MaxVoices,
                    isSpatial = preset.IsSpatial,
                    maxDistance = preset.MaxDistance,
                    loop = preset.Loop
                };
                entries.Add(created);
                existingById[preset.Id] = created;
                addedCount++;
                if (clip != null) updatedClipCount++;
            }
        }

        db.RebuildLookup();
        EditorUtility.SetDirty(db);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        string summary =
            $"[SFXDatabaseBuilder] Setup complete ({(isNewDb ? "Created" : "Updated")} {DatabaseAssetPath}).\n" +
            $"- Catalog entries: {catalogFileNames.Count}\n" +
            $"- Added definitions: {addedCount}\n" +
            $"- Assigned/updated clips: {updatedClipCount}\n" +
            $"- Missing OGG clips: {missingClips.Count}\n" +
            $"- Duplicate OGG filenames: {duplicateClips.Count}\n" +
            $"- Unmapped catalog rows: {unmappedCatalog.Count}";

        Debug.Log(summary);
        if (missingClips.Count > 0)
        {
            Debug.LogWarning("[SFXDatabaseBuilder] Missing OGG files: " + string.Join(", ", missingClips));
        }
        if (duplicateClips.Count > 0)
        {
            Debug.LogWarning("[SFXDatabaseBuilder] Duplicate OGG filenames: " + string.Join(", ", duplicateClips));
        }
        if (unmappedCatalog.Count > 0)
        {
            Debug.LogWarning("[SFXDatabaseBuilder] Unmapped catalog rows: " + string.Join(", ", unmappedCatalog));
        }
    }

    [MenuItem("Farming Tools/Audio/Validate SFX Database")]
    public static void ValidateSfxDatabase()
    {
        SFXDatabase db = AssetDatabase.LoadAssetAtPath<SFXDatabase>(DatabaseAssetPath);
        if (db == null)
        {
            Debug.LogWarning($"[SFXDatabaseBuilder] No SFXDatabase found at {DatabaseAssetPath}. Run 'Farming Tools/Audio/Setup SFX System' first.");
            return;
        }

        HashSet<SFXId> seenIds = new HashSet<SFXId>();
        int missingClips = 0;
        int duplicateIds = 0;

        IReadOnlyList<SFXDefinition> entries = db.Entries;
        for (int i = 0; i < entries.Count; i++)
        {
            SFXDefinition def = entries[i];
            if (def == null) continue;
            if (!seenIds.Add(def.id))
            {
                duplicateIds++;
                Debug.LogWarning($"[SFXDatabaseBuilder] Duplicate SFXId in database: {def.id}");
            }
            if (def.clip == null)
            {
                missingClips++;
                Debug.LogWarning($"[SFXDatabaseBuilder] Missing AudioClip for {def.id} ({def.clipFileName})");
            }
        }

        Debug.Log($"[SFXDatabaseBuilder] Validation finished: {entries.Count} entries, {duplicateIds} duplicates, {missingClips} missing clips.");
    }

    private static List<string> ReadCatalogFileNames(string assetPath)
    {
        List<string> results = new List<string>();
        string fullPath = Path.GetFullPath(assetPath);
        if (!File.Exists(fullPath))
        {
            Debug.LogError($"[SFXDatabaseBuilder] Catalog CSV not found at {fullPath}");
            return results;
        }

        string[] lines = File.ReadAllLines(fullPath, Encoding.UTF8);
        for (int i = 1; i < lines.Length; i++)
        {
            string line = lines[i];
            if (string.IsNullOrWhiteSpace(line)) continue;

            string firstCol = ReadFirstCsvColumn(line).Trim();
            if (!string.IsNullOrEmpty(firstCol) && firstCol.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase))
            {
                results.Add(firstCol);
            }
        }
        return results;
    }

    private static string ReadFirstCsvColumn(string line)
    {
        if (string.IsNullOrEmpty(line)) return string.Empty;
        if (line[0] != '"')
        {
            int comma = line.IndexOf(',');
            return comma >= 0 ? line.Substring(0, comma) : line;
        }

        StringBuilder sb = new StringBuilder();
        for (int i = 1; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"')
            {
                if (i + 1 < line.Length && line[i + 1] == '"')
                {
                    sb.Append('"');
                    i++;
                }
                else
                {
                    break;
                }
            }
            else
            {
                sb.Append(c);
            }
        }
        return sb.ToString();
    }

    private static Dictionary<string, AudioClip> ScanAudioClips(string folderPath, out List<string> duplicates)
    {
        Dictionary<string, AudioClip> map = new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
        duplicates = new List<string>();

        string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { folderPath });
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            string fileName = Path.GetFileName(path);
            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (clip == null) continue;

            if (clip.length <= 3f && AssetImporter.GetAtPath(path) is AudioImporter importer)
            {
                AudioImporterSampleSettings settings = importer.defaultSampleSettings;
                bool changed = false;
                if (settings.loadType != AudioClipLoadType.DecompressOnLoad)
                {
                    settings.loadType = AudioClipLoadType.DecompressOnLoad;
                    changed = true;
                }
                if (!settings.preloadAudioData)
                {
                    settings.preloadAudioData = true;
                    changed = true;
                }
                if (changed)
                {
                    importer.defaultSampleSettings = settings;
                    importer.SaveAndReimport();
                }
            }

            if (map.ContainsKey(fileName))
            {
                duplicates.Add(fileName);
            }
            else
            {
                map.Add(fileName, clip);
            }
        }
        return map;
    }

    private static void EnsureDirectoryExists(string assetFolder)
    {
        if (AssetDatabase.IsValidFolder(assetFolder)) return;
        string parent = Path.GetDirectoryName(assetFolder)?.Replace("\\", "/");
        string folderName = Path.GetFileName(assetFolder);
        if (!string.IsNullOrEmpty(parent) && !string.IsNullOrEmpty(folderName))
        {
            AssetDatabase.CreateFolder(parent, folderName);
        }
    }
}
