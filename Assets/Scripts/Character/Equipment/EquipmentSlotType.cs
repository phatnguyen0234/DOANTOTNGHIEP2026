using System;

// Loại trang bị gắn trên EquipmentData (tách khỏi Slot để 1 chiếc nhẫn đeo được ở cả Ring1 và Ring2).
public enum EquipmentCategory
{
    Head = 0,
    Body = 1,
    Boots = 2,
    Ring = 3,
    Accessory = 4
}

// 6 ô trang bị cố định của nhân vật. Không thay đổi giá trị số đã phát hành để bảo toàn SaveGame.
public enum EquipmentSlotType
{
    Head = 0,
    Body = 1,
    Boots = 2,
    Ring1 = 3,
    Ring2 = 4,
    Accessory = 5
}

public static class EquipmentSlotRules
{
    public static readonly EquipmentSlotType[] AllSlots =
    {
        EquipmentSlotType.Head,
        EquipmentSlotType.Body,
        EquipmentSlotType.Boots,
        EquipmentSlotType.Ring1,
        EquipmentSlotType.Ring2,
        EquipmentSlotType.Accessory
    };

    public static string GetSourceId(EquipmentSlotType slotType)
    {
        return $"Equipment.{slotType}";
    }

    public static string GetDisplayName(EquipmentSlotType slotType)
    {
        return slotType switch
        {
            EquipmentSlotType.Head => "Mũ",
            EquipmentSlotType.Body => "Áo",
            EquipmentSlotType.Boots => "Giày",
            EquipmentSlotType.Ring1 => "Nhẫn 1",
            EquipmentSlotType.Ring2 => "Nhẫn 2",
            EquipmentSlotType.Accessory => "Phụ kiện",
            _ => slotType.ToString()
        };
    }

    public static bool CanEquipInSlot(EquipmentCategory category, EquipmentSlotType slotType)
    {
        return category switch
        {
            EquipmentCategory.Head => slotType == EquipmentSlotType.Head,
            EquipmentCategory.Body => slotType == EquipmentSlotType.Body,
            EquipmentCategory.Boots => slotType == EquipmentSlotType.Boots,
            EquipmentCategory.Ring => slotType == EquipmentSlotType.Ring1 || slotType == EquipmentSlotType.Ring2,
            EquipmentCategory.Accessory => slotType == EquipmentSlotType.Accessory,
            _ => false
        };
    }
}
