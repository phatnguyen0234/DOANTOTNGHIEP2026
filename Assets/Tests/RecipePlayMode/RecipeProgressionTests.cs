#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public class RecipeProgressionTests
{
    private const string PopupPath = "Assets/Prefabs/COT TRUYEN/RecipeNotification.prefab";
    private const string PopupHeading = "Unlocked New Recipes";
    private const BindingFlags MemberFlags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

    private readonly List<Object> objects = new List<Object>();
    private Component manager;
    private IList catalog;
    private IList book;
    private Component popup;
    private CanvasGroup panel;
    private Transform icons;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        manager = AddComponent("PlayerRecipeManager");
        book = (IList)GetField(manager, "unlockedRecipes");
        catalog = (IList)GetField(AddComponent("CraftingSystem"), "allRecipes");

        CreatePopup(PopupPath);
        yield return null;
    }

    private void CreatePopup(string path)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        Assert.That(prefab, Is.Not.Null);
        popup = Track(Object.Instantiate(prefab)).GetComponent(GameType("RecipeUnlockPopupUI"));
        panel = (CanvasGroup)GetField(popup, "popupCanvasGroup");
        icons = (Transform)GetField(popup, "iconGridContainer");
        SetField(popup, "fadeSpeed", 20f);
        SetField(popup, "displayDuration", 0.35f);
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        foreach (Object item in objects)
        {
            if (item != null) Object.Destroy(item);
        }
        objects.Clear();
        yield return null;
    }

    [UnityTest]
    public IEnumerator DiscoveryBatchesAlternativeIngredientsAndQueuesTheNextUnlock()
    {
        var wood = MakeItem("Wood");
        var stone = MakeItem("Stone");
        var copper = MakeItem("Copper");
        var clay = MakeItem("Clay");
        var group = Track(ScriptableObject.CreateInstance(GameType("IngredientGroup")));
        var alternatives = (IList)GetField(group, "items");
        alternatives.Add(stone);
        alternatives.Add(copper);

        var defaults = MakeRecipe("Default Recipe", "DefaultUnlocked");
        var alreadyKnown = MakeRecipe("Restored Recipe", "AutoByIngredients", Ingredient(wood));
        book.Add(alreadyKnown);
        var firstRecipe = MakeRecipe("First Recipe", "AutoByIngredients", Ingredient(wood), Ingredient(group: group));
        var secondRecipe = MakeRecipe("Second Recipe", "AutoByIngredients", Ingredient(group: group));
        var queuedRecipe = MakeRecipe("Queued Recipe", "AutoByIngredients", Ingredient(clay));

        Call(manager, "InitializeDefaultRecipes");
        Call(manager, "DiscoverItem", wood);
        Assert.That(book, Is.EquivalentTo(new[] { alreadyKnown, defaults }));
        Assert.That(panel.alpha, Is.Zero);

        Call(manager, "DiscoverItem", copper);
        Call(manager, "DiscoverItem", copper);
        yield return WaitFor(() => panel.alpha == 1f, "first notification batch");
        AssertHeadingAndIcons(firstRecipe, secondRecipe);
        Assert.That(book.Count, Is.EqualTo(4));

        Call(manager, "DiscoverItem", clay);
        Call(manager, "DiscoverItem", stone);
        yield return WaitFor(() => panel.alpha == 1f && icons.childCount == 1 &&
            IconSprite(icons.GetChild(0)) == RecipeSprite(queuedRecipe), "queued notification");
        AssertHeadingAndIcons(queuedRecipe);
        Assert.That(book.Count, Is.EqualTo(5));
        yield return WaitFor(() => panel.alpha == 0f, "panel fade out");
        yield return new WaitForSeconds(0.2f);
        Assert.That(panel.alpha, Is.Zero);
    }

    [UnityTest]
    public IEnumerator SelectedScrollIsConsumedOnceAndKnownScrollStaysInItsSlot()
    {
        var recipe = MakeRecipe("Scroll Recipe", "ManualViaScroll");
        var scroll = MakeItem("Recipe Scroll", "RecipeScrollItemData");
        SetField(scroll, "recipeToUnlock", recipe);

        var inventory = AddComponent("Inventory");
        var hotbar = AddComponent("HotbarController");
        Call(hotbar, "SetInventoryReference", inventory);
        var usage = AddComponent("RecipeScrollUsage");
        SetField(usage, "playerInventory", inventory);
        SetField(usage, "hotbarController", hotbar);
        yield return null;

        object otherSlot = Call(inventory, "GetSlot", 0);
        object selectedSlot = Call(inventory, "GetSlot", 1);
        Call(otherSlot, "SetItem", scroll, 2);
        Call(selectedSlot, "SetItem", scroll, 2);
        Call(hotbar, "SelectSlot", 1);
        Call(usage, "TryUseScroll");
        Call(usage, "TryUseScroll");

        Assert.That(Amount(selectedSlot), Is.EqualTo(1));
        Assert.That(Amount(otherSlot), Is.EqualTo(2));
        Assert.That(book, Is.EquivalentTo(new[] { recipe }));
        yield return WaitFor(() => panel.alpha == 1f, "scroll notification");
        AssertHeadingAndIcons(recipe);
        yield return WaitFor(() => panel.alpha == 0f, "panel fade out");
        yield return new WaitForSeconds(0.2f);
        Assert.That(panel.alpha, Is.Zero);
    }

    [UnityTest]
    public IEnumerator RestoringSavedRecipeProgressDoesNotQueueUnlocks()
    {
        var wood = MakeItem("Wood");
        var stone = MakeItem("Stone");
        var autoRecipe = MakeRecipe("Wood Recipe", "AutoByIngredients", Ingredient(wood));
        var scrollRecipe = MakeRecipe("Learned Scroll Recipe", "ManualViaScroll");
        var newRecipe = MakeRecipe("Stone Recipe", "AutoByIngredients", Ingredient(stone));

        Type slotType = GameType("InventorySlotData");
        var slots = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(slotType));
        slots.Add(Activator.CreateInstance(slotType, 0, "Wood", 1));
        object legacyInventory = Activator.CreateInstance(GameType("InventoryData"), 20, slots);
        Call(manager, "RestoreProgress", null, legacyInventory);
        Assert.That(book, Is.EquivalentTo(new[] { autoRecipe }));

        Call(manager, "UnlockRecipe", scrollRecipe, false);
        object save = Activator.CreateInstance(GameType("SaveData"));
        SetField(save, "recipeProgressData", Call(manager, "CaptureProgress"));
        object loadedSave = JsonUtility.FromJson(JsonUtility.ToJson(save), save.GetType());

        book.Clear();
        ((IList)GetField(manager, "unseenRecipes")).Clear();
        ((IList)GetField(manager, "discoveredItemIDs")).Clear();
        Call(manager, "RestoreProgress", GetField(loadedSave, "recipeProgressData"), null);
        Call(manager, "DiscoverItem", wood);
        yield return new WaitForSeconds(0.25f);
        Assert.That(book, Is.EquivalentTo(new[] { autoRecipe, scrollRecipe }));
        Assert.That(panel.alpha, Is.Zero);

        Call(manager, "DiscoverItem", stone);
        Call(manager, "DiscoverItem", stone);
        yield return WaitFor(() => panel.alpha == 1f, "new discovery after restore");
        Assert.That(book, Is.EquivalentTo(new[] { autoRecipe, scrollRecipe, newRecipe }));
        AssertHeadingAndIcons(newRecipe);
    }

    [UnityTest]
    public IEnumerator OtherPopupPrefabsShowOneHeadingForSingleAndBatchedUnlocks()
    {
        string[] paths =
        {
            "Assets/Prefabs/UI/RecipeNotification.prefab",
            "Assets/Resources/Prefabs/UI/Screens/RecipeNotificationScreen.prefab"
        };
        foreach (string path in paths)
        {
            popup.gameObject.SetActive(false);
            Object.Destroy(popup.gameObject);
            CreatePopup(path);

            var single = MakeRecipe("Single Recipe", "ManualViaScroll");
            Call(manager, "UnlockRecipe", single, true);
            yield return WaitFor(() => panel.alpha == 1f, "single notification");
            AssertHeadingAndIcons(single);

            var first = MakeRecipe("First Batch Recipe", "ManualViaScroll");
            var second = MakeRecipe("Second Batch Recipe", "ManualViaScroll");
            Call(manager, "UnlockRecipe", first, true);
            Call(manager, "UnlockRecipe", second, true);
            yield return WaitFor(() => panel.alpha == 1f && icons.childCount == 2, "batched notification");
            AssertHeadingAndIcons(first, second);
        }
    }

    private ScriptableObject MakeItem(string label, string type = "ItemData")
    {
        var item = Track(ScriptableObject.CreateInstance(GameType(type)));
        GameType("ItemData").GetField("itemID", MemberFlags).SetValue(item, label);
        GameType("ItemData").GetField("itemName", MemberFlags).SetValue(item, label);
        return item;
    }

    private ScriptableObject MakeRecipe(string label, string unlockType, params object[] ingredients)
    {
        var recipe = Track(ScriptableObject.CreateInstance(GameType("CraftingRecipe")));
        var resultItem = MakeItem(label);
        SetField(resultItem, "icon", Track(Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), Vector2.zero)));
        SetField(recipe, "resultItem", resultItem);
        SetField(recipe, "unlockType", Enum.Parse(GameType("RecipeUnlockType"), unlockType));
        var requirements = Array.CreateInstance(GameType("CraftingIngredient"), ingredients.Length);
        for (int i = 0; i < ingredients.Length; i++) requirements.SetValue(ingredients[i], i);
        SetField(recipe, "requiredIngredients", requirements);
        catalog.Add(recipe);
        return recipe;
    }

    private static object Ingredient(ScriptableObject item = null, ScriptableObject group = null)
    {
        object ingredient = Activator.CreateInstance(GameType("CraftingIngredient"));
        SetField(ingredient, "amount", 1);
        SetField(ingredient, "item", item);
        SetField(ingredient, "ingredientGroup", group);
        return ingredient;
    }

    private void AssertHeadingAndIcons(params ScriptableObject[] recipes)
    {
        Canvas.ForceUpdateCanvases();
        Type textType = Type.GetType("TMPro.TMP_Text, Unity.TextMeshPro", throwOnError: true);
        Transform heading = panel.transform.Find("UnlockText");
        Assert.That(heading, Is.Not.Null);
        var headingLabel = (Behaviour)heading.GetComponent(textType);
        Assert.That(headingLabel, Is.Not.Null);
        Assert.That(headingLabel.isActiveAndEnabled, Is.True);
        Assert.That(textType.GetProperty("text").GetValue(headingLabel), Is.EqualTo(PopupHeading));
        foreach (Behaviour label in panel.GetComponentsInChildren(textType, true))
        {
            if (label != headingLabel)
            {
                Assert.That(label.isActiveAndEnabled, Is.False, label.gameObject.name);
            }
        }

        var headingRect = (RectTransform)heading;
        var panelRect = ((RectTransform)panel.transform).rect;
        Bounds headingBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(panel.transform, heading);
        Assert.That(headingBounds.min.x, Is.GreaterThanOrEqualTo(panelRect.xMin));
        Assert.That(headingBounds.max.x, Is.LessThanOrEqualTo(panelRect.xMax));
        Assert.That(headingBounds.min.y, Is.GreaterThanOrEqualTo(panelRect.yMin));
        Assert.That(headingBounds.max.y, Is.LessThanOrEqualTo(panelRect.yMax));
        Assert.That((float)textType.GetProperty("preferredWidth").GetValue(headingLabel),
            Is.LessThanOrEqualTo(headingRect.rect.width));
        Assert.That((float)textType.GetProperty("preferredHeight").GetValue(headingLabel),
            Is.LessThanOrEqualTo(headingRect.rect.height));

        Assert.That(icons.childCount, Is.EqualTo(recipes.Length));
        for (int i = 0; i < recipes.Length; i++)
        {
            Transform icon = icons.GetChild(i);
            Assert.That(IconSprite(icon), Is.SameAs(RecipeSprite(recipes[i])));
            Bounds iconBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(panel.transform, icon);
            Assert.That(iconBounds.max.y, Is.LessThan(headingBounds.min.y));
        }
    }

    private static Sprite RecipeSprite(ScriptableObject recipe) =>
        (Sprite)GetField(GetField(recipe, "resultItem"), "icon");

    private static Sprite IconSprite(Transform icon)
    {
        Type imageType = Type.GetType("UnityEngine.UI.Image, UnityEngine.UI", throwOnError: true);
        return (Sprite)imageType.GetProperty("sprite").GetValue(icon.GetComponent(imageType));
    }

    private static int Amount(object slot) => (int)slot.GetType().GetProperty("Amount").GetValue(slot);

    private static IEnumerator WaitFor(Func<bool> condition, string description)
    {
        float timeout = Time.realtimeSinceStartup + 5f;
        while (!condition() && Time.realtimeSinceStartup < timeout) yield return null;
        Assert.That(condition(), Is.True, description);
    }

    private Component AddComponent(string name) => Track(new GameObject(name)).AddComponent(GameType(name));

    private T Track<T>(T item) where T : Object
    {
        objects.Add(item);
        return item;
    }

    // Test assemblies cannot reference Unity's predefined Assembly-CSharp directly.
    private static Type GameType(string name) => Type.GetType(name + ", Assembly-CSharp", throwOnError: true);
    private static object GetField(object target, string name) => target.GetType().GetField(name, MemberFlags).GetValue(target);
    private static void SetField(object target, string name, object value) => target.GetType().GetField(name, MemberFlags).SetValue(target, value);
    private static object Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, MemberFlags).Invoke(target, args);
}
#endif
