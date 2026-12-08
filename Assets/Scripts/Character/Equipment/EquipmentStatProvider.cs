using System.Collections.Generic;
using UnityEngine;

// Cầu nối Event-driven đồng bộ chỉ số từ EquipmentSystem vào CharacterStats theo từng sourceId ("Equipment.<Slot>").
// Đảm bảo trang bị không bao giờ cộng trùng hay sửa trực tiếp PlayerHealth / PlayerMovement.
[RequireComponent(typeof(CharacterStats))]
public class EquipmentStatProvider : MonoBehaviour
{
    [Header("Dependencies")]
    [SerializeField] private CharacterStats characterStats;
    [SerializeField] private EquipmentSystem equipmentSystem;

    private void Awake()
    {
        ResolveDependencies();
    }

    private void OnEnable()
    {
        ResolveDependencies();
        SubscribeEvents();
        SyncAllSlots();
    }

    private void OnDisable()
    {
        UnsubscribeEvents();
    }

    private void OnDestroy()
    {
        UnsubscribeEvents();
    }

    public void Bind(CharacterStats stats, EquipmentSystem equipment)
    {
        UnsubscribeEvents();
        characterStats = stats;
        equipmentSystem = equipment;
        SubscribeEvents();
        SyncAllSlots();
    }

    public void SyncAllSlots()
    {
        ResolveDependencies();
        if (characterStats == null || equipmentSystem == null) return;

        characterStats.BeginBatchUpdate();
        try
        {
            for (int i = 0; i < EquipmentSlotRules.AllSlots.Length; i++)
            {
                EquipmentSlotType slot = EquipmentSlotRules.AllSlots[i];
                SyncSlotInternal(slot, equipmentSystem.GetEquippedItem(slot));
            }
        }
        finally
        {
            characterStats.EndBatchUpdate();
        }
    }

    private void HandleEquipmentChanged(EquipmentSlotType slotType, ItemData oldItem, ItemData newItem)
    {
        ResolveDependencies();
        if (characterStats == null) return;

        characterStats.BeginBatchUpdate();
        try
        {
            SyncSlotInternal(slotType, newItem);
        }
        finally
        {
            characterStats.EndBatchUpdate();
        }
    }

    private void HandleEquipmentReloaded()
    {
        SyncAllSlots();
    }

    private void SyncSlotInternal(EquipmentSlotType slotType, ItemData equippedItem)
    {
        string sourceId = EquipmentSlotRules.GetSourceId(slotType);
        if (equippedItem == null || equippedItem.EquipmentData == null)
        {
            characterStats.RemoveModifiersBySource(sourceId);
            return;
        }

        List<StatModifier> runtimeMods = equippedItem.EquipmentData.BuildRuntimeModifiers(sourceId);
        characterStats.ReplaceModifiersBySource(sourceId, runtimeMods);
    }

    private void ResolveDependencies()
    {
        if (characterStats == null) characterStats = GetComponent<CharacterStats>();
        if (characterStats == null) characterStats = CharacterStats.Instance;

        if (equipmentSystem == null) equipmentSystem = GetComponent<EquipmentSystem>();
        if (equipmentSystem == null) equipmentSystem = EquipmentSystem.Instance;
    }

    private void SubscribeEvents()
    {
        if (equipmentSystem != null)
        {
            equipmentSystem.OnEquipmentChanged -= HandleEquipmentChanged;
            equipmentSystem.OnEquipmentChanged += HandleEquipmentChanged;
            equipmentSystem.OnEquipmentReloaded -= HandleEquipmentReloaded;
            equipmentSystem.OnEquipmentReloaded += HandleEquipmentReloaded;
        }
    }

    private void UnsubscribeEvents()
    {
        if (equipmentSystem != null)
        {
            equipmentSystem.OnEquipmentChanged -= HandleEquipmentChanged;
            equipmentSystem.OnEquipmentReloaded -= HandleEquipmentReloaded;
        }
    }
}
