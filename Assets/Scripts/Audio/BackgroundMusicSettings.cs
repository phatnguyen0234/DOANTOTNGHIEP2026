using UnityEngine;

[CreateAssetMenu(fileName = "BackgroundMusicSettings", menuName = "Audio/Background Music Settings")]
public sealed class BackgroundMusicSettings : ScriptableObject
{
    public const string DefaultResourcesPath = "Audio/BackgroundMusicSettings";

    [Header("Gameplay Music")]
    [Tooltip("The music clip played locally during a ready gameplay session.")]
    [SerializeField] private AudioClip clip;

    [Tooltip("Playback volume, independent of the SFX master volume.")]
    [SerializeField, Range(0f, 1f)] private float volume = 0.35f;

    [Tooltip("Repeat the clip until the gameplay session ends.")]
    [SerializeField] private bool loop = true;

    public AudioClip Clip => clip;
    public float Volume => Mathf.Clamp01(volume);
    public bool Loop => loop;
}
