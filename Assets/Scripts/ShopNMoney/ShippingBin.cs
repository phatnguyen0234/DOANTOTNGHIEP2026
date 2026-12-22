using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;

public class ShippingBin : MonoBehaviour, IInteractable
{
    private Dictionary<ItemData, int> pendingShipments = new Dictionary<ItemData, int>();

    // [MP-HOOK] Cached network bridge for multiplayer shared shipping bin sync
    private ShippingBinNetworkBridge _networkBridge;

    public string InteractionPrompt => "Ship Item";

    public bool CanInteract(GameObject interactor)
    {
        return true;
    }

    private void Awake()
    {
        ResolveNetworkBridge();
    }

    private void ResolveNetworkBridge()
    {
        if (_networkBridge == null)
        {
            _networkBridge = GetComponent<ShippingBinNetworkBridge>() ?? FindFirstObjectByType<ShippingBinNetworkBridge>();
        }
    }

    public void Interact(GameObject interactor)
    {
        // [MP-HOOK] Prefer systems attached to the interactor, then resolve the local scene systems.
        bool isNetworked = Unity.Netcode.NetworkManager.Singleton != null &&
            Unity.Netcode.NetworkManager.Singleton.IsListening;
        PlayerNetworkAvatar localAvatar = isNetworked ? PlayerNetworkAvatar.LocalInstance : null;
        Inventory playerInv = interactor != null ? interactor.GetComponent<Inventory>() : null;
        if (playerInv == null && isNetworked)
        {
            playerInv = PlayerNetworkAvatar.GetLocalPlayerInventory();
        }
        if (playerInv == null)
        {
            playerInv = Inventory.Instance;
        }

        HotbarController hotbar = interactor != null ? interactor.GetComponent<HotbarController>() : null;
        if (hotbar == null && localAvatar != null)
        {
            hotbar = localAvatar.HotbarController;
        }
        if (hotbar == null)
        {
            hotbar = FindFirstObjectByType<HotbarController>();
        }

        if (playerInv == null || hotbar == null)
        {
            Debug.LogError("Missing core systems (Inventory or Hotbar).");
            return;
        }

        if (isNetworked)
        {
            ResolveNetworkBridge();
            if (_networkBridge == null || !_networkBridge.IsSpawned)
            {
                Debug.LogError("[ShippingBin] Network session is active, but ShippingBinNetworkBridge is not spawned.");
                return;
            }
        }

        InventorySlot activeSlot = hotbar.SelectedSlot;

        // 2. Check if player is holding something
        if (activeSlot != null && !activeSlot.IsEmpty() && activeSlot.ItemData != null)
        {
            ItemData heldItem = activeSlot.ItemData;

            if (heldItem.CanSell)
            {
                bool shipWholeStack = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                int amountToShip = shipWholeStack ? activeSlot.Amount : 1;
                if (amountToShip <= 0) return;

                // [MP-HOOK] In multiplayer, validate & deduct from the server-authoritative inventory slot before recording.
                if (isNetworked && _networkBridge != null && _networkBridge.IsSpawned)
                {
                    _networkBridge.RequestDepositFromSlot(hotbar.SelectedSlotIndex, heldItem.ItemID, amountToShip);
                    return;
                }

                // Singleplayer / offline fallback: deduct from the exact selected slot.
                int consumed = hotbar.ConsumeSelected(amountToShip);
                if (consumed > 0)
                {
                    ShippingLedger.Add(heldItem.ItemID, consumed);
                    if (pendingShipments.ContainsKey(heldItem))
                        pendingShipments[heldItem] += consumed;
                    else
                        pendingShipments.Add(heldItem, consumed);

                    Debug.Log($"Tossed {consumed}x {heldItem.ItemName} into the Shipping Bin.");

                    if (ActManager.instance != null)
                    {
                        ActManager.instance.Action(QuestType.ShipItem);
                    }

                    // [SFX-HOOK] Play bin deposit sound after item is successfully deposited.
                    SFXManager.Instance?.PlayWorldNetworked(SFXId.BinDeposit, transform.position);
                }
            }
            else
            {
                Debug.LogWarning("This item cannot be shipped!");
                // [SFX-HOOK] Play error sound when trying to ship non-sellable item.
                SFXManager.Instance?.PlayError();
            }
        }
        else
        {
            Debug.Log("Your hands are empty. (Future feature: Open Shipping Summary UI here)");
        }
    }

    private void Update()
    {
        // [MP-HOOK] Gate the local shipping shortcut.
        if (GameplayInputGate.CanRead && Input.GetKeyDown(KeyCode.P))
        {
            bool isNetworked = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
            if (isNetworked)
            {
                ResolveNetworkBridge();
                if (_networkBridge != null && _networkBridge.IsSpawned)
                {
                    _networkBridge.RequestProcessEndOfDayShipments();
                }
                else
                {
                    Debug.LogError("[ShippingBin] Cannot sell shipments because the network bridge is not spawned.");
                }
                return;
            }

            PlayerMoney money = PlayerMoney.Instance != null ? PlayerMoney.Instance : FindFirstObjectByType<PlayerMoney>();
            if (money != null) ProcessEndOfDayShipping(money);
        }
    }

    public void ProcessEndOfDayShipping(PlayerMoney playerMoney)
    {
        // [MP-HOOK] In multiplayer, only the server processes end-of-day shipping for ALL clients
        if (Unity.Netcode.NetworkManager.Singleton != null && Unity.Netcode.NetworkManager.Singleton.IsListening)
        {
            ResolveNetworkBridge();
            if (_networkBridge != null && _networkBridge.IsSpawned)
            {
                _networkBridge.RequestProcessEndOfDayShipments();
            }
            return;
        }

        // Singleplayer / offline fallback
        if (pendingShipments.Count == 0) return;

        int dailyTotal = 0;
        Debug.Log("--- END OF DAY SHIPPING SUMMARY ---");

        float sellMultiplier = CharacterStats.Instance != null
            ? Mathf.Max(0.5f, CharacterStats.Instance.GetValue(StatType.SellPriceMultiplier))
            : 1f;

        foreach (var shipment in pendingShipments)
        {
            ItemData item = shipment.Key;
            int amount = shipment.Value;
            int revenue = Mathf.RoundToInt(item.SellPrice * amount * sellMultiplier);

            dailyTotal += revenue;
            Debug.Log($"- Sold {amount}x {item.ItemName}: +{revenue}G");
        }

        playerMoney.AddMoney(dailyTotal);
        // [SFX-HOOK] Play coin payout sound in solo mode when gold is awarded.
        if (dailyTotal > 0)
        {
            SFXManager.Instance?.PlayLocal(SFXId.CoinPayout);
        }
        Debug.Log($"TOTAL DAILY INCOME: {dailyTotal}G");
        pendingShipments.Clear();
        ShippingLedger.Clear();
    }
}