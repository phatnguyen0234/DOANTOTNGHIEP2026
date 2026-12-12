using System.Collections.Generic;
using UnityEngine;

public class CraftingSystem : MonoBehaviour
{
    public static CraftingSystem Instance { get; private set; }

    [Header("Core References")]
    public Inventory craftingGridInventory;
    public Inventory playerInventory;
    public CraftingOutputUI outputUI;

    [Header("Master Recipe Database")]
    public List<CraftingRecipe> allRecipes = new List<CraftingRecipe>();

    private CraftingRecipe currentValidRecipe = null;
    private int maxCraftableAmount = 0;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else
        {
            Destroy(gameObject);
            return;
        }

        if (Inventory.Instance != null)
        {
            playerInventory = Inventory.Instance;
        }
    }

    private void OnEnable()
    {
        if (craftingGridInventory != null)
            craftingGridInventory.OnInventoryChanged += EvaluateGrid;
    }

    private void OnDisable()
    {
        if (craftingGridInventory != null)
            craftingGridInventory.OnInventoryChanged -= EvaluateGrid;
    }

    public void BindCraftingUI(Inventory gridInv, CraftingOutputUI outUI)
    {
        if (craftingGridInventory != null)
        {
            craftingGridInventory.OnInventoryChanged -= EvaluateGrid;
        }

        craftingGridInventory = gridInv;
        outputUI = outUI;

        if (playerInventory == null || !playerInventory.isActiveAndEnabled)
        {
            playerInventory = ResolvePlayerInventory();
        }

        if (craftingGridInventory != null)
        {
            craftingGridInventory.OnInventoryChanged += EvaluateGrid;
            EvaluateGrid();
        }
    }

    public void UnbindCraftingUI(Inventory gridInv)
    {
        if (craftingGridInventory == gridInv)
        {
            if (craftingGridInventory != null)
            {
                craftingGridInventory.OnInventoryChanged -= EvaluateGrid;
            }
            craftingGridInventory = null;
            outputUI = null;
        }
    }

    private Inventory ResolvePlayerInventory()
    {
        Inventory localInventory = PlayerNetworkAvatar.GetLocalPlayerInventory();
        if (localInventory != null && localInventory.isActiveAndEnabled)
        {
            return localInventory;
        }

        if (Inventory.Instance != null && Inventory.Instance.IsPlayerInventory)
        {
            return Inventory.Instance;
        }

        return FindFirstObjectByType<Inventory>();
    }

    private void EvaluateGrid()
    {
        currentValidRecipe = null;
        maxCraftableAmount = 0;
        int bestWildcardCount = int.MaxValue;

        foreach (var recipe in allRecipes)
        {
            if (recipe == null) continue;

            if (IsShapeMatching(recipe, out int possibleCrafts))
            {
                int wildcardCount = CountWildcardSlots(recipe);
                if (wildcardCount < bestWildcardCount)
                {
                    currentValidRecipe = recipe;
                    maxCraftableAmount = possibleCrafts;
                    bestWildcardCount = wildcardCount;

                    // Exact match (0 wildcards) cannot be beaten, exit early
                    if (bestWildcardCount == 0)
                        break;
                }
            }
        }

        if (currentValidRecipe != null)
        {
            bool isShiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            int displayAmt = isShiftHeld ? (currentValidRecipe.resultAmount * maxCraftableAmount) : currentValidRecipe.resultAmount;

            outputUI.DisplayResult(currentValidRecipe.resultItem, displayAmt);
        }
        else
        {
            outputUI.ClearResult();
        }
    }

    private int CountWildcardSlots(CraftingRecipe recipe)
    {
        if (recipe == null || recipe.requiredIngredients == null)
            return 0;

        int count = 0;
        int length = Mathf.Min(9, recipe.requiredIngredients.Length);
        for (int i = 0; i < length; i++)
        {
            if (recipe.requiredIngredients[i].HasRequirement && recipe.requiredIngredients[i].IsWildcard)
            {
                count++;
            }
        }
        return count;
    }

    private bool IsShapeMatching(CraftingRecipe recipe, out int possibleCrafts)
    {
        possibleCrafts = 0;
        if (recipe == null || recipe.requiredIngredients == null || craftingGridInventory == null)
            return false;

        GetRecipeBounds(recipe, out int rMinX, out int rMaxX, out int rMinY, out int rMaxY);
        GetGridBounds(out int gMinX, out int gMaxX, out int gMinY, out int gMaxY);

        if (gMinX > gMaxX || rMinX > rMaxX) return false;

        int rWidth = rMaxX - rMinX + 1;
        int rHeight = rMaxY - rMinY + 1;
        int gWidth = gMaxX - gMinX + 1;
        int gHeight = gMaxY - gMinY + 1;

        if (rWidth != gWidth || rHeight != gHeight) return false;

        possibleCrafts = int.MaxValue;
        bool hasAnyIngredient = false;

        for (int y = 0; y < rHeight; y++)
        {
            for (int x = 0; x < rWidth; x++)
            {
                int rIndex = (rMinY + y) * 3 + (rMinX + x);
                int gIndex = (gMinY + y) * 3 + (gMinX + x);

                if (rIndex >= recipe.requiredIngredients.Length) return false;

                CraftingIngredient required = recipe.requiredIngredients[rIndex];
                InventorySlot gridSlot = craftingGridInventory.GetSlot(gIndex);
                if (gridSlot == null) return false;

                if (!required.HasRequirement)
                {
                    if (!gridSlot.IsEmpty()) return false;
                }
                else
                {
                    if (gridSlot.IsEmpty() || !required.Matches(gridSlot.ItemData))
                        return false;

                    if (gridSlot.Amount < required.amount)
                        return false;

                    int craftsForThisSlot = gridSlot.Amount / required.amount;
                    if (craftsForThisSlot < possibleCrafts)
                    {
                        possibleCrafts = craftsForThisSlot;
                    }

                    hasAnyIngredient = true;
                }
            }
        }

        return hasAnyIngredient && possibleCrafts > 0;
    }

    private void GetRecipeBounds(CraftingRecipe recipe, out int minX, out int maxX, out int minY, out int maxY)
    {
        minX = 3; maxX = -1; minY = 3; maxY = -1;

        if (recipe == null || recipe.requiredIngredients == null) return;

        int length = Mathf.Min(9, recipe.requiredIngredients.Length);

        for (int i = 0; i < length; i++)
        {
            if (recipe.requiredIngredients[i].HasRequirement)
            {
                int x = i % 3;
                int y = i / 3;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
        }
    }

    private void GetGridBounds(out int minX, out int maxX, out int minY, out int maxY)
    {
        minX = 3; maxX = -1; minY = 3; maxY = -1;
        if (craftingGridInventory == null) return;

        for (int i = 0; i < 9; i++)
        {
            if (!craftingGridInventory.IsValidIndex(i)) continue;
            InventorySlot slot = craftingGridInventory.GetSlot(i);
            if (slot != null && !slot.IsEmpty())
            {
                int x = i % 3;
                int y = i / 3;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
        }
    }

    public void ExecuteCrafting(bool craftAll)
    {
        CraftingRecipe recipe = currentValidRecipe;
        if (recipe == null || recipe.requiredIngredients == null || recipe.resultItem == null || craftingGridInventory == null) return;

        playerInventory = ResolvePlayerInventory();
        if (playerInventory == null) return;


        GetRecipeBounds(recipe, out int rMinX, out int rMaxX, out int rMinY, out int rMaxY);

        GetGridBounds(out int gMinX, out int gMaxX, out int gMinY, out int gMaxY);
        if (rMinX > rMaxX || gMinX > gMaxX) return;

        int rWidth = rMaxX - rMinX + 1;
        int rHeight = rMaxY - rMinY + 1;

        for (int y = 0; y < rHeight; y++)
        {
            for (int x = 0; x < rWidth; x++)
            {
                int rIndex = (rMinY + y) * 3 + (rMinX + x);
                int gIndex = (gMinY + y) * 3 + (gMinX + x);
                if (rIndex >= recipe.requiredIngredients.Length ||
                    !craftingGridInventory.IsValidIndex(gIndex) ||
                    craftingGridInventory.GetSlot(gIndex) == null)
                {
                    return;
                }
            }
        }

        int craftsToPerform = craftAll ? maxCraftableAmount : 1;
        int totalYield = recipe.resultAmount * craftsToPerform;

        if (!playerInventory.CanAddItem(recipe.resultItem, totalYield))
        {
            Debug.LogWarning("Player inventory is full! Cannot craft.");
            return;
        }

        // 1. Give result to player
        playerInventory.TryAddItem(recipe.resultItem, totalYield);
        for (int i = 0; i < craftsToPerform; i++)
        {
            ActManager.instance.Action(QuestType.Craft, recipe.resultItem.ItemID);
        }

        // 2. Consume ingredients based on their mapped positions
        for (int y = 0; y < rHeight; y++)
        {
            for (int x = 0; x < rWidth; x++)
            {
                int rIndex = (rMinY + y) * 3 + (rMinX + x);
                int gIndex = (gMinY + y) * 3 + (gMinX + x);

                CraftingIngredient required = recipe.requiredIngredients[rIndex];
                if (required.HasRequirement)
                {
                    int amountToRemove = required.amount * craftsToPerform;
                    craftingGridInventory.RemoveItemFromSlot(gIndex, amountToRemove);
                }
            }
        }
    }
}