using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

public class ItemDataJsonImporterWindow : EditorWindow
{
    private const string PREFS_CREATE_FOLDER = "FarmingRPG_ItemImportCreateFolder";

    private string rawJsonInput = "";
    private string loadedJsonFilePath = "";

    // Selective field update toggles
    private bool updateEconomy = true;
    private bool updateMetadata = true;
    private bool updateClassificationAndStack = true;
    private bool autoLinkScrollRecipes = true;

    // Optional asset creation for unknown IDs (OFF by default to prevent junk assets)
    private bool createMissingAssets = false;
    private DefaultAsset createFolderAsset;
    private string createFolderPath = "Assets/Data/InventoryItem/Imported";

    // Preview filter
    private bool showChangedOnly = false;
    private Vector2 jsonScrollPos;
    private Vector2 previewScrollPos;

    private readonly List<ParsedItemEntry> previewEntries = new List<ParsedItemEntry>();
    private string statusMessage = "";
    private MessageType statusType = MessageType.Info;

    [MenuItem("Farming Tools/Import Items & Scrolls from JSON")]
    public static void ShowWindow()
    {
        GetWindow<ItemDataJsonImporterWindow>("Item & Scroll Importer");
    }

    private void OnEnable()
    {
        createFolderPath = EditorPrefs.GetString(PREFS_CREATE_FOLDER, "Assets/Data/InventoryItem/Imported");
        if (AssetDatabase.IsValidFolder(createFolderPath))
        {
            createFolderAsset = AssetDatabase.LoadAssetAtPath<DefaultAsset>(createFolderPath);
        }
    }

    private void OnGUI()
    {
        GUILayout.Space(8);
        EditorGUILayout.LabelField("ItemData & RecipeScroll JSON Importer", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Automatically scans all ItemData and RecipeScrollItemData assets across the entire project by ItemID " +
            "(no folder selection needed). Updates values safely via SerializedObject while preserving Icons, CropData, RodData, Prefabs, and Recipe links.",
            MessageType.Info
        );

        GUILayout.Space(6);

        // 1. Update Scope & Options
        EditorGUILayout.LabelField("1. Fields to Update", EditorStyles.boldLabel);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);

        updateEconomy = EditorGUILayout.ToggleLeft(
            new GUIContent("Economy (buyPrice, sellPrice, canSell)", "Updates shop buy price, sell price, and sellable flag."),
            updateEconomy
        );
        updateMetadata = EditorGUILayout.ToggleLeft(
            new GUIContent("Metadata (itemName, description)", "Updates display name and description text."),
            updateMetadata
        );
        updateClassificationAndStack = EditorGUILayout.ToggleLeft(
            new GUIContent("Classification & Stack (itemType, toolType, cropId, fertilizerType, maxStack)", "Updates item enums, CropId linkage, and max stack size."),
            updateClassificationAndStack
        );
        autoLinkScrollRecipes = EditorGUILayout.ToggleLeft(
            new GUIContent("Auto-link recipeToUnlock on RecipeScrollItemData (if currently empty)", "Matches unlocksRecipeName / Unlocks_Recipe_Asset to existing CraftingRecipe assets."),
            autoLinkScrollRecipes
        );

        EditorGUILayout.Space(4);
        createMissingAssets = EditorGUILayout.ToggleLeft(
            new GUIContent("Create new ScriptableObject assets for unknown ItemIDs (optional)", "Keep unchecked when updating existing items so typos do not create stray assets."),
            createMissingAssets
        );

        if (createMissingAssets)
        {
            EditorGUI.indentLevel++;
            EditorGUI.BeginChangeCheck();
            DefaultAsset newFolder = (DefaultAsset)EditorGUILayout.ObjectField(
                new GUIContent("New Assets Folder", "Destination folder for newly created ItemData / RecipeScrollItemData assets."),
                createFolderAsset,
                typeof(DefaultAsset),
                false
            );
            if (EditorGUI.EndChangeCheck())
            {
                createFolderAsset = newFolder;
                if (createFolderAsset != null)
                {
                    string path = AssetDatabase.GetAssetPath(createFolderAsset);
                    if (AssetDatabase.IsValidFolder(path))
                    {
                        createFolderPath = path;
                        EditorPrefs.SetString(PREFS_CREATE_FOLDER, createFolderPath);
                    }
                }
            }

            EditorGUI.BeginChangeCheck();
            createFolderPath = EditorGUILayout.TextField("Folder Path", createFolderPath);
            if (EditorGUI.EndChangeCheck())
            {
                EditorPrefs.SetString(PREFS_CREATE_FOLDER, createFolderPath);
                createFolderAsset = AssetDatabase.IsValidFolder(createFolderPath)
                    ? AssetDatabase.LoadAssetAtPath<DefaultAsset>(createFolderPath)
                    : null;
            }
            EditorGUI.indentLevel--;
        }

        EditorGUILayout.EndVertical();

        GUILayout.Space(6);

        // 2. JSON Input Source
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField("2. JSON Input (Full Export, Items Array, or Scrolls Array)", EditorStyles.boldLabel);
        if (GUILayout.Button("Load .json File...", GUILayout.Width(130)))
        {
            string defaultDir = Path.Combine(Application.dataPath, "../GameDataExports");
            if (!Directory.Exists(defaultDir)) defaultDir = Application.dataPath;

            string file = EditorUtility.OpenFilePanel("Select Economy / Items JSON", defaultDir, "json");
            if (!string.IsNullOrEmpty(file) && File.Exists(file))
            {
                loadedJsonFilePath = file;
                rawJsonInput = File.ReadAllText(file, Encoding.UTF8);
                ParseAndPreviewJson();
            }
        }
        if (GUILayout.Button("Paste Clipboard", GUILayout.Width(115)))
        {
            rawJsonInput = EditorGUIUtility.systemCopyBuffer ?? "";
            loadedJsonFilePath = "";
            ParseAndPreviewJson();
        }
        if (GUILayout.Button("Clear", GUILayout.Width(60)))
        {
            rawJsonInput = "";
            loadedJsonFilePath = "";
            previewEntries.Clear();
            statusMessage = "";
        }
        EditorGUILayout.EndHorizontal();

        if (!string.IsNullOrEmpty(loadedJsonFilePath))
        {
            EditorGUILayout.LabelField($"Loaded file: {loadedJsonFilePath}", EditorStyles.miniLabel);
        }

        jsonScrollPos = EditorGUILayout.BeginScrollView(jsonScrollPos, "box", GUILayout.Height(120));
        rawJsonInput = EditorGUILayout.TextArea(rawJsonInput, GUILayout.ExpandHeight(true));
        EditorGUILayout.EndScrollView();

        GUILayout.Space(6);

        // 3. Action Buttons
        int actionableCount = previewEntries.Count(e => e.IsActionable(createMissingAssets));
        int changedCount = previewEntries.Count(e => e.hasChanges);

        EditorGUILayout.BeginHorizontal();
        GUI.enabled = !string.IsNullOrWhiteSpace(rawJsonInput);
        if (GUILayout.Button("1. Parse & Preview Diff", GUILayout.Height(32)))
        {
            ParseAndPreviewJson();
        }

        GUI.enabled = actionableCount > 0;
        if (GUILayout.Button($"2. Apply Updates ({changedCount} changed / {actionableCount} matched)", GUILayout.Height(32)))
        {
            ExecuteImport();
        }
        GUI.enabled = true;
        EditorGUILayout.EndHorizontal();

        if (!string.IsNullOrEmpty(statusMessage))
        {
            GUILayout.Space(6);
            EditorGUILayout.HelpBox(statusMessage, statusType);
        }

        // 4. Preview Diff List
        if (previewEntries.Count > 0)
        {
            GUILayout.Space(6);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(
                $"Preview ({previewEntries.Count} total | {changedCount} changed | {previewEntries.Count(e => e.matchedAssets.Count == 0)} missing):",
                EditorStyles.boldLabel
            );
            showChangedOnly = EditorGUILayout.ToggleLeft("Show changed / warnings only", showChangedOnly, GUILayout.Width(195));
            EditorGUILayout.EndHorizontal();

            previewScrollPos = EditorGUILayout.BeginScrollView(previewScrollPos, "box", GUILayout.ExpandHeight(true));
            int rendered = 0;
            for (int i = 0; i < previewEntries.Count; i++)
            {
                ParsedItemEntry entry = previewEntries[i];
                if (showChangedOnly && !entry.hasChanges && entry.warnings.Count == 0 && entry.matchedAssets.Count > 0)
                    continue;

                rendered++;
                EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);

                string kindTag = entry.isScroll ? "[SCROLL]" : "[ITEM]";
                string statusTag;
                if (entry.matchedAssets.Count == 0)
                    statusTag = createMissingAssets ? "[NEW]" : "[MISSING]";
                else if (entry.matchedAssets.Count > 1)
                    statusTag = $"[x{entry.matchedAssets.Count}]";
                else
                    statusTag = entry.hasChanges ? "[DIFF]" : "[SAME]";

                EditorGUILayout.LabelField($"{kindTag}{statusTag} {entry.itemID}", EditorStyles.boldLabel, GUILayout.Width(250));

                if (entry.warnings.Count > 0)
                {
                    GUIStyle errStyle = new GUIStyle(EditorStyles.miniLabel) { normal = { textColor = new Color(0.92f, 0.28f, 0.25f) } };
                    EditorGUILayout.LabelField(string.Join("; ", entry.warnings), errStyle);
                }
                else if (entry.matchedAssets.Count == 0)
                {
                    GUIStyle missStyle = new GUIStyle(EditorStyles.miniLabel)
                    {
                        normal = { textColor = createMissingAssets ? new Color(0.25f, 0.7f, 0.95f) : new Color(0.95f, 0.6f, 0.15f) }
                    };
                    string msg = createMissingAssets
                        ? $"Will create new asset | Buy={entry.buyPrice}, Sell={entry.sellPrice}"
                        : "Not found in project (skipped)";
                    EditorGUILayout.LabelField(msg, missStyle);
                }
                else
                {
                    GUIStyle diffStyle = new GUIStyle(EditorStyles.miniLabel)
                    {
                        normal = { textColor = entry.hasChanges ? new Color(0.25f, 0.82f, 0.42f) : Color.gray }
                    };
                    EditorGUILayout.LabelField(entry.diffSummary, diffStyle);

                    if (GUILayout.Button("Ping", GUILayout.Width(45)))
                    {
                        Selection.activeObject = entry.matchedAssets[0];
                        EditorGUIUtility.PingObject(entry.matchedAssets[0]);
                    }
                }

                EditorGUILayout.EndHorizontal();
            }

            if (rendered == 0)
            {
                EditorGUILayout.LabelField("No changed items or warnings under current filter.", EditorStyles.centeredGreyMiniLabel);
            }

            EditorGUILayout.EndScrollView();
        }
    }

    private void ParseAndPreviewJson()
    {
        previewEntries.Clear();

        if (string.IsNullOrWhiteSpace(rawJsonInput))
        {
            statusMessage = "JSON input is empty.";
            statusType = MessageType.Warning;
            return;
        }

        try
        {
            string cleanedJson = UnwrapGoogleSheetEscapedJson(rawJsonInput);
            object root = SimpleJson.Parse(cleanedJson);

            List<RawRecord> rawRecords = ExtractAllRecords(root);
            if (rawRecords.Count == 0)
            {
                statusMessage = "No item or scroll records found in JSON. Expected an object with 'items'/'scrolls', or a JSON array [...].";
                statusType = MessageType.Error;
                return;
            }

            Dictionary<string, List<ItemData>> assetsById = BuildItemAssetLookup(out Dictionary<string, List<ItemData>> assetsByFileName);
            Dictionary<string, CraftingRecipe> recipesByName = BuildRecipeLookup();

            int missingCount = 0;
            int warningCount = 0;

            foreach (RawRecord rec in rawRecords)
            {
                Dictionary<string, object> row = rec.fields;
                ParsedItemEntry entry = new ParsedItemEntry();

                // Detect whether this record is a Scroll or regular Item
                bool hasScrollKey = HasKey(row, "scrollItemID", "Scroll_ItemID", "scroll_item_id");
                entry.isScroll = rec.fromScrollsCollection || hasScrollKey;

                string id = entry.isScroll
                    ? GetString(row, "scrollItemID", "Scroll_ItemID", "scroll_item_id", "itemID", "ItemID").Trim()
                    : GetString(row, "itemID", "ItemID", "item_id", "scrollItemID", "Scroll_ItemID").Trim();

                entry.itemID = id;
                if (string.IsNullOrEmpty(id))
                {
                    entry.warnings.Add("Missing itemID / scrollItemID");
                    warningCount++;
                    previewEntries.Add(entry);
                    continue;
                }

                // Match existing ScriptableObject assets anywhere in project
                if (assetsById.TryGetValue(id, out List<ItemData> exactMatches))
                {
                    entry.matchedAssets.AddRange(exactMatches);
                }
                else if (assetsByFileName.TryGetValue(id, out List<ItemData> nameMatches))
                {
                    entry.matchedAssets.AddRange(nameMatches);
                }

                if (entry.matchedAssets.Any(a => a is RecipeScrollItemData))
                {
                    entry.isScroll = true;
                }

                // Extract present fields cleanly (partial JSON safe)
                entry.hasItemName = HasKey(row, "itemName", "ItemName", "scrollName", "Scroll_Name", "name");
                entry.itemName = GetString(row, "itemName", "ItemName", "scrollName", "Scroll_Name", "name");

                entry.hasDescription = HasKey(row, "description", "Description");
                entry.description = GetString(row, "description", "Description");

                entry.hasBuyPrice = HasKey(row, "buyPrice", "BuyPrice", "buy_price");
                entry.buyPrice = Mathf.Max(0, GetInt(row, 0, "buyPrice", "BuyPrice", "buy_price"));

                entry.hasSellPrice = HasKey(row, "sellPrice", "SellPrice", "sell_price");
                entry.sellPrice = Mathf.Max(0, GetInt(row, 0, "sellPrice", "SellPrice", "sell_price"));

                entry.hasCanSell = HasKey(row, "canSell", "CanSell", "can_sell");
                entry.canSell = GetBool(row, true, "canSell", "CanSell", "can_sell");

                entry.hasMaxStack = HasKey(row, "maxStack", "MaxStack", "max_stack");
                entry.maxStack = Mathf.Max(1, GetInt(row, 99, "maxStack", "MaxStack", "max_stack"));

                entry.hasCropId = HasKey(row, "cropId", "CropId", "crop_id");
                entry.cropId = GetString(row, "cropId", "CropId", "crop_id").Trim();

                // Enum validations
                if (HasKey(row, "itemType", "ItemType", "item_type"))
                {
                    string rawType = GetString(row, "itemType", "ItemType", "item_type").Trim();
                    if (!string.IsNullOrEmpty(rawType))
                    {
                        if (Enum.TryParse(rawType, true, out ItemType parsedItemType))
                        {
                            entry.hasItemType = true;
                            entry.itemType = parsedItemType;
                        }
                        else
                        {
                            entry.warnings.Add($"Invalid ItemType '{rawType}'");
                        }
                    }
                }

                if (HasKey(row, "toolType", "ToolType", "tool_type"))
                {
                    string rawTool = GetString(row, "toolType", "ToolType", "tool_type").Trim();
                    if (!string.IsNullOrEmpty(rawTool))
                    {
                        if (Enum.TryParse(rawTool, true, out ToolType parsedToolType))
                        {
                            entry.hasToolType = true;
                            entry.toolType = parsedToolType;
                        }
                        else
                        {
                            entry.warnings.Add($"Invalid ToolType '{rawTool}'");
                        }
                    }
                }

                if (HasKey(row, "fertilizerType", "FertilizerType", "fertilizer_type"))
                {
                    string rawFert = GetString(row, "fertilizerType", "FertilizerType", "fertilizer_type").Trim();
                    if (!string.IsNullOrEmpty(rawFert))
                    {
                        if (Enum.TryParse(rawFert, true, out FertilizerType parsedFertType))
                        {
                            entry.hasFertilizerType = true;
                            entry.fertilizerType = parsedFertType;
                        }
                        else
                        {
                            entry.warnings.Add($"Invalid FertilizerType '{rawFert}'");
                        }
                    }
                }

                // Scroll recipe reference lookup
                string recipeRefName = GetString(row, "unlocksRecipeName", "Unlocks_Recipe_Asset", "recipeToUnlock").Trim();
                if (!string.IsNullOrEmpty(recipeRefName) &&
                    !recipeRefName.Equals("NONE", StringComparison.OrdinalIgnoreCase) &&
                    recipesByName.TryGetValue(recipeRefName, out CraftingRecipe foundRecipe))
                {
                    entry.resolvedRecipeToUnlock = foundRecipe;
                }

                if (entry.warnings.Count > 0)
                    warningCount++;

                if (entry.matchedAssets.Count == 0)
                {
                    missingCount++;
                    entry.hasChanges = createMissingAssets;
                }
                else
                {
                    ComputeDiffSummary(entry);
                }

                previewEntries.Add(entry);
            }

            int changedCount = previewEntries.Count(e => e.hasChanges);
            statusMessage = $"Parsed {previewEntries.Count} records ({previewEntries.Count(e => !e.isScroll)} Items, {previewEntries.Count(e => e.isScroll)} Scrolls). " +
                            $"Matched: {previewEntries.Count - missingCount} | Changed: {changedCount} | Missing: {missingCount}" +
                            (warningCount > 0 ? $" | Warnings: {warningCount}" : ".");
            statusType = warningCount > 0 ? MessageType.Warning : MessageType.Info;
        }
        catch (Exception ex)
        {
            statusMessage = $"JSON Parse Error: {ex.Message}";
            statusType = MessageType.Error;
        }
    }

    private void ComputeDiffSummary(ParsedItemEntry entry)
    {
        ItemData sample = entry.matchedAssets[0];
        List<string> changes = new List<string>();

        if (updateEconomy)
        {
            if (entry.hasBuyPrice && sample.BuyPrice != entry.buyPrice)
                changes.Add($"Buy:{sample.BuyPrice}->{entry.buyPrice}");
            if (entry.hasSellPrice && sample.SellPrice != entry.sellPrice)
                changes.Add($"Sell:{sample.SellPrice}->{entry.sellPrice}");
            if (entry.hasCanSell && sample.CanSell != entry.canSell)
                changes.Add($"CanSell:{sample.CanSell}->{entry.canSell}");
        }

        if (updateMetadata)
        {
            if (entry.hasItemName && (sample.ItemName ?? "") != entry.itemName)
                changes.Add("Name");
            if (entry.hasDescription && (sample.Description ?? "") != entry.description)
                changes.Add("Desc");
        }

        if (updateClassificationAndStack && !entry.isScroll)
        {
            if (entry.hasItemType && sample.ItemType != entry.itemType)
                changes.Add($"Type:{sample.ItemType}->{entry.itemType}");
            if (entry.hasToolType && sample.ToolType != entry.toolType)
                changes.Add($"Tool:{sample.ToolType}->{entry.toolType}");
            if (entry.hasCropId && (sample.CropId ?? "") != entry.cropId)
                changes.Add($"CropId:'{sample.CropId}'->'{entry.cropId}'");
            if (entry.hasFertilizerType && sample.FertilizerType != entry.fertilizerType)
                changes.Add($"Fert:{sample.FertilizerType}->{entry.fertilizerType}");
            if (entry.hasMaxStack && sample.MaxStack != entry.maxStack)
                changes.Add($"Stack:{sample.MaxStack}->{entry.maxStack}");
        }

        if (autoLinkScrollRecipes && entry.isScroll && entry.resolvedRecipeToUnlock != null && sample is RecipeScrollItemData scrollSample)
        {
            if (scrollSample.recipeToUnlock == null)
                changes.Add($"LinkRecipe:{entry.resolvedRecipeToUnlock.name}");
        }

        entry.hasChanges = changes.Count > 0;
        entry.diffSummary = changes.Count > 0
            ? string.Join(" | ", changes)
            : $"Up to date (Buy={sample.BuyPrice}, Sell={sample.SellPrice})";
    }

    private void ExecuteImport()
    {
        if (previewEntries.Count == 0)
            return;

        string normalizedCreateDir = NormalizeAssetFolderPath(createFolderPath);
        if (createMissingAssets)
        {
            if (!normalizedCreateDir.StartsWith("Assets", StringComparison.Ordinal))
            {
                statusMessage = "New Assets Folder must be inside 'Assets/'.";
                statusType = MessageType.Error;
                return;
            }
            EnsureFolderExists(normalizedCreateDir);
        }

        int updatedAssetCount = 0;
        int createdAssetCount = 0;
        int skippedCount = 0;

        try
        {
            AssetDatabase.StartAssetEditing();

            foreach (ParsedItemEntry entry in previewEntries)
            {
                if (string.IsNullOrEmpty(entry.itemID))
                {
                    skippedCount++;
                    continue;
                }

                if (entry.matchedAssets.Count > 0)
                {
                    foreach (ItemData target in entry.matchedAssets)
                    {
                        if (target == null) continue;
                        if (ApplyEntryToAsset(target, entry, isNewAsset: false))
                        {
                            updatedAssetCount++;
                        }
                    }
                }
                else if (createMissingAssets)
                {
                    string safeName = SanitizeFileName(entry.itemID);
                    string assetPath = AssetDatabase.GenerateUniqueAssetPath($"{normalizedCreateDir}/{safeName}.asset");

                    ItemData created = entry.isScroll
                        ? (ItemData)CreateInstance<RecipeScrollItemData>()
                        : CreateInstance<ItemData>();

                    AssetDatabase.CreateAsset(created, assetPath);
                    ApplyEntryToAsset(created, entry, isNewAsset: true);
                    createdAssetCount++;
                }
                else
                {
                    skippedCount++;
                }
            }
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        statusMessage = $"Import complete! Updated assets: {updatedAssetCount}, Created assets: {createdAssetCount}, Skipped: {skippedCount}.";
        statusType = MessageType.Info;
        Debug.Log($"[ItemDataJsonImporter] {statusMessage}");

        ParseAndPreviewJson();
    }

    private bool ApplyEntryToAsset(ItemData target, ParsedItemEntry entry, bool isNewAsset)
    {
        Undo.RecordObject(target, "Import ItemData JSON");
        SerializedObject so = new SerializedObject(target);
        so.Update();

        if (isNewAsset)
        {
            SetStringProp(so, "itemID", entry.itemID);
        }

        if (updateMetadata || isNewAsset)
        {
            if (entry.hasItemName)
                SetStringProp(so, "itemName", entry.itemName);
            if (entry.hasDescription)
                SetStringProp(so, "description", entry.description);
        }

        if (updateEconomy || isNewAsset)
        {
            if (entry.hasBuyPrice)
                SetIntProp(so, "buyPrice", entry.buyPrice);
            if (entry.hasSellPrice)
                SetIntProp(so, "sellPrice", entry.sellPrice);
            if (entry.hasCanSell)
                SetBoolProp(so, "canSell", entry.canSell);
        }

        if (updateClassificationAndStack || isNewAsset)
        {
            if (entry.hasItemType)
                SetEnumProp(so, "itemType", entry.itemType);
            if (entry.hasToolType)
                SetEnumProp(so, "toolType", entry.toolType);
            if (entry.hasCropId)
                SetStringProp(so, "cropId", entry.cropId);
            if (entry.hasFertilizerType)
                SetEnumProp(so, "fertilizerType", entry.fertilizerType);
            if (entry.hasMaxStack)
                SetIntProp(so, "maxStack", entry.maxStack);
        }

        bool modified = so.ApplyModifiedProperties();

        if (autoLinkScrollRecipes && entry.isScroll && entry.resolvedRecipeToUnlock != null && target is RecipeScrollItemData scrollTarget)
        {
            if (scrollTarget.recipeToUnlock == null)
            {
                scrollTarget.recipeToUnlock = entry.resolvedRecipeToUnlock;
                modified = true;
            }
        }

        if (modified || isNewAsset)
        {
            EditorUtility.SetDirty(target);
        }

        return modified || isNewAsset;
    }

    #region SerializedProperty Helpers

    private static void SetStringProp(SerializedObject so, string propName, string value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null && prop.propertyType == SerializedPropertyType.String)
        {
            prop.stringValue = value ?? "";
        }
    }

    private static void SetIntProp(SerializedObject so, string propName, int value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null && prop.propertyType == SerializedPropertyType.Integer)
        {
            prop.intValue = value;
        }
    }

    private static void SetBoolProp(SerializedObject so, string propName, bool value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null && prop.propertyType == SerializedPropertyType.Boolean)
        {
            prop.boolValue = value;
        }
    }

    private static void SetEnumProp<TEnum>(SerializedObject so, string propName, TEnum enumValue) where TEnum : struct, Enum
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop == null || prop.propertyType != SerializedPropertyType.Enum)
            return;

        string targetName = enumValue.ToString();
        int idx = Array.FindIndex(prop.enumNames, n => n.Equals(targetName, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0)
        {
            prop.enumValueIndex = idx;
        }
        else
        {
            prop.intValue = Convert.ToInt32(enumValue);
        }
    }

    #endregion

    #region Asset Discovery & JSON Extraction

    private static Dictionary<string, List<ItemData>> BuildItemAssetLookup(out Dictionary<string, List<ItemData>> byAssetName)
    {
        Dictionary<string, List<ItemData>> byId = new Dictionary<string, List<ItemData>>(StringComparer.OrdinalIgnoreCase);
        byAssetName = new Dictionary<string, List<ItemData>>(StringComparer.OrdinalIgnoreCase);

        string[] guids = AssetDatabase.FindAssets("t:ItemData");
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            ItemData asset = AssetDatabase.LoadAssetAtPath<ItemData>(path);
            if (asset == null) continue;

            if (!string.IsNullOrWhiteSpace(asset.ItemID))
            {
                string key = asset.ItemID.Trim();
                if (!byId.TryGetValue(key, out List<ItemData> list))
                {
                    list = new List<ItemData>();
                    byId[key] = list;
                }
                list.Add(asset);
            }

            if (!string.IsNullOrWhiteSpace(asset.name))
            {
                string nameKey = asset.name.Trim();
                if (!byAssetName.TryGetValue(nameKey, out List<ItemData> nameList))
                {
                    nameList = new List<ItemData>();
                    byAssetName[nameKey] = nameList;
                }
                nameList.Add(asset);
            }
        }

        return byId;
    }

    private static Dictionary<string, CraftingRecipe> BuildRecipeLookup()
    {
        Dictionary<string, CraftingRecipe> map = new Dictionary<string, CraftingRecipe>(StringComparer.OrdinalIgnoreCase);
        string[] guids = AssetDatabase.FindAssets("t:CraftingRecipe");
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            CraftingRecipe recipe = AssetDatabase.LoadAssetAtPath<CraftingRecipe>(path);
            if (recipe != null && !map.ContainsKey(recipe.name))
            {
                map[recipe.name] = recipe;
            }
        }
        return map;
    }

    private static List<RawRecord> ExtractAllRecords(object root)
    {
        List<RawRecord> records = new List<RawRecord>();

        if (root is List<object> rootList)
        {
            foreach (object obj in rootList)
            {
                if (obj is Dictionary<string, object> dict)
                {
                    records.Add(new RawRecord { fields = dict, fromScrollsCollection = false });
                }
            }
            return records;
        }

        if (root is Dictionary<string, object> rootObj)
        {
            bool foundNamedCollection = false;

            foreach (var kv in rootObj)
            {
                if (kv.Key.Equals("items", StringComparison.OrdinalIgnoreCase) && kv.Value is List<object> itemList)
                {
                    foundNamedCollection = true;
                    foreach (object obj in itemList)
                    {
                        if (obj is Dictionary<string, object> dict)
                            records.Add(new RawRecord { fields = dict, fromScrollsCollection = false });
                    }
                }
                else if (kv.Key.Equals("scrolls", StringComparison.OrdinalIgnoreCase) && kv.Value is List<object> scrollList)
                {
                    foundNamedCollection = true;
                    foreach (object obj in scrollList)
                    {
                        if (obj is Dictionary<string, object> dict)
                            records.Add(new RawRecord { fields = dict, fromScrollsCollection = true });
                    }
                }
            }

            if (foundNamedCollection)
                return records;

            // Fallback for generic wrapper keys like "data" or "rows"
            foreach (var kv in rootObj)
            {
                if (kv.Value is List<object> genericList)
                {
                    foreach (object obj in genericList)
                    {
                        if (obj is Dictionary<string, object> dict)
                            records.Add(new RawRecord { fields = dict, fromScrollsCollection = false });
                    }
                    if (records.Count > 0)
                        return records;
                }
            }
        }

        return records;
    }

    private static string UnwrapGoogleSheetEscapedJson(string raw)
    {
        string trimmed = raw.Trim();
        if (trimmed.Length >= 2 && trimmed.StartsWith("\"") && trimmed.EndsWith("\""))
        {
            string inner = trimmed.Substring(1, trimmed.Length - 2).Replace("\"\"", "\"");
            string innerTrim = inner.Trim();
            if (innerTrim.StartsWith("{") || innerTrim.StartsWith("["))
                return innerTrim;
        }
        return trimmed;
    }

    private static bool HasKey(Dictionary<string, object> dict, params string[] keys)
    {
        foreach (string k in keys)
        {
            foreach (var kv in dict)
            {
                if (kv.Key.Equals(k, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        return false;
    }

    private static string GetString(Dictionary<string, object> dict, params string[] keys)
    {
        foreach (string k in keys)
        {
            foreach (var kv in dict)
            {
                if (kv.Key.Equals(k, StringComparison.OrdinalIgnoreCase) && kv.Value != null)
                    return Convert.ToString(kv.Value, CultureInfo.InvariantCulture) ?? "";
            }
        }
        return "";
    }

    private static int GetInt(Dictionary<string, object> dict, int defaultValue, params string[] keys)
    {
        string raw = GetString(dict, keys);
        if (int.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out int iVal))
            return iVal;
        if (double.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out double dVal))
            return Mathf.RoundToInt((float)dVal);
        return defaultValue;
    }

    private static bool GetBool(Dictionary<string, object> dict, bool defaultValue, params string[] keys)
    {
        foreach (string k in keys)
        {
            foreach (var kv in dict)
            {
                if (kv.Key.Equals(k, StringComparison.OrdinalIgnoreCase) && kv.Value != null)
                {
                    if (kv.Value is bool b) return b;
                    string s = Convert.ToString(kv.Value, CultureInfo.InvariantCulture)?.Trim() ?? "";
                    if (s.Equals("true", StringComparison.OrdinalIgnoreCase) || s == "1") return true;
                    if (s.Equals("false", StringComparison.OrdinalIgnoreCase) || s == "0") return false;
                }
            }
        }
        return defaultValue;
    }

    private static string NormalizeAssetFolderPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "Assets";
        return path.Trim().Replace('\\', '/').TrimEnd('/');
    }

    private static void EnsureFolderExists(string assetFolderPath)
    {
        if (AssetDatabase.IsValidFolder(assetFolderPath)) return;
        string[] segments = assetFolderPath.Split('/');
        string current = segments[0];
        for (int i = 1; i < segments.Length; i++)
        {
            string next = $"{current}/{segments[i]}";
            if (!AssetDatabase.IsValidFolder(next))
                AssetDatabase.CreateFolder(current, segments[i]);
            current = next;
        }
    }

    private static string SanitizeFileName(string rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName)) return "";
        char[] invalid = Path.GetInvalidFileNameChars();
        StringBuilder sb = new StringBuilder(rawName.Length);
        foreach (char c in rawName.Trim())
        {
            if (Array.IndexOf(invalid, c) < 0)
                sb.Append(c);
        }
        return sb.ToString().Trim();
    }

    private class RawRecord
    {
        public Dictionary<string, object> fields;
        public bool fromScrollsCollection;
    }

    private class ParsedItemEntry
    {
        public string itemID;
        public bool isScroll;
        public List<ItemData> matchedAssets = new List<ItemData>();

        public bool hasItemName;
        public string itemName;

        public bool hasDescription;
        public string description;

        public bool hasBuyPrice;
        public int buyPrice;

        public bool hasSellPrice;
        public int sellPrice;

        public bool hasCanSell;
        public bool canSell;

        public bool hasMaxStack;
        public int maxStack;

        public bool hasCropId;
        public string cropId;

        public bool hasItemType;
        public ItemType itemType;

        public bool hasToolType;
        public ToolType toolType;

        public bool hasFertilizerType;
        public FertilizerType fertilizerType;

        public CraftingRecipe resolvedRecipeToUnlock;

        public bool hasChanges;
        public string diffSummary = "";
        public List<string> warnings = new List<string>();

        public bool IsActionable(bool allowCreate) =>
            !string.IsNullOrEmpty(itemID) && (matchedAssets.Count > 0 || allowCreate);
    }

    #endregion

    #region Lightweight Self-Contained JSON Parser

    private static class SimpleJson
    {
        public static object Parse(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            int index = 0;
            return ParseValue(json, ref index);
        }

        private static object ParseValue(string json, ref int index)
        {
            SkipWhitespace(json, ref index);
            if (index >= json.Length) return null;

            char c = json[index];
            if (c == '{') return ParseObject(json, ref index);
            if (c == '[') return ParseArray(json, ref index);
            if (c == '"') return ParseString(json, ref index);
            if (c == 't' || c == 'f' || c == 'T' || c == 'F') return ParseBool(json, ref index);
            if (c == 'n' || c == 'N') return ParseNull(json, ref index);
            return ParseNumber(json, ref index);
        }

        private static Dictionary<string, object> ParseObject(string json, ref int index)
        {
            Dictionary<string, object> dict = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            index++; // '{'

            while (true)
            {
                SkipWhitespace(json, ref index);
                if (index >= json.Length) break;
                if (json[index] == '}') { index++; break; }

                string key = ParseString(json, ref index);
                SkipWhitespace(json, ref index);
                if (index < json.Length && json[index] == ':') index++;

                object val = ParseValue(json, ref index);
                dict[key] = val;

                SkipWhitespace(json, ref index);
                if (index < json.Length && json[index] == ',') { index++; continue; }
                if (index < json.Length && json[index] == '}') { index++; break; }
            }

            return dict;
        }

        private static List<object> ParseArray(string json, ref int index)
        {
            List<object> list = new List<object>();
            index++; // '['

            while (true)
            {
                SkipWhitespace(json, ref index);
                if (index >= json.Length) break;
                if (json[index] == ']') { index++; break; }

                list.Add(ParseValue(json, ref index));

                SkipWhitespace(json, ref index);
                if (index < json.Length && json[index] == ',') { index++; continue; }
                if (index < json.Length && json[index] == ']') { index++; break; }
            }

            return list;
        }

        private static string ParseString(string json, ref int index)
        {
            StringBuilder sb = new StringBuilder();
            index++; // '"'

            while (index < json.Length)
            {
                char c = json[index++];
                if (c == '"') break;

                if (c == '\\' && index < json.Length)
                {
                    char esc = json[index++];
                    switch (esc)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (index + 4 <= json.Length)
                            {
                                string hex = json.Substring(index, 4);
                                if (ushort.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort code))
                                    sb.Append((char)code);
                                index += 4;
                            }
                            break;
                        default: sb.Append(esc); break;
                    }
                }
                else
                {
                    sb.Append(c);
                }
            }

            return sb.ToString();
        }

        private static object ParseNumber(string json, ref int index)
        {
            int start = index;
            while (index < json.Length && "0123456789+-.eE".IndexOf(json[index]) >= 0)
            {
                index++;
            }

            string numStr = json.Substring(start, index - start);
            if (long.TryParse(numStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out long l))
                return l;
            if (double.TryParse(numStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
                return d;
            return 0;
        }

        private static bool ParseBool(string json, ref int index)
        {
            if (json.Substring(index).StartsWith("true", StringComparison.OrdinalIgnoreCase))
            {
                index += 4;
                return true;
            }
            if (json.Substring(index).StartsWith("false", StringComparison.OrdinalIgnoreCase))
            {
                index += 5;
                return false;
            }
            return false;
        }

        private static object ParseNull(string json, ref int index)
        {
            if (json.Substring(index).StartsWith("null", StringComparison.OrdinalIgnoreCase))
            {
                index += 4;
            }
            return null;
        }

        private static void SkipWhitespace(string json, ref int index)
        {
            while (index < json.Length && char.IsWhiteSpace(json[index]))
            {
                index++;
            }
        }
    }

    #endregion
}