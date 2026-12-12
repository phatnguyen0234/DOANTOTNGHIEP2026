using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(ShopNPC))]
public class ShopNPCEditor : Editor
{
    private string lastImportSummary = "";
    private MessageType lastImportMessageType = MessageType.Info;

    public override void OnInspectorGUI()
    {
        ShopNPC npc = (ShopNPC)target;

        // Top JSON Import/Export Toolbar right inside ShopNPC Inspector
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("JSON Shop Importer (1-Click NPC Setup)", EditorStyles.boldLabel);
        EditorGUILayout.LabelField(
            "Assign a .json TextAsset below or browse any .json file to auto-fill Permanent, Seasonal, and Daily pools.",
            EditorStyles.wordWrappedMiniLabel
        );

        EditorGUILayout.Space(4);

        EditorGUILayout.BeginHorizontal();
        GUI.enabled = npc.EditorShopConfigJson != null;
        if (GUILayout.Button("Import From Assigned JSON", GUILayout.Height(26)))
        {
            string jsonText = npc.EditorShopConfigJson.text;
            ImportJsonIntoNpc(npc, jsonText, npc.EditorShopConfigJson.name + ".json");
        }
        GUI.enabled = true;

        if (GUILayout.Button("Browse & Import .json File...", GUILayout.Height(26)))
        {
            string path = EditorUtility.OpenFilePanel("Select NPC Shop JSON", Application.dataPath, "json");
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                string jsonText = File.ReadAllText(path, Encoding.UTF8);

                // If chosen file is inside Assets/, auto-link it as TextAsset on ShopNPC
                string dataPathNorm = Application.dataPath.Replace('\\', '/');
                string chosenNorm = path.Replace('\\', '/');
                if (chosenNorm.StartsWith(dataPathNorm, StringComparison.OrdinalIgnoreCase))
                {
                    string assetRelPath = "Assets" + chosenNorm.Substring(dataPathNorm.Length);
                    TextAsset linkedAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(assetRelPath);
                    if (linkedAsset != null)
                    {
                        Undo.RecordObject(npc, "Assign Shop Config JSON");
                        npc.EditorShopConfigJson = linkedAsset;
                    }
                }

                ImportJsonIntoNpc(npc, jsonText, Path.GetFileName(path));
            }
        }
        EditorGUILayout.EndHorizontal();

        if (GUILayout.Button("Export Current NPC Stock to .json...", GUILayout.Height(22)))
        {
            ExportNpcToJson(npc);
        }

        if (!string.IsNullOrEmpty(lastImportSummary))
        {
            EditorGUILayout.Space(4);
            EditorGUILayout.HelpBox(lastImportSummary, lastImportMessageType);
        }

        EditorGUILayout.EndVertical();
        EditorGUILayout.Space(6);

        // Draw standard ShopNPC Inspector fields below
        DrawDefaultInspector();
    }

    private void ImportJsonIntoNpc(ShopNPC npc, string jsonText, string sourceLabel)
    {
        if (string.IsNullOrWhiteSpace(jsonText))
        {
            lastImportSummary = $"File '{sourceLabel}' is empty.";
            lastImportMessageType = MessageType.Error;
            return;
        }

        try
        {
            object root = SimpleJson.Parse(jsonText);
            Dictionary<string, ItemData> itemById = BuildItemLookup();

            string importedNpcId = "";
            string importedNpcName = "";
            int itemsPerRotation = npc.EditorItemsPerRotation > 0 ? npc.EditorItemsPerRotation : 4;
            int daysBetweenRefresh = npc.EditorDaysBetweenRefresh > 0 ? npc.EditorDaysBetweenRefresh : 1;

            List<Dictionary<string, object>> itemRecords = new List<Dictionary<string, object>>();

            if (root is Dictionary<string, object> rootObj)
            {
                importedNpcId = GetString(rootObj, "npcId", "NpcID", "npc_id");
                importedNpcName = GetString(rootObj, "npcName", "NpcName", "npc_name");
                itemsPerRotation = GetInt(rootObj, itemsPerRotation, "itemsPerRotation", "ItemsPerRotation", "items_per_rotation");
                daysBetweenRefresh = GetInt(rootObj, daysBetweenRefresh, "daysBetweenRefresh", "DaysBetweenRefresh", "days_between_refresh");

                itemRecords = ExtractItemList(rootObj);
            }
            else if (root is List<object> rootArray)
            {
                foreach (object elem in rootArray)
                {
                    if (elem is Dictionary<string, object> dict)
                        itemRecords.Add(dict);
                }
            }

            if (itemRecords.Count == 0)
            {
                lastImportSummary = $"No shop items found in '{sourceLabel}'. Expected 'items': [...] array.";
                lastImportMessageType = MessageType.Error;
                return;
            }

            List<ShopItem> permList = new List<ShopItem>();
            List<ShopItem> seasList = new List<ShopItem>();
            List<ShopItem> dailyList = new List<ShopItem>();
            List<string> warnings = new List<string>();

            for (int i = 0; i < itemRecords.Count; i++)
            {
                Dictionary<string, object> row = itemRecords[i];

                // If flat master table contains multiple NPCs, filter by npcId when specified
                string rowNpcId = GetString(row, "npcId", "NpcID", "npc_id").Trim();
                if (!string.IsNullOrEmpty(importedNpcId) &&
                    !string.IsNullOrEmpty(rowNpcId) &&
                    !rowNpcId.Equals(importedNpcId, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string itemId = GetString(row, "itemId", "ItemID", "item_id").Trim();
                if (string.IsNullOrEmpty(itemId))
                {
                    warnings.Add($"Row {i + 1}: missing itemId");
                    continue;
                }

                if (!itemById.TryGetValue(itemId, out ItemData resolvedItem) || resolvedItem == null)
                {
                    warnings.Add($"ItemID '{itemId}' not found in ItemData assets");
                    continue;
                }

                string bucketRaw = GetString(row, "bucket", "Bucket", "cycleType", "StockCycleType").Trim();
                StockCycleType bucket = ParseBucket(bucketRaw);

                int stock = GetInt(row, bucket == StockCycleType.Permanent ? -1 : 5, "stock", "Stock");
                List<Season> validSeasons = ParseSeasons(row);
                ShopUnlockCondition unlockCond = ParseUnlockCondition(row, itemById, warnings);

                ShopItem shopItem = new ShopItem
                {
                    itemData = resolvedItem,
                    stock = stock,
                    validSeasons = validSeasons,
                    unlockCondition = unlockCond,
                    cycleType = bucket
                };

                switch (bucket)
                {
                    case StockCycleType.Permanent:
                        permList.Add(shopItem);
                        break;
                    case StockCycleType.Seasonal:
                        seasList.Add(shopItem);
                        break;
                    case StockCycleType.Daily:
                    default:
                        dailyList.Add(shopItem);
                        break;
                }
            }

            Undo.RecordObject(npc, "Import ShopNPC JSON");
            npc.EditorApplyImportedConfig(
                importedNpcId,
                importedNpcName,
                itemsPerRotation,
                daysBetweenRefresh,
                permList,
                seasList,
                dailyList
            );
            EditorUtility.SetDirty(npc);
            PrefabUtility.RecordPrefabInstancePropertyModifications(npc);

            string summary =
                $"Imported '{sourceLabel}' into {npc.NpcName} ({npc.NpcId}): " +
                $"{permList.Count} Permanent, {seasList.Count} Seasonal, {dailyList.Count} Daily Pool " +
                $"(Pick {itemsPerRotation} every {daysBetweenRefresh} day(s)).";

            if (warnings.Count > 0)
            {
                summary += $"\nWarnings ({warnings.Count}): " + string.Join("; ", warnings);
                lastImportMessageType = MessageType.Warning;
                Debug.LogWarning($"[ShopNPCEditor] {summary}", npc);
            }
            else
            {
                lastImportMessageType = MessageType.Info;
                Debug.Log($"[ShopNPCEditor] {summary}", npc);
            }

            lastImportSummary = summary;
        }
        catch (Exception ex)
        {
            lastImportSummary = $"JSON Parse Error in '{sourceLabel}': {ex.Message}";
            lastImportMessageType = MessageType.Error;
            Debug.LogError($"[ShopNPCEditor] {lastImportSummary}", npc);
        }
    }

    private void ExportNpcToJson(ShopNPC npc)
    {
        string defaultName = string.IsNullOrWhiteSpace(npc.NpcId) ? npc.gameObject.name : npc.NpcId;
        string savePath = EditorUtility.SaveFilePanel("Export ShopNPC Config to JSON", Application.dataPath, defaultName, "json");
        if (string.IsNullOrEmpty(savePath))
            return;

        StringBuilder sb = new StringBuilder();
        sb.AppendLine("{");
        sb.AppendLine("  \"npcId\": \"" + EscapeJson(npc.NpcId) + "\",");
        sb.AppendLine("  \"npcName\": \"" + EscapeJson(npc.NpcName) + "\",");
        sb.AppendLine("  \"itemsPerRotation\": " + npc.EditorItemsPerRotation + ",");
        sb.AppendLine("  \"daysBetweenRefresh\": " + npc.EditorDaysBetweenRefresh + ",");
        sb.AppendLine("  \"items\": [");

        List<(string bucket, ShopItem item)> all = new List<(string, ShopItem)>();
        if (npc.EditorPermanentItems != null)
            foreach (var it in npc.EditorPermanentItems) if (it?.itemData != null) all.Add(("Permanent", it));
        if (npc.EditorSeasonalItems != null)
            foreach (var it in npc.EditorSeasonalItems) if (it?.itemData != null) all.Add(("Seasonal", it));
        if (npc.EditorDailyPoolItems != null)
            foreach (var it in npc.EditorDailyPoolItems) if (it?.itemData != null) all.Add(("Daily", it));

        for (int i = 0; i < all.Count; i++)
        {
            var (bucket, it) = all[i];
            string seasonsStr = (it.validSeasons == null || it.validSeasons.Count == 0)
                ? "All"
                : string.Join(",", it.validSeasons);

            ShopUnlockCondition cond = it.unlockCondition ?? new ShopUnlockCondition();
            string reqMatId = cond.requiredMaterial != null ? cond.requiredMaterial.ItemID : "";
            string reqHoliday = cond.requiredHolidayEventId ?? "";

            sb.Append("    { ");
            sb.Append("\"bucket\": \"" + bucket + "\", ");
            sb.Append("\"itemId\": \"" + EscapeJson(it.itemData.ItemID) + "\", ");
            sb.Append("\"stock\": " + it.stock + ", ");
            sb.Append("\"validSeasons\": \"" + EscapeJson(seasonsStr) + "\", ");
            sb.Append("\"unlockConditionType\": \"" + cond.conditionType + "\", ");
            sb.Append("\"requiredDaysPlayed\": " + cond.requiredDaysPlayed + ", ");
            sb.Append("\"requiredMaterialId\": \"" + EscapeJson(reqMatId) + "\", ");
            sb.Append("\"requiredHolidayEventId\": \"" + EscapeJson(reqHoliday) + "\"");
            sb.Append(i < all.Count - 1 ? " }," : " }");
            sb.AppendLine();
        }

        sb.AppendLine("  ]");
        sb.AppendLine("}");

        File.WriteAllText(savePath, sb.ToString(), new UTF8Encoding(false));
        AssetDatabase.Refresh();
        lastImportSummary = $"Exported {all.Count} items to '{Path.GetFileName(savePath)}'.";
        lastImportMessageType = MessageType.Info;
    }

    private static StockCycleType ParseBucket(string raw)
    {
        if (string.IsNullOrEmpty(raw))
            return StockCycleType.Daily;

        if (raw.Equals("Permanent", StringComparison.OrdinalIgnoreCase))
            return StockCycleType.Permanent;

        if (raw.Equals("Seasonal", StringComparison.OrdinalIgnoreCase))
            return StockCycleType.Seasonal;

        return StockCycleType.Daily;
    }

    private static List<Season> ParseSeasons(Dictionary<string, object> row)
    {
        List<Season> result = new List<Season>();

        // Support array format: "validSeasons": ["Spring", "Summer"]
        foreach (var kv in row)
        {
            if ((kv.Key.Equals("validSeasons", StringComparison.OrdinalIgnoreCase) ||
                 kv.Key.Equals("ValidSeasons", StringComparison.OrdinalIgnoreCase)) &&
                kv.Value is List<object> arr)
            {
                foreach (object elem in arr)
                {
                    string token = Convert.ToString(elem, CultureInfo.InvariantCulture)?.Trim();
                    if (!string.IsNullOrEmpty(token) &&
                        !token.Equals("All", StringComparison.OrdinalIgnoreCase) &&
                        Enum.TryParse(token, true, out Season parsedSeason) &&
                        !result.Contains(parsedSeason))
                    {
                        result.Add(parsedSeason);
                    }
                }
                return result;
            }
        }

        // Support comma-separated string format: "validSeasons": "Spring,Summer" or "All"
        string raw = GetString(row, "validSeasons", "ValidSeasons", "seasons").Trim();
        if (string.IsNullOrEmpty(raw) || raw.Equals("All", StringComparison.OrdinalIgnoreCase))
            return result;

        string[] parts = raw.Split(',');
        foreach (string part in parts)
        {
            string token = part.Trim();
            if (!string.IsNullOrEmpty(token) &&
                Enum.TryParse(token, true, out Season parsedSeason) &&
                !result.Contains(parsedSeason))
            {
                result.Add(parsedSeason);
            }
        }

        return result;
    }

    private static ShopUnlockCondition ParseUnlockCondition(
        Dictionary<string, object> row,
        Dictionary<string, ItemData> itemById,
        List<string> warnings)
    {
        ShopUnlockCondition cond = new ShopUnlockCondition();

        string typeRaw = GetString(row, "unlockConditionType", "UnlockConditionType", "conditionType").Trim();
        if (!string.IsNullOrEmpty(typeRaw) &&
            Enum.TryParse(typeRaw, true, out ShopUnlockConditionType parsedType))
        {
            cond.conditionType = parsedType;
        }

        cond.requiredDaysPlayed = Mathf.Max(0, GetInt(row, 0, "requiredDaysPlayed", "RequiredDaysPlayed"));
        cond.requiredHolidayEventId = GetString(row, "requiredHolidayEventId", "RequiredHolidayEventId").Trim();

        string reqMatId = GetString(row, "requiredMaterialId", "RequiredMaterialID", "requiredMaterial").Trim();
        if (!string.IsNullOrEmpty(reqMatId))
        {
            if (itemById.TryGetValue(reqMatId, out ItemData matAsset))
            {
                cond.requiredMaterial = matAsset;
            }
            else
            {
                warnings.Add($"RequiredMaterialID '{reqMatId}' not found in ItemData assets");
            }
        }

        return cond;
    }

    private static Dictionary<string, ItemData> BuildItemLookup()
    {
        Dictionary<string, ItemData> map = new Dictionary<string, ItemData>(StringComparer.OrdinalIgnoreCase);
        string[] guids = AssetDatabase.FindAssets("t:ItemData");
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(path);
            if (item != null && !string.IsNullOrEmpty(item.ItemID) && !map.ContainsKey(item.ItemID))
            {
                map[item.ItemID] = item;
            }
        }
        return map;
    }

    private static List<Dictionary<string, object>> ExtractItemList(Dictionary<string, object> rootObj)
    {
        List<Dictionary<string, object>> result = new List<Dictionary<string, object>>();
        string[] candidateKeys = { "items", "shopItems", "stock", "data", "rows" };

        foreach (string key in candidateKeys)
        {
            foreach (var kv in rootObj)
            {
                if (kv.Key.Equals(key, StringComparison.OrdinalIgnoreCase) && kv.Value is List<object> list)
                {
                    foreach (object elem in list)
                    {
                        if (elem is Dictionary<string, object> dict)
                            result.Add(dict);
                    }
                    return result;
                }
            }
        }

        return result;
    }

    private static string GetString(Dictionary<string, object> dict, params string[] keys)
    {
        foreach (string k in keys)
        {
            foreach (var kv in dict)
            {
                if (kv.Key.Equals(k, StringComparison.OrdinalIgnoreCase) && kv.Value != null)
                {
                    return Convert.ToString(kv.Value, CultureInfo.InvariantCulture) ?? "";
                }
            }
        }
        return "";
    }

    private static int GetInt(Dictionary<string, object> dict, int defaultValue, params string[] keys)
    {
        string raw = GetString(dict, keys);
        if (int.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out int val))
            return val;
        return defaultValue;
    }

    private static string EscapeJson(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }

    #region Lightweight Self-Contained JSON Parser

    private static class SimpleJson
    {
        public static object Parse(string json)
        {
            if (string.IsNullOrEmpty(json))
                return null;

            int index = 0;
            return ParseValue(json, ref index);
        }

        private static object ParseValue(string json, ref int index)
        {
            SkipWhitespace(json, ref index);
            if (index >= json.Length)
                return null;

            char c = json[index];
            if (c == '{') return ParseObject(json, ref index);
            if (c == '[') return ParseArray(json, ref index);
            if (c == '"') return ParseString(json, ref index);
            if (c == 't' || c == 'f') return ParseBool(json, ref index);
            if (c == 'n') return ParseNull(json, ref index);
            return ParseNumber(json, ref index);
        }

        private static Dictionary<string, object> ParseObject(string json, ref int index)
        {
            Dictionary<string, object> dict = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            index++;

            while (true)
            {
                SkipWhitespace(json, ref index);
                if (index >= json.Length) break;
                if (json[index] == '}')
                {
                    index++;
                    break;
                }

                string key = ParseString(json, ref index);
                SkipWhitespace(json, ref index);
                if (index < json.Length && json[index] == ':')
                    index++;

                object val = ParseValue(json, ref index);
                dict[key] = val;

                SkipWhitespace(json, ref index);
                if (index < json.Length && json[index] == ',')
                {
                    index++;
                    continue;
                }
                if (index < json.Length && json[index] == '}')
                {
                    index++;
                    break;
                }
            }

            return dict;
        }

        private static List<object> ParseArray(string json, ref int index)
        {
            List<object> list = new List<object>();
            index++;

            while (true)
            {
                SkipWhitespace(json, ref index);
                if (index >= json.Length) break;
                if (json[index] == ']')
                {
                    index++;
                    break;
                }

                list.Add(ParseValue(json, ref index));

                SkipWhitespace(json, ref index);
                if (index < json.Length && json[index] == ',')
                {
                    index++;
                    continue;
                }
                if (index < json.Length && json[index] == ']')
                {
                    index++;
                    break;
                }
            }

            return list;
        }

        private static string ParseString(string json, ref int index)
        {
            StringBuilder sb = new StringBuilder();
            index++;

            while (index < json.Length)
            {
                char c = json[index++];
                if (c == '"')
                    break;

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