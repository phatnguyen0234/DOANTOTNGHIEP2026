using UnityEngine;
using System.Collections.Generic;

public class ItemDatabase : MonoBehaviour
{
    public static ItemDatabase Instance { get; private set; }
    public List<ItemData> itemDatabase = new List<ItemData>();
    public Dictionary<string, ItemData> itemDictionary = new Dictionary<string, ItemData>();

    private void Awake()
    {
        if(Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
            InitializeItemDictionary();
        }
        else
        {
            Destroy(gameObject);
        }
    }

    private void InitializeItemDictionary()
    {
        itemDictionary.Clear();
        foreach (ItemData item in itemDatabase)
        {
            if (item == null)
            {
                Debug.LogWarning("[ItemDatabase] Phat hien phan tu null trong itemDatabase!");
                continue;
            }

            if (string.IsNullOrWhiteSpace(item.ItemID))
            {
                Debug.LogWarning($"[ItemDatabase] Asset '{item.name}' dang bi trong ItemID, bo qua!");
                continue;
            }

            if (!itemDictionary.ContainsKey(item.ItemID))
            {
                itemDictionary.Add(item.ItemID, item);
            }
            else
            {
                Debug.LogWarning($"[ItemDatabase] Trung ItemID '{item.ItemID}' giua '{itemDictionary[item.ItemID].name}' va '{item.name}'!");
            }
        }
    }

    public ItemData GetItemById(string itemId)
    {
        if (itemDictionary.TryGetValue(itemId, out ItemData item))
        {
            return item;
        }
        return null;
    }

#if UNITY_EDITOR
    // Chỉ dùng trong Editor: quét toàn bộ asset ItemData để nạp vào danh sách (AssetDatabase không tồn tại khi build).
    [ContextMenu("Get ItemData")]
    public void GetItemData()
    {
        itemDatabase.Clear();
        string[] guids = UnityEditor.AssetDatabase.FindAssets("t:ItemData");
        foreach (string guid in guids)
        {
            string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
            ItemData itemData = UnityEditor.AssetDatabase.LoadAssetAtPath<ItemData>(path);
            if (itemData != null)
            {
                itemDatabase.Add(itemData);
            }
        }
        UnityEditor.EditorUtility.SetDirty(this);
    }
#endif
}
