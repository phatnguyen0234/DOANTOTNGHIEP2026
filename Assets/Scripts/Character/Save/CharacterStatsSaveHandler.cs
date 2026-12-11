using System;
using System.Collections.Generic;
using UnityEngine;

// Xử lý Capture / Restore dữ liệu SaveGame cho toàn bộ hệ thống Character Stats.
// Tái tạo Final Stats từ nguồn gốc (Base + Permanent + Equipment + Skill), không bao giờ lưu đè Final Stats.
public static class CharacterStatsSaveHandler
{
    public const string PermanentSourcePrefix = "Permanent.";

    public static CharacterStatsSaveData CaptureData(
        CharacterStats stats,
        PlayerHealth health,
        PlayerStamina stamina,
        EquipmentSystem equipment,
        SkillProgressionSystem skills = null)
    {
        CharacterStatsSaveData saveData = new CharacterStatsSaveData
        {
            version = CharacterStatsSaveData.CurrentVersion,
            currentHealth = health != null ? health.CurrentHp : (stats != null ? Mathf.RoundToInt(stats.GetValue(StatType.MaxHealth)) : 100),
            currentStamina = stamina != null ? stamina.CurrentStamina : (stats != null ? stats.GetValue(StatType.MaxStamina) : 270f),
            permanentBonuses = new List<PermanentStatBonusSaveData>(),
            equippedSlots = new List<EquippedSlotSaveData>(),
            skillProgress = new List<SkillProgressSaveData>()
        };

        if (stats != null)
        {
            List<StatModifier> permMods = stats.GetModifiersBySourcePrefix(PermanentSourcePrefix);
            for (int i = 0; i < permMods.Count; i++)
            {
                StatModifier mod = permMods[i];
                if (mod != null && mod.IsValid())
                {
                    saveData.permanentBonuses.Add(new PermanentStatBonusSaveData(mod.statType, mod.modifierType, mod.value, mod.sourceId));
                }
            }
        }

        if (equipment != null)
        {
            saveData.equippedSlots = equipment.CaptureSaveData();
        }

        if (skills != null)
        {
            saveData.skillProgress = skills.CaptureSaveData();
        }

        return saveData;
    }

    // Quy trình Load 8 bước chuẩn (không Buff):
    // 1. Base Stats -> 2. Permanent Bonuses -> 3. Equipment -> 4. Sync Equipment Modifiers
    // -> 5. Skill Progress -> 6. RecalculateAll -> 7. Restore & Clamp HP/Stamina -> 8. Notify UI
    public static void RestoreData(
        CharacterStatsSaveData data,
        PlayerData legacyPlayerData,
        CharacterStats stats,
        PlayerHealth health,
        PlayerStamina stamina,
        EquipmentSystem equipment,
        EquipmentStatProvider equipmentProvider,
        SkillProgressionSystem skills = null,
        SkillStatProvider skillProvider = null,
        Func<string, ItemData> itemResolver = null)
    {
        if (stats != null)
        {
            stats.EnsureInitialized();
        }

        bool isLegacySave = data == null || data.version < 1;

        if (stats != null)
        {
            stats.BeginBatchUpdate();
            try
            {
                // Xóa sạch các modifier runtime trước khi tái tạo từ nguồn gốc (tránh cộng đôi khi Load nhiều lần - STAT-18)
                stats.ClearAllModifiers();

                // Bước 2: Khôi phục Permanent Bonuses
                if (!isLegacySave && data.permanentBonuses != null)
                {
                    for (int i = 0; i < data.permanentBonuses.Count; i++)
                    {
                        PermanentStatBonusSaveData bonus = data.permanentBonuses[i];
                        if (bonus == null) continue;

                        string sourceId = string.IsNullOrEmpty(bonus.sourceId)
                            ? $"{PermanentSourcePrefix}Bonus_{i}"
                            : (bonus.sourceId.StartsWith(PermanentSourcePrefix, StringComparison.Ordinal)
                                ? bonus.sourceId
                                : $"{PermanentSourcePrefix}{bonus.sourceId}");

                        stats.AddModifier(new StatModifier(bonus.statType, bonus.modifierType, bonus.value, sourceId));
                    }
                }

                // Bước 3 & 4: Khôi phục 6 ô Trang bị và tái tạo Equipment Modifiers
                if (equipment != null)
                {
                    equipment.LoadEquippedItems(isLegacySave ? null : data.equippedSlots, itemResolver);
                }

                if (equipmentProvider != null)
                {
                    equipmentProvider.SyncAllSlots();
                }

                // Bước 5: Khôi phục Skill Progression và tái tạo Skill Modifiers
                if (skills != null)
                {
                    skills.RestoreSaveData(isLegacySave ? null : data.skillProgress);
                }

                if (skillProvider != null)
                {
                    skillProvider.SyncAllSkills();
                }

                // Bước 6: Tính lại toàn bộ Final Stats
                stats.RecalculateAll();
            }
            finally
            {
                stats.EndBatchUpdate();
            }
        }

        // Bước 7 & 8: Khôi phục Current HP và Current Stamina, clamp theo Max mới & phát event UI
        if (health != null)
        {
            if (isLegacySave)
            {
                health.ResetFullHealth();
            }
            else
            {
                health.RestoreHealth(data.currentHealth);
            }
        }

        if (stamina != null)
        {
            if (isLegacySave)
            {
                float legacyStamina = legacyPlayerData != null && legacyPlayerData.currentStamina > 0f
                    ? legacyPlayerData.currentStamina
                    : stamina.Max;
                stamina.RestoreCurrentStamina(legacyStamina);
            }
            else
            {
                stamina.RestoreCurrentStamina(data.currentStamina);
            }
        }
    }
}
