using UnityEngine;
using UnityEngine.EventSystems;

public class RecipeScrollUsage : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private HotbarController hotbarController;
    [SerializeField] private Inventory playerInventory;

    private void Awake()
    {
        if (hotbarController == null) hotbarController = FindAnyObjectByType<HotbarController>();
        if (playerInventory == null) playerInventory = Inventory.Instance;
    }

    private void Update()
    {
        // [MP-HOOK] Only use the held scroll when gameplay input is eligible.
        if (!GameplayInputGate.CanRead) return;

        // On Right Click
        if (Input.GetMouseButtonDown(1))
        {
            // Ignore UI clicks
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;

            TryUseScroll();
        }
    }

    private void TryUseScroll()
    {
        if(hotbarController == null) hotbarController = FindAnyObjectByType<HotbarController>();
        if (playerInventory == null) playerInventory = Inventory.Instance;
        if (hotbarController == null || playerInventory == null) return;

        InventorySlot activeSlot = hotbarController.SelectedSlot;
        if (activeSlot == null || activeSlot.IsEmpty() || activeSlot.ItemData == null) return;

        if (activeSlot.ItemData is RecipeScrollItemData scrollData)
        {
            CraftingRecipe recipe = scrollData.recipeToUnlock;

            if (recipe == null) return;

            if (PlayerRecipeManager.Instance.unlockedRecipes.Contains(recipe))
            {
                Debug.Log($"<color=yellow>You already know the recipe for {recipe.resultItem.ItemName}!</color>");
                return;
            }

            PlayerRecipeManager.Instance.UnlockRecipe(recipe);

            // Trừ đúng cuộn giấy trong ô đang cầm
            hotbarController.ConsumeSelected(1);

            Debug.Log($"<color=cyan>Successfully read scroll and learned: {recipe.resultItem.ItemName}</color>");
        }
    }
}