using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

[CustomEditor(typeof(SFXDatabase))]
public sealed class SFXDatabaseEditor : Editor
{
    private const float RowPadding = 2f;
    private ReorderableList entryList;

    private void OnEnable()
    {
        SerializedProperty entries = serializedObject.FindProperty("entries");
        entryList = new ReorderableList(serializedObject, entries, true, true, true, true);
        entryList.drawHeaderCallback = rect => EditorGUI.LabelField(rect, entries.displayName);
        entryList.elementHeightCallback = index =>
        {
            SerializedProperty entry = entries.GetArrayElementAtIndex(index);
            return EditorGUI.GetPropertyHeight(entry, true) + 2f * RowPadding;
        };
        entryList.drawElementCallback = (rect, index, active, focused) =>
        {
            SerializedProperty entry = entries.GetArrayElementAtIndex(index);
            GUIContent label = GetEntryLabel(entry);
            // Leave space for the foldout arrow beside the drag handle.
            rect.xMin += 12f;
            rect.y += RowPadding;
            rect.height = EditorGUI.GetPropertyHeight(entry, true);
            EditorGUI.PropertyField(rect, entry, label, true);
        };
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        using (new EditorGUI.DisabledScope(true))
            EditorGUILayout.PropertyField(serializedObject.FindProperty("m_Script"));

        DrawPropertiesExcluding(serializedObject, "m_Script", "entries");
        entryList.DoLayoutList();
        serializedObject.ApplyModifiedProperties();
    }

    private static GUIContent GetEntryLabel(SerializedProperty entry)
    {
        var names = new List<string>();
        if (entry.propertyType == SerializedPropertyType.ObjectReference)
        {
            Object asset = entry.objectReferenceValue;
            if (asset is ScriptableObject definition)
            {
                using (var data = new SerializedObject(definition))
                using (SerializedProperty cursor = data.GetIterator())
                    CollectClipNames(cursor, -1, names);
            }
            if (names.Count == 0 && asset != null)
                names.Add(GetFileName(asset));
        }
        else
        {
            using (SerializedProperty cursor = entry.Copy())
                CollectClipNames(cursor, entry.depth, names);
        }

        if (names.Count == 0)
            return new GUIContent("No audio clip assigned");

        string title = names[0];
        if (names.Count > 1)
            title += $" (+{names.Count - 1})";
        return new GUIContent(title, string.Join("\n", names));
    }

    private static void CollectClipNames(SerializedProperty cursor, int rootDepth, List<string> names)
    {
        // Walk serialized children so both individual clips and clip arrays are supported.
        while (cursor.NextVisible(true) && cursor.depth > rootDepth)
        {
            if (cursor.propertyType == SerializedPropertyType.ObjectReference &&
                cursor.objectReferenceValue is AudioClip clip)
                names.Add(GetFileName(clip));
        }
    }

    private static string GetFileName(Object asset)
    {
        string path = AssetDatabase.GetAssetPath(asset);
        return string.IsNullOrEmpty(path) ? asset.name : Path.GetFileName(path);
    }
}
