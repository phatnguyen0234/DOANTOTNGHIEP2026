using System.Collections;
using UnityEngine;

/// <summary>
/// Destructible bush resource on the Bush layer that can be cut with a Sickle.
/// Tracks HP and triggers optional DropTable rewards when destroyed.
/// </summary>
public class Bush : MonoBehaviour, IDropSource
{
    [Header("Drop Configuration")]
    [Tooltip("Optional drop table triggered when this bush is cut down.")]
    [SerializeField] private DropTable dropTable;

    [Header("Durability & Feedback")]
    [Tooltip("Maximum HP of this bush (default 100).")]
    [SerializeField, Min(1)] private int maxHp = 100;

    [Tooltip("Optional particle effect played when hit.")]
    [SerializeField] private ParticleSystem leafParticles;

    private int currentDamage = 0;
    private bool isCut = false;
    private Coroutine shakeCoroutine;
    private Vector3 restPosition;
    private bool hasRestPosition = false;

    public int MaxHp => maxHp;
    public int CurrentHp => Mathf.Max(0, maxHp - currentDamage);
    public bool IsCut => isCut;

    /// <summary>
    /// Applies sickle damage to the bush and destroys it once accumulated damage reaches maxHp.
    /// </summary>
    public void TakeDamage(int damage, GameObject player = null)
    {
        if (isCut) return;

        if (!hasRestPosition)
        {
            restPosition = transform.position;
            hasRestPosition = true;
        }

        currentDamage += Mathf.Max(1, damage);
        PlayHitFeedback();

        if (currentDamage >= maxHp)
        {
            CutDown(player);
        }
    }

    private void PlayHitFeedback()
    {
        if (leafParticles != null)
        {
            leafParticles.Play();
        }

        if (shakeCoroutine != null)
        {
            StopCoroutine(shakeCoroutine);
            transform.position = restPosition;
        }

        shakeCoroutine = StartCoroutine(ShakeRoutine());
    }

    private void CutDown(GameObject player)
    {
        isCut = true;
        // [SFX-HOOK] Play bush cut sound once when bush is destroyed.
        SFXManager.Instance?.PlayWorldNetworked(SFXId.BushCut, transform.position);

        if (dropTable != null)
        {
            DropContext context = new DropContext(
                source: gameObject,
                player: player,
                tool: null,
                toolLevel: 1,
                dropMultiplier: 1f,
                luck: 0f
            );
            DropSystem.TriggerDrop(this, context);
        }

        Destroy(gameObject, 0.08f);
    }

    private IEnumerator ShakeRoutine()
    {
        transform.position = restPosition + new Vector3(0.08f, 0f, 0f);
        yield return new WaitForSeconds(0.04f);
        transform.position = restPosition - new Vector3(0.08f, 0f, 0f);
        yield return new WaitForSeconds(0.04f);
        transform.position = restPosition;
        shakeCoroutine = null;
    }

    #region IDropSource Implementation

    public DropTable GetDropTable() => dropTable;

    public Vector3 GetDropPosition() => hasRestPosition ? restPosition : transform.position;

    public DropContext GetDropContext() => new DropContext(gameObject, null, null, 1, 1f, 0f);

    #endregion
}
