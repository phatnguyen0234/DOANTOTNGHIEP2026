using UnityEditor;
using UnityEngine;

// Công cụ Editor thay thế GameObject MineReturnDoor cũ trên cả 6 MineMap prefab
// bằng Nested Prefab Assets/Prefabs/Mining/Props/MineExitLadderOut.prefab.
// Giữ nguyên tọa độ ô spawn cũ (đáy Stairs_4 ở Root (0,0,0) đặt đúng vào ô spawn).
public static class MineReturnLadderReplacer
{
    private const string ExitLadderOutPrefabPath = "Assets/Prefabs/Mining/Props/MineExitLadderOut.prefab";

    private static readonly string[] MineMapPrefabPaths =
    {
        "Assets/Prefabs/Mining/Maps/MineMap_OpenChamber.prefab",
        "Assets/Prefabs/Mining/Maps/MineMap_BranchingPaths.prefab",
        "Assets/Prefabs/Mining/Maps/MineMap_MonsterDen.prefab",
        "Assets/Prefabs/Mining/Maps/MineMap_NarrowCorridor.prefab",
        "Assets/Prefabs/Mining/Maps/MineMap_OreChamber.prefab",
        "Assets/Prefabs/Mining/Maps/MineMap_RewardChamber.prefab"
    };

    [MenuItem("Tools/Mining/Replace Return Doors With ExitLadderOut")]
    public static void ReplaceReturnDoorsInAllMaps()
    {
        GameObject exitLadderOutPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ExitLadderOutPrefabPath);
        if (exitLadderOutPrefab == null)
        {
            Debug.LogError($"[MineReturnLadderReplacer] Không tìm thấy prefab tại '{ExitLadderOutPrefabPath}'.");
            return;
        }

        if (exitLadderOutPrefab.GetComponent<MineReturnDoor>() == null)
        {
            Debug.LogError($"[MineReturnLadderReplacer] Prefab '{ExitLadderOutPrefabPath}' chưa gắn component MineReturnDoor!");
            return;
        }

        int replacedCount = 0;
        int skippedCount = 0;

        for (int i = 0; i < MineMapPrefabPaths.Length; i++)
        {
            string mapPath = MineMapPrefabPaths[i];
            if (AssetDatabase.LoadAssetAtPath<GameObject>(mapPath) == null)
            {
                Debug.LogWarning($"[MineReturnLadderReplacer] Bỏ qua vì không tìm thấy map prefab: '{mapPath}'.");
                continue;
            }

            using (PrefabUtility.EditPrefabContentsScope scope = new PrefabUtility.EditPrefabContentsScope(mapPath))
            {
                GameObject root = scope.prefabContentsRoot;
                MineMapInstance mapInstance = root.GetComponent<MineMapInstance>();

                MineReturnDoor existingDoor = mapInstance != null && mapInstance.ReturnDoor != null
                    ? mapInstance.ReturnDoor
                    : root.GetComponentInChildren<MineReturnDoor>(includeInactive: true);

                if (existingDoor == null)
                {
                    Debug.LogWarning($"[MineReturnLadderReplacer] Không tìm thấy MineReturnDoor trong '{mapPath}'.");
                    continue;
                }

                // Kiểm tra đã là Nested Prefab của MineExitLadderOut chưa để tránh nhân đôi khi chạy lại
                string nearestAssetPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(existingDoor.gameObject);
                if (nearestAssetPath == ExitLadderOutPrefabPath)
                {
                    AssignReturnDoorReference(mapInstance, existingDoor);
                    skippedCount++;
                    continue;
                }

                Transform parent = existingDoor.transform.parent;
                Vector3 localPos = existingDoor.transform.localPosition;
                Quaternion localRot = existingDoor.transform.localRotation;
                Vector3 localScale = existingDoor.transform.localScale;
                int siblingIndex = existingDoor.transform.GetSiblingIndex();

                GameObject ladderInstance = PrefabUtility.InstantiatePrefab(exitLadderOutPrefab, parent) as GameObject;
                if (ladderInstance == null)
                {
                    Debug.LogError($"[MineReturnLadderReplacer] Không thể Instantiate '{ExitLadderOutPrefabPath}' vào '{mapPath}'.");
                    continue;
                }

                ladderInstance.transform.localPosition = localPos;
                ladderInstance.transform.localRotation = localRot;
                ladderInstance.transform.localScale = localScale;
                ladderInstance.transform.SetSiblingIndex(siblingIndex);

                MineReturnDoor newReturnDoor = ladderInstance.GetComponent<MineReturnDoor>();
                AssignReturnDoorReference(mapInstance, newReturnDoor);

                Object.DestroyImmediate(existingDoor.gameObject);
                replacedCount++;
            }
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        MinePhase1Builder.ValidateFloorDatabase();

        Debug.Log($"<color=green>[MineReturnLadderReplacer]</color> Hoàn tất! Đã thay mới {replacedCount} map, giữ nguyên {skippedCount} map đã dùng MineExitLadderOut.prefab.");
    }

    private static void AssignReturnDoorReference(MineMapInstance mapInstance, MineReturnDoor returnDoor)
    {
        if (mapInstance == null || returnDoor == null) return;

        SerializedObject mapSo = new SerializedObject(mapInstance);
        SerializedProperty returnDoorProp = mapSo.FindProperty("returnDoor");
        if (returnDoorProp != null)
        {
            returnDoorProp.objectReferenceValue = returnDoor;
            mapSo.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
