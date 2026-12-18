using System;
using UnityEngine;

[Serializable]
public class SFXDefinition
{
    [Tooltip("Strongly-typed identifier matching the SFX catalog.")]
    public SFXId id = SFXId.None;

    [Tooltip("Expected OGG filename from DOANTOTNGHIEP2026_SFX_Catalog.csv (for Editor matching & validation).")]
    public string clipFileName;

    [Tooltip("AudioClip asset reference.")]
    public AudioClip clip;

    [Tooltip("Logical category used for concurrency caps and priority.")]
    public SFXCategory category = SFXCategory.UI;

    [Header("Playback Tuning")]
    [Range(0f, 1f)]
    public float baseVolume = 0.85f;

    [Tooltip("Random pitch range [min, max]. Keep tight (e.g. 0.98-1.02) for UI and melodic sounds.")]
    public Vector2 pitchRange = new Vector2(0.98f, 1.02f);

    [Tooltip("Random volume multiplier range [min, max].")]
    public Vector2 volumeVariationRange = new Vector2(0.95f, 1.0f);

    [Header("Concurrency & Cooldown")]
    [Tooltip("Minimum seconds between consecutive plays of this SFXId.")]
    [Min(0f)]
    public float cooldown = 0.04f;

    [Tooltip("Higher priority sounds are preserved when voice limits are reached (0 = lowest, 255 = highest).")]
    [Range(0, 255)]
    public int priority = 128;

    [Tooltip("Maximum simultaneous voices allowed for this specific SFXId (0 = unlimited up to pool size).")]
    [Min(0)]
    public int maxSimultaneousVoices = 4;

    [Header("Spatial & Looping")]
    [Tooltip("If true, world playback applies 2D-friendly distance attenuation.")]
    public bool isSpatial = false;

    [Tooltip("Maximum audible distance in world units when played positionally.")]
    [Min(1f)]
    public float maxDistance = 18f;

    [Tooltip("If true, intended for controlled looping (e.g., fishing reel).")]
    public bool loop = false;
}
