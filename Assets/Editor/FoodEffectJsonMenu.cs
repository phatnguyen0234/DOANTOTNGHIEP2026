
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class FoodEffectJsonMenu
{
    private const string MainScene = "Assets/Scenes/Main.unity";

    [MenuItem("Tools/Food Effects/Import JSON to New Database")]
    private static void Import()
    {
        try
        {
            string source = EditorUtility.OpenFilePanel("Import Food Effects", "", "json");
            if (string.IsNullOrEmpty(source)) return;
            FoodEffectEntry[] entries = Parse(File.ReadAllText(source), ReadCatalog());

            string path = EditorUtility.SaveFilePanelInProject("Create Food Effect Database", "FoodEffects", "asset",
                "Choose a new asset under Assets.");
            if (string.IsNullOrEmpty(path)) return;
            if (AssetDatabase.AssetPathToGUID(path, AssetPathToGUIDOptions.OnlyExistingAssets).Length != 0 ||
                File.Exists(path) || File.Exists(path + ".meta") || Directory.Exists(path))
                throw new IOException("Choose a new asset path. An asset or metadata already exists there.");

            var database = ScriptableObject.CreateInstance<FoodEffectDatabase>();
            try
            {
                database.SetImportedEntries(entries);
                AssetDatabase.CreateAsset(database, path);
                if (AssetDatabase.GetAssetPath(database) != path)
                    throw new IOException("Unity could not create the database asset.");
                AssetDatabase.SaveAssetIfDirty(database);
            }
            catch
            {
                if (AssetDatabase.GetAssetPath(database) == path)
                    AssetDatabase.DeleteAsset(path);
                else
                    UnityEngine.Object.DestroyImmediate(database);
                throw;
            }
            Selection.activeObject = database;
            Debug.Log($"[Food Effects] Created {path} with {entries.Length} foods ({entries.Count(entry => entry.IsConfigured)} configured).");
        }
        catch (Exception exception)
        {
            EditorUtility.DisplayDialog("Food Effects Import Failed", exception.Message, "OK");
        }
    }

    public static SortedDictionary<string, ItemData> ReadCatalog()
    {
        var scene = EditorSceneManager.OpenPreviewScene(MainScene);
        try
        {
            var roots = scene.GetRootGameObjects();
            ItemDatabase itemRegistry = roots
                .SelectMany(root => root.GetComponentsInChildren<ItemDatabase>(true)).Single();

            var items = new Dictionary<string, ItemData>(StringComparer.Ordinal);
            var foods = new SortedDictionary<string, ItemData>(StringComparer.Ordinal);
            var records = new SerializedObject(itemRegistry).FindProperty("itemDatabase");
            for (int i = 0; i < records.arraySize; i++)
            {
                var item = records.GetArrayElementAtIndex(i).objectReferenceValue as ItemData;
                if (item == null) continue;
                bool isFood = FoodEffectDatabase.IsFood(item);
                if (string.IsNullOrWhiteSpace(item.ItemID))
                {
                    if (isFood) throw new InvalidDataException($"Food is missing its ItemID at {AssetDatabase.GetAssetPath(item)}.");
                    continue;
                }
                if (items.TryGetValue(item.ItemID, out ItemData previous) && previous != item &&
                    (FoodEffectDatabase.IsFood(previous) || isFood))
                    throw new InvalidDataException($"ItemDatabase has conflicting assets with food ID '{item.ItemID}'.");
                if (!items.ContainsKey(item.ItemID)) items.Add(item.ItemID, item);
                if (isFood) foods[item.ItemID] = item;
            }

            int recipes = 0;
            var matched = new HashSet<string>(StringComparer.Ordinal);
            var mismatches = new List<string>();
            var recipeRecords = roots.SelectMany(root => root.GetComponentsInChildren<CraftingSystem>(true))
                .SelectMany(crafting => crafting.allRecipes ?? Enumerable.Empty<CraftingRecipe>());
            foreach (CraftingRecipe recipe in recipeRecords)
            {
                if (recipe == null || recipe.category != RecipeCategory.Consumable) continue;
                recipes++;
                ItemData output = recipe.resultItem;
                if (output != null && output.ItemID != null && foods.TryGetValue(output.ItemID, out ItemData food) &&
                    output == food)
                {
                    matched.Add(food.ItemID);
                    continue;
                }
                mismatches.Add($"{AssetDatabase.GetAssetPath(recipe)} => {(output != null ? output.ItemID : "<missing output>")}");
            }

            Debug.Log($"[Food Effects] {foods.Count} registered foods. {recipes} Consumable recipes, {matched.Count} unique food outputs, " +
                $"{foods.Count - matched.Count} foods without a Consumable recipe, {mismatches.Count} mismatches.");
            if (mismatches.Count > 0)
                Debug.LogWarning("[Food Effects] Consumable recipe outputs outside the food catalog or referencing a different ItemData:\n" +
                    string.Join("\n", mismatches));
            return foods;
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    public static FoodEffectEntry[] Parse(string json, SortedDictionary<string, ItemData> catalog)
    {
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 });
        JsonElement root = document.RootElement;
        RequireKeys(root, "root", "schemaVersion", "foods");
        JsonElement version = root.GetProperty("schemaVersion");
        if (version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int number) || number != 1)
            throw new InvalidDataException("schemaVersion must be the integer 1.");
        JsonElement list = root.GetProperty("foods");
        if (list.ValueKind != JsonValueKind.Array) throw new InvalidDataException("foods must be an array.");

        var supplied = new Dictionary<string, FoodEffectEntry>(StringComparer.Ordinal);
        int index = 0;
        foreach (JsonElement entry in list.EnumerateArray())
        {
            string path = $"foods[{index++}]";
            RequireKeys(entry, path, "itemId", "durationSeconds", "instant", "flat", "percent");
            JsonElement itemId = entry.GetProperty("itemId");
            if (itemId.ValueKind != JsonValueKind.String)
                throw new InvalidDataException($"{path}.itemId must be a string.");
            string id = itemId.GetString();
            if (!catalog.TryGetValue(id, out ItemData item)) throw new InvalidDataException($"Unknown food ID '{id}'.");
            if (supplied.ContainsKey(id)) throw new InvalidDataException($"Duplicate food ID '{id}'.");

            var effect = new FoodEffectEntry(item)
            {
                durationSeconds = ReadMagnitude(entry.GetProperty("durationSeconds"), $"{path}.durationSeconds"),
                instant = ReadFields<FoodInstantEffects>(entry.GetProperty("instant"), $"{path}.instant"),
                flat = ReadFields<FoodFlatEffects>(entry.GetProperty("flat"), $"{path}.flat"),
                percent = ReadFields<FoodPercentEffects>(entry.GetProperty("percent"), $"{path}.percent")
            };
            if (!effect.IsValid) throw new InvalidDataException($"Food '{id}' needs a positive durationSeconds for timed effects.");
            supplied.Add(id, effect);
        }

        return catalog.Select(pair => supplied.TryGetValue(pair.Key, out FoodEffectEntry effect)
            ? effect : new FoodEffectEntry(pair.Value)).ToArray();
    }

    private static void RequireKeys(JsonElement obj, string path, params string[] keys)
    {
        if (obj.ValueKind != JsonValueKind.Object) throw new InvalidDataException($"{path} must be an object.");
        var remaining = new HashSet<string>(keys, StringComparer.Ordinal);
        foreach (JsonProperty property in obj.EnumerateObject())
            if (!remaining.Remove(property.Name))
                throw new InvalidDataException($"Unknown or duplicate key '{path}.{property.Name}'.");
        if (remaining.Count > 0)
            throw new InvalidDataException($"Missing keys at {path}: {string.Join(", ", remaining)}.");
    }

    private static T ReadFields<T>(JsonElement obj, string path) where T : struct
    {
        if (obj.ValueKind != JsonValueKind.Object) throw new InvalidDataException($"{path} must be an object.");
        var fields = EffectFields<T>().ToDictionary(field => field.Name, StringComparer.Ordinal);
        object value = default(T);
        foreach (JsonProperty property in obj.EnumerateObject())
        {
            if (!fields.Remove(property.Name, out FieldInfo field))
                throw new InvalidDataException($"Unknown or duplicate effect '{path}.{property.Name}'.");
            field.SetValue(value, ReadMagnitude(property.Value, $"{path}.{property.Name}"));
        }
        return (T)value;
    }

    private static FieldInfo[] EffectFields<T>() => typeof(T).GetFields(BindingFlags.Public | BindingFlags.Instance);

    private static float ReadMagnitude(JsonElement token, string path)
    {
        if (token.ValueKind != JsonValueKind.Number)
            throw new InvalidDataException($"{path} must be a number.");
        if (token.TryGetSingle(out float value) && value >= 0f && !float.IsInfinity(value))
        {
            if (value != 0f) return value;
            string text = token.GetRawText();
            int exponent = text.IndexOfAny(new[] { 'e', 'E' });
            string mantissa = exponent >= 0 ? text.Substring(0, exponent) : text;
            if (!mantissa.Any(digit => digit >= '1' && digit <= '9')) return 0f;
        }
        throw new InvalidDataException($"{path} must be finite, nonnegative, and representable as a float.");
    }
}
