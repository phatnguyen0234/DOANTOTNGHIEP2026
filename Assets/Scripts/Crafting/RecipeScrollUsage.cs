using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;

public class RecipeScrollUsage : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private HotbarController hotbarController;
    [SerializeField] private Inventory playerInventory;

    private PlayerNetworkAvatar avatar;

    private void Awake()
    {
        avatar = GetComponentInParent<PlayerNetworkAvatar>();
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
        Inventory inventory;
        HotbarController hotbar;
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
        {
            // [MP-HOOK] The player prefab also runs this component on remote replicas.
            if (avatar == null || avatar != PlayerNetworkAvatar.LocalInstance) return;
            var bridge = avatar.InventoryNetworkBridge;
            if (bridge == null || !bridge.IsLocalInventoryBound) return;

            inventory = bridge.LocalInventory;
            hotbar = bridge.HotbarController;
        }
        else
        {
            inventory = playerInventory != null ? playerInventory : Inventory.Instance;
            hotbar = hotbarController != null ? hotbarController : FindFirstObjectByType<HotbarController>();
        }

        var recipes = PlayerRecipeManager.Instance;
        if (recipes == null || inventory == null || !inventory.IsPlayerInventory || !inventory.isActiveAndEnabled ||
            hotbar == null || !hotbar.isActiveAndEnabled) return;

        int slotIndex = hotbar.SelectedSlotIndex;
        InventorySlot activeSlot = inventory.GetSlot(slotIndex);
        if (activeSlot == null || activeSlot.IsEmpty() || activeSlot.ItemData is not RecipeScrollItemData scroll) return;

        CraftingRecipe recipe = scroll.recipeToUnlock;
        if (recipe == null || recipe.resultItem == null) return;

        if (recipes.unlockedRecipes.Contains(recipe))
        {
            Debug.Log($"<color=yellow>You already know the recipe for {recipe.resultItem.ItemName}!</color>");
            return;
        }

        if (inventory.RemoveItemFromSlot(slotIndex, 1) != 1) return;

        recipes.UnlockRecipe(recipe);
        Debug.Log($"<color=cyan>Successfully read scroll and learned: {recipe.resultItem.ItemName}</color>");
    }
}
