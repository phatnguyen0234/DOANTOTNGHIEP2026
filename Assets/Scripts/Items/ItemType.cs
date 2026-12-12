using UnityEngine;

// Phân loại danh mục của Item trong game Farming.
public enum ItemType
{
    Seed,
    Crop,
    Resource,
    AnimalProduct,
    Food,
    Tool,
    Material,
    Quest,
    Weapon,
    Equipment,
    Fertilizer
}

// Định nghĩa các loại công cụ và hành vi tương tác của vật phẩm trong game Farming.
public enum ToolType
{
    None,
    Hoe,         // Cuốc đất
    Shovel,      // Xẻng: đào cây, hoàn trả ô đất
    Axe,         // rìu: chặt cây
    Pickaxe,     // đập đá
    WateringCan, // Bình tưới nước
    SeedBag,     // Hạt giống / Gieo trồng
    Harvest,      // Thu hoạch
    fishingRod,   // Cần câu cá
    sickle,       // liềm
    Sword,        // Kiếm
    Bow,          // Cung
    Staff,        // Gậy phép
    FertilizerBag     // Phân bón
}

/// <summary>
/// Categorizes placeable world structures for unified placement, interaction routing, and pickaxe removal.
/// </summary>
public enum PlaceableStructureType : byte
{
    None = 0,
    Bed = 1,
    Chest = 2,
    CraftingTable = 3,
    Custom = 4
}

