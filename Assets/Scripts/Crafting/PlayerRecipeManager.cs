using System.Collections.Generic;
using UnityEngine;

public class PlayerRecipeManager : MonoBehaviour
{
    public static PlayerRecipeManager Instance { get; private set; }

    [Header("Debug / Testing Tools")]
    [Tooltip("Enable this to automatically unlock all recipes when playing. Only works in Unity Editor!")]
    public bool debugUnlockAll = false;

    [Header("Discovery System")]
    [Tooltip("List of ItemIDs the player has discovered at least once.")]
    public List<string> discoveredItemIDs = new List<string>();

    [Header("Runtime Unlocked Recipes")]
    [Tooltip("The actual list of recipes the player has unlocked.")]
    public List<CraftingRecipe> unlockedRecipes = new List<CraftingRecipe>();

    public event System.Action OnRecipeUnlocked;
    public event System.Action<CraftingRecipe> OnShowUnlockNotification;

    [Header("Notification System")]
    public List<CraftingRecipe> unseenRecipes = new List<CraftingRecipe>();
    public event System.Action OnUnseenRecipesChanged;

    public int GetUnseenCount(RecipeCategory category)
    {
        if (category == RecipeCategory.All)
        {
            return 0; // Disable badge for "All" tab
        }

        int count = 0;
        foreach (var r in unseenRecipes)
        {
            if (r.category == category) count++;
        }
        return count;
    }

    public void MarkCategoryAsSeen(RecipeCategory category)
    {
        // Do NOT clear unseen recipes when viewing the "All" tab,
        // so category badges remain visible until the player inspects each specific category.
        if (category == RecipeCategory.All)
        {
            return;
        }

        bool isChanged = false;
        for (int i = unseenRecipes.Count - 1; i >= 0; i--)
        {
            if (unseenRecipes[i].category == category)
            {
                unseenRecipes.RemoveAt(i);
                isChanged = true;
            }
        }

        if (isChanged) OnUnseenRecipesChanged?.Invoke();
    }

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(gameObject);
    }

    private void Start()
    {
        Invoke(nameof(InitializeDefaultRecipes), 0.1f);

#if UNITY_EDITOR
        if (debugUnlockAll)
        {
            Invoke(nameof(UnlockAllFromMasterDatabase), 0.15f);
        }
#endif
    }

    private void InitializeDefaultRecipes()
    {
        if (CraftingSystem.Instance == null) return;

        foreach (var recipe in CraftingSystem.Instance.allRecipes)
        {
            if (recipe != null && recipe.unlockType == RecipeUnlockType.DefaultUnlocked && !unlockedRecipes.Contains(recipe))
            {
                unlockedRecipes.Add(recipe);
            }
        }
        OnRecipeUnlocked?.Invoke();
    }

    public void DiscoverItem(ItemData item)
    {
        if (item == null || string.IsNullOrEmpty(item.ItemID)) return;

        if (!discoveredItemIDs.Contains(item.ItemID))
        {
            discoveredItemIDs.Add(item.ItemID);
            CheckForAutoUnlocks();
        }
    }

    private void CheckForAutoUnlocks(bool restoring = false)
    {
        if (CraftingSystem.Instance == null) return;

        foreach (var recipe in CraftingSystem.Instance.allRecipes)
        {
            if (recipe != null && recipe.unlockType == RecipeUnlockType.AutoByIngredients && !unlockedRecipes.Contains(recipe))
            {
                bool hasDiscoveredAll = true;

                foreach (var ingredient in recipe.requiredIngredients)
                {
                    if (!ingredient.HasRequirement)
                        continue;

                    if (ingredient.IsWildcard)
                    {
                        bool discoveredAnyInGroup = false;
                        var groupItems = ingredient.ingredientGroup.items;
                        for (int i = 0; i < groupItems.Count; i++)
                        {
                            ItemData groupItem = groupItems[i];
                            if (groupItem != null &&
                                !string.IsNullOrEmpty(groupItem.ItemID) &&
                                discoveredItemIDs.Contains(groupItem.ItemID))
                            {
                                discoveredAnyInGroup = true;
                                break;
                            }
                        }

                        if (!discoveredAnyInGroup)
                        {
                            hasDiscoveredAll = false;
                            break;
                        }
                    }
                    else if (ingredient.item != null)
                    {
                        if (!discoveredItemIDs.Contains(ingredient.item.ItemID))
                        {
                            hasDiscoveredAll = false;
                            break;
                        }
                    }
                }

                if (hasDiscoveredAll)
                {
                    if (restoring)
                        unlockedRecipes.Add(recipe);
                    else
                        UnlockRecipe(recipe);
                }
            }
        }
    }

    public RecipeProgressData CaptureProgress()
    {
        return new RecipeProgressData
        {
            discoveredItemIDs = new List<string>(discoveredItemIDs),
            unlockedRecipeKeys = CaptureRecipeKeys(unlockedRecipes),
            unseenRecipeKeys = CaptureRecipeKeys(unseenRecipes)
        };
    }

    public void RestoreProgress(RecipeProgressData progress, InventoryData legacyInventory)
    {
        if (progress != null)
        {
            discoveredItemIDs.Clear();
            if (progress.discoveredItemIDs != null)
                discoveredItemIDs.AddRange(progress.discoveredItemIDs);

            var knownKeys = new HashSet<string>(progress.unlockedRecipeKeys ?? new List<string>());
            var unseenKeys = new HashSet<string>(progress.unseenRecipeKeys ?? new List<string>());
            unlockedRecipes.Clear();
            unseenRecipes.Clear();
            if (CraftingSystem.Instance != null)
            {
                foreach (var recipe in CraftingSystem.Instance.allRecipes)
                {
                    string key = GetRecipeKey(recipe);
                    if (key == null || !knownKeys.Contains(key) || unlockedRecipes.Contains(recipe)) continue;
                    unlockedRecipes.Add(recipe);
                    if (unseenKeys.Contains(key)) unseenRecipes.Add(recipe);
                }
            }
        }
        else if (legacyInventory?.slots != null)
        {
            // Older saves recorded only the items still in the inventory.
            foreach (var slot in legacyInventory.slots)
            {
                if (slot != null && slot.amount > 0 && !string.IsNullOrEmpty(slot.itemId) &&
                    !discoveredItemIDs.Contains(slot.itemId))
                {
                    discoveredItemIDs.Add(slot.itemId);
                }
            }
            CheckForAutoUnlocks(restoring: true);
        }

        InitializeDefaultRecipes();
        OnUnseenRecipesChanged?.Invoke();
    }

    private static List<string> CaptureRecipeKeys(List<CraftingRecipe> recipes)
    {
        var keys = new List<string>();
        foreach (var recipe in recipes)
        {
            string key = GetRecipeKey(recipe);
            if (key != null) keys.Add(key);
        }
        return keys;
    }

    private static string GetRecipeKey(CraftingRecipe recipe)
    {
        // Some distinct recipes craft the same item.
        return recipe != null && recipe.resultItem != null
            ? recipe.resultItem.ItemID + "/" + recipe.name
            : null;
    }

    public void UnlockRecipe(CraftingRecipe newRecipe, bool showPopup = true)
    {
        if (newRecipe != null && newRecipe.resultItem != null && !unlockedRecipes.Contains(newRecipe))
        {
            unlockedRecipes.Add(newRecipe);
            unseenRecipes.Add(newRecipe);

            Debug.Log($"<color=green>Unlocked new recipe: {newRecipe.resultItem.ItemName}</color>");
            OnRecipeUnlocked?.Invoke();
            if (showPopup)
            {
                OnShowUnlockNotification?.Invoke(newRecipe);
            }

            OnUnseenRecipesChanged?.Invoke();
            if (ActManager.instance != null)
            {
                ActManager.instance.Action(QuestType.UnlockRecipe, newRecipe.resultItem.ItemID);
            }
        }
    }

    public void UnlockAllFromMasterDatabase()
    {
        if (CraftingSystem.Instance != null && CraftingSystem.Instance.allRecipes != null)
        {
            unlockedRecipes.Clear();
            foreach (var recipe in CraftingSystem.Instance.allRecipes)
            {
                if (recipe != null)
                {
                    unlockedRecipes.Add(recipe);
                }
            }

            Debug.Log($"<color=orange>[Debug Mode] Auto-unlocked all {unlockedRecipes.Count} recipes for testing!</color>");
            OnRecipeUnlocked?.Invoke();
        }
    }
}
