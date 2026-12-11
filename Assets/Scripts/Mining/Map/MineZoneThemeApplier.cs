using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.Tilemaps;

// Áp MineZoneTheme lên một MineMapInstance vừa được Instantiate (chỉ chạm bản sao trong scene, không đổi prefab).
// - Nhuộm màu / thay hình tile sàn & tường (tile tường thay thế giữ nguyên kiểu collider để không đổi va chạm).
// - Rải pha lê trang trí dọc chân tường trên DecorTilemap (ngẫu nhiên ổn định theo số tầng).
// - Đổi màu Global Light2D của scene; theme null hoặc không override thì trả ánh sáng về mặc định của scene.
public static class MineZoneThemeApplier
{
    private const string DecorTilemapName = "DecorTilemap";
    private const int DecorSortingOrder = -5;

    // Cache tile runtime theo (sprite, collider) để không tạo lại mỗi tầng
    private static readonly Dictionary<(Sprite, Tile.ColliderType), Tile> TileCache = new Dictionary<(Sprite, Tile.ColliderType), Tile>();

    private static Light2D cachedGlobalLight;
    private static Color defaultLightColor = Color.white;
    private static float defaultLightIntensity = 1f;

    public static void Apply(MineMapInstance map, MineZoneTheme theme, int floorNumber)
    {
        ApplyGlobalLight(theme);

        if (map == null || theme == null) return;

        System.Random rng = new System.Random(floorNumber * 7919 + 17);

        Tilemap floor = map.FloorTilemap;
        Tilemap wall = map.WallTilemap;

        if (floor != null)
        {
            floor.color = theme.FloorTint;
            ReplaceFloorTiles(floor, theme.FloorSpriteOverrides, rng);
        }

        if (wall != null)
        {
            wall.color = theme.WallTint;
            ReplaceWallTiles(wall, theme.WallSpriteOverride);
        }

        if (floor != null && wall != null)
        {
            ScatterDecor(map, floor, wall, theme, rng);
        }
    }

    private static void ReplaceFloorTiles(Tilemap floor, Sprite[] sprites, System.Random rng)
    {
        List<Tile> tiles = new List<Tile>();
        if (sprites != null)
        {
            for (int i = 0; i < sprites.Length; i++)
            {
                if (sprites[i] != null) tiles.Add(GetRuntimeTile(sprites[i], Tile.ColliderType.None));
            }
        }
        if (tiles.Count == 0) return;

        BoundsInt bounds = floor.cellBounds;
        foreach (Vector3Int cell in bounds.allPositionsWithin)
        {
            if (!floor.HasTile(cell)) continue;
            floor.SetTile(cell, tiles[rng.Next(tiles.Count)]);
        }
    }

    private static void ReplaceWallTiles(Tilemap wall, Sprite sprite)
    {
        if (sprite == null) return;

        TileBase[] used = new TileBase[wall.GetUsedTilesCount()];
        wall.GetUsedTilesNonAlloc(used);

        for (int i = 0; i < used.Length; i++)
        {
            TileBase original = used[i];
            if (original == null) continue;

            // Giữ kiểu collider của tile gốc (MineWallTile dùng Grid) để TilemapCollider2D không đổi hình
            Tile.ColliderType collider = original is Tile t ? t.colliderType : Tile.ColliderType.Grid;
            Tile replacement = GetRuntimeTile(sprite, collider);
            if (replacement != original) wall.SwapTile(original, replacement);
        }
    }

    // Rải trang trí ở ô sàn đi được có tường ngay phía trên (chân tường), tránh chặn tầm nhìn giữa phòng.
    private static void ScatterDecor(MineMapInstance map, Tilemap floor, Tilemap wall, MineZoneTheme theme, System.Random rng)
    {
        Sprite[] sprites = theme.DecorSprites;
        if (sprites == null || sprites.Length == 0 || theme.DecorDensity <= 0f) return;

        List<Tile> tiles = new List<Tile>();
        for (int i = 0; i < sprites.Length; i++)
        {
            if (sprites[i] != null) tiles.Add(GetRuntimeTile(sprites[i], Tile.ColliderType.None));
        }
        if (tiles.Count == 0) return;

        Tilemap decor = GetOrCreateDecorTilemap(map, floor);
        if (decor == null) return;

        decor.color = theme.DecorTint;

        BoundsInt bounds = floor.cellBounds;
        foreach (Vector3Int cell in bounds.allPositionsWithin)
        {
            if (!floor.HasTile(cell) || wall.HasTile(cell)) continue;
            if (!wall.HasTile(cell + Vector3Int.up)) continue;
            if (rng.NextDouble() > theme.DecorDensity) continue;

            decor.SetTile(cell, tiles[rng.Next(tiles.Count)]);
        }
    }

    private static Tilemap GetOrCreateDecorTilemap(MineMapInstance map, Tilemap floor)
    {
        Transform gridTransform = map.MapGrid != null ? map.MapGrid.transform : floor.transform.parent;
        if (gridTransform == null) return null;

        Transform existing = gridTransform.Find(DecorTilemapName);
        if (existing != null && existing.TryGetComponent(out Tilemap found)) return found;

        GameObject go = new GameObject(DecorTilemapName);
        go.transform.SetParent(gridTransform, false);
        Tilemap created = go.AddComponent<Tilemap>();
        go.AddComponent<TilemapRenderer>().sortingOrder = DecorSortingOrder;
        return created;
    }

    private static Tile GetRuntimeTile(Sprite sprite, Tile.ColliderType collider)
    {
        if (TileCache.TryGetValue((sprite, collider), out Tile cached) && cached != null) return cached;

        Tile tile = ScriptableObject.CreateInstance<Tile>();
        tile.name = $"Runtime_{sprite.name}";
        tile.sprite = sprite;
        tile.color = Color.white;
        tile.colliderType = collider;
        tile.hideFlags = HideFlags.DontSave;
        TileCache[(sprite, collider)] = tile;
        return tile;
    }

    // Global Light2D: ghi nhớ màu gốc của scene ở lần đầu, override theo theme hoặc trả về mặc định.
    private static void ApplyGlobalLight(MineZoneTheme theme)
    {
        Light2D light = FindGlobalLight();
        if (light == null) return;

        if (theme != null && theme.OverrideGlobalLight)
        {
            light.color = theme.LightColor;
            light.intensity = theme.LightIntensity;
        }
        else
        {
            light.color = defaultLightColor;
            light.intensity = defaultLightIntensity;
        }
    }

    private static Light2D FindGlobalLight()
    {
        if (cachedGlobalLight != null) return cachedGlobalLight;

        Light2D[] lights = Object.FindObjectsByType<Light2D>(FindObjectsInactive.Exclude);
        for (int i = 0; i < lights.Length; i++)
        {
            if (lights[i].lightType == Light2D.LightType.Global)
            {
                cachedGlobalLight = lights[i];
                defaultLightColor = cachedGlobalLight.color;
                defaultLightIntensity = cachedGlobalLight.intensity;
                return cachedGlobalLight;
            }
        }
        return null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetState()
    {
        TileCache.Clear();
        cachedGlobalLight = null;
        defaultLightColor = Color.white;
        defaultLightIntensity = 1f;
    }
}
