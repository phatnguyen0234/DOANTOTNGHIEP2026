using System.IO;
using UnityEditor;
using UnityEngine;

// Công cụ Editor dựng prefab rương thưởng hầm mỏ: Assets/Resources/Prefabs/Mining/MineRewardChest.prefab
// - Dùng lại sprite đóng/mở của rương thường (Assets/Prefabs/Item/Chest.prefab)
// - Layer 8 (Interactable) để InteractController bắt được click chuột phải; BoxCollider2D chặn đường như đá
// Chạy lại nhiều lần an toàn: ghi đè prefab tại cùng đường dẫn (giữ nguyên GUID), không nhân bản.
public static class MineRewardChestBuilder
{
    private const string SourceChestPrefabPath = "Assets/Prefabs/Item/Chest.prefab";
    private const string OutputFolder = "Assets/Resources/Prefabs/Mining";
    private const string OutputPrefabPath = OutputFolder + "/MineRewardChest.prefab";
    private const int InteractableLayer = 8;

    [MenuItem("Tools/Mining/Build Reward Chest Prefab")]
    public static void BuildRewardChestPrefab()
    {
        Sprite closedSprite = null;
        Sprite openSprite = null;
        Vector2 colliderSize = new Vector2(1f, 1f);
        Vector2 colliderOffset = Vector2.zero;
        int sortingLayerId = 0;
        int sortingOrder = 0;

        // Đọc sprite & kích thước collider từ rương thường để rương thưởng trông đồng bộ
        GameObject sourcePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SourceChestPrefabPath);
        if (sourcePrefab != null)
        {
            Chest sourceChest = sourcePrefab.GetComponent<Chest>();
            if (sourceChest != null)
            {
                SerializedObject sourceSo = new SerializedObject(sourceChest);
                closedSprite = sourceSo.FindProperty("closedSprite").objectReferenceValue as Sprite;
                openSprite = sourceSo.FindProperty("openSprite").objectReferenceValue as Sprite;
            }

            if (sourcePrefab.TryGetComponent(out BoxCollider2D sourceCollider))
            {
                colliderSize = sourceCollider.size;
                colliderOffset = sourceCollider.offset;
            }

            if (sourcePrefab.TryGetComponent(out SpriteRenderer sourceRenderer))
            {
                if (closedSprite == null) closedSprite = sourceRenderer.sprite;
                sortingLayerId = sourceRenderer.sortingLayerID;
                sortingOrder = sourceRenderer.sortingOrder;
            }
        }
        else
        {
            Debug.LogWarning($"[MineRewardChestBuilder] Không tìm thấy {SourceChestPrefabPath}, prefab sẽ không có sprite. Hãy gán sprite thủ công.");
        }

        EnsureFolder(OutputFolder);

        GameObject root = new GameObject("MineRewardChest");
        try
        {
            root.layer = InteractableLayer;

            SpriteRenderer renderer = root.AddComponent<SpriteRenderer>();
            renderer.sprite = closedSprite;
            renderer.sortingLayerID = sortingLayerId;
            renderer.sortingOrder = sortingOrder;

            BoxCollider2D collider = root.AddComponent<BoxCollider2D>();
            collider.size = colliderSize;
            collider.offset = colliderOffset;

            MineRewardChest chest = root.AddComponent<MineRewardChest>();
            SerializedObject so = new SerializedObject(chest);
            so.FindProperty("spriteRenderer").objectReferenceValue = renderer;
            so.FindProperty("closedSprite").objectReferenceValue = closedSprite;
            so.FindProperty("openSprite").objectReferenceValue = openSprite;
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, OutputPrefabPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log($"[MineRewardChestBuilder] Đã tạo/cập nhật {OutputPrefabPath} (closed: {(closedSprite != null ? closedSprite.name : "NULL")}, open: {(openSprite != null ? openSprite.name : "NULL")}).");
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;

        string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
        string folderName = Path.GetFileName(path);
        if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
        {
            EnsureFolder(parent);
        }
        AssetDatabase.CreateFolder(parent, folderName);
    }
}
