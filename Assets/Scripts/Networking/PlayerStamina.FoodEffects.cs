
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

public partial class PlayerStamina
{
    // Effective maximum for a remote owner whose equipment and CharacterStats run on that player's peer.
    // Current stamina remains in the existing server-written NetworkVariable.
    private float RemoteFoodStaminaLimit { get; set; }

    internal void SyncFoodStaminaLimit()
    {
        if (IsNetworked && IsOwner && !IsServer && !NetworkManager.ShutdownInProgress)
            SyncFoodStaminaLimitRpc(MaxStamina);
    }

    internal void RestoreFoodStamina(FoodEffectEntry entry)
    {
        if (entry.instant.stamina <= 0f || IsPassedOut || (IsNetworked && !IsOwner)) return;
        if (IsNetworked && !IsServer)
        {
            if (!NetworkManager.ShutdownInProgress && FixedString64Bytes.UTF8MaxLengthInBytes >=
                System.Text.Encoding.UTF8.GetByteCount(entry.Item.ItemID))
                RestoreFoodStaminaRpc(new FixedString64Bytes(entry.Item.ItemID));
            return;
        }
        ApplyStamina(Mathf.Min(MaxStamina, CurrentStamina + entry.instant.stamina));
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void SyncFoodStaminaLimitRpc(float limit, RpcParams rpc = default)
    {
        if (rpc.Receive.SenderClientId != OwnerClientId || IsOwner || !FoodEffectEntry.IsMagnitude(limit)) return;
        // Match StatDatabase's default MaxStamina definition on replicas without owner CharacterStats.
        float cap = characterStats != null ? characterStats.GetDefinition(StatType.MaxStamina).maxValue : 1000f;
        RemoteFoodStaminaLimit = Mathf.Clamp(limit, 1f, cap);
        if (CurrentStamina > MaxStamina) ApplyStamina(MaxStamina);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void RestoreFoodStaminaRpc(FixedString64Bytes itemId, RpcParams rpc = default)
    {
        if (rpc.Receive.SenderClientId != OwnerClientId || IsPassedOut) return;
        ItemData item = ItemDatabase.Instance?.GetItemById(itemId.ToString());
        FoodEffectEntry entry = GetComponent<FoodEffectConsumer>()?.FindConfiguredFood(item);
        if (entry != null && entry.instant.stamina > 0f)
            ApplyStamina(Mathf.Min(MaxStamina, CurrentStamina + entry.instant.stamina));
    }
}
