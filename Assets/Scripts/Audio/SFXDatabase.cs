using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "SFXDatabase", menuName = "Farming Tools/Audio/SFX Database")]
public class SFXDatabase : ScriptableObject
{
    public const string DefaultResourcesPath = "Audio/SFXDatabase";

    [SerializeField]
    private List<SFXDefinition> entries = new List<SFXDefinition>();

    private Dictionary<SFXId, SFXDefinition> _lookup;

    public IReadOnlyList<SFXDefinition> Entries => entries;

    private void OnEnable()
    {
        RebuildLookup();
    }

    public void RebuildLookup()
    {
        if (_lookup == null)
        {
            _lookup = new Dictionary<SFXId, SFXDefinition>(entries.Count);
        }
        else
        {
            _lookup.Clear();
        }

        for (int i = 0; i < entries.Count; i++)
        {
            SFXDefinition def = entries[i];
            if (def == null || def.id == SFXId.None) continue;
            if (!_lookup.ContainsKey(def.id))
            {
                _lookup.Add(def.id, def);
            }
        }
    }

    public bool TryGetDefinition(SFXId id, out SFXDefinition definition)
    {
        if (_lookup == null || _lookup.Count == 0)
        {
            RebuildLookup();
        }
        return _lookup.TryGetValue(id, out definition);
    }

#if UNITY_EDITOR
    public List<SFXDefinition> MutableEntries => entries;
#endif
}
