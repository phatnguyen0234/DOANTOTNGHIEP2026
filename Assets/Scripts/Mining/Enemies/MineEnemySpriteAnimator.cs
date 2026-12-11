using System.Collections;
using UnityEngine;

public enum MineEnemyAnimState
{
    Idle,
    Walk,
    Attack,
    Hurt,
    Dead
}

// Bộ phát hoạt ảnh 4 hướng gọn nhẹ cho quái vật hầm mỏ từ các spritesheet đã cắt sẵn trong MineEnemyData.
[RequireComponent(typeof(SpriteRenderer))]
public class MineEnemySpriteAnimator : MonoBehaviour
{
    [SerializeField] private SpriteRenderer spriteRenderer;

    private MineEnemyData enemyData;
    private MineEnemyAnimState currentState = MineEnemyAnimState.Idle;
    private Vector2 facingDirection = Vector2.down;
    private float stateTime = 0f;
    private Color baseTint = Color.white;
    private Coroutine flashCoroutine;
    private bool hasExternalTint = false;
    private Color externalTint = Color.white;

    private void Awake()
    {
        if (spriteRenderer == null)
        {
            spriteRenderer = GetComponent<SpriteRenderer>();
        }
    }

    public void Initialize(MineEnemyData data)
    {
        enemyData = data;
        if (spriteRenderer == null)
        {
            spriteRenderer = GetComponent<SpriteRenderer>();
        }

        if (enemyData != null)
        {
            baseTint = enemyData.TintColor;
            transform.localScale = Vector3.one * enemyData.SpriteScale;
        }
        else
        {
            baseTint = Color.white;
        }

        if (spriteRenderer != null)
        {
            spriteRenderer.color = baseTint;
            spriteRenderer.sortingOrder = 5;
        }

        stateTime = 0f;
        ApplyCurrentFrame();
    }

    public void SetState(MineEnemyAnimState state, Vector2 facing, bool restartIfSame = false)
    {
        if (facing.sqrMagnitude > 0.0001f)
        {
            facingDirection = facing.normalized;
        }

        if (currentState != state || restartIfSame)
        {
            currentState = state;
            stateTime = 0f;
        }

        ApplyCurrentFrame();
    }

    public void SetFacing(Vector2 facing)
    {
        if (facing.sqrMagnitude > 0.0001f)
        {
            facingDirection = facing.normalized;
        }
    }

    public void PlayFlash(Color flashColor, float duration)
    {
        if (flashCoroutine != null)
        {
            StopCoroutine(flashCoroutine);
        }
        flashCoroutine = StartCoroutine(FlashRoutine(flashColor, Mathf.Max(0.03f, duration)));
    }

    public void SetTelegraphTint(bool active, Color telegraphColor)
    {
        hasExternalTint = active;
        externalTint = telegraphColor;
        if (flashCoroutine == null && spriteRenderer != null)
        {
            spriteRenderer.color = active ? telegraphColor : baseTint;
        }
    }

    private void Update()
    {
        if (enemyData == null || spriteRenderer == null) return;

        stateTime += Time.deltaTime;
        ApplyCurrentFrame();
    }

    private void ApplyCurrentFrame()
    {
        if (enemyData == null || spriteRenderer == null) return;

        EnemyDirectionalFrames frameSet = ResolveFrameSet(currentState, out float fps, out bool loop);
        if (frameSet == null || !frameSet.HasAnyFrame) return;

        Sprite[] frames = frameSet.GetFrames(facingDirection, out bool flipX);
        if (frames == null || frames.Length == 0) return;

        int index;
        if (loop)
        {
            index = Mathf.FloorToInt(stateTime * fps) % frames.Length;
        }
        else
        {
            index = Mathf.Clamp(Mathf.FloorToInt(stateTime * fps), 0, frames.Length - 1);
        }

        spriteRenderer.sprite = frames[index];
        spriteRenderer.flipX = flipX;
    }

    private EnemyDirectionalFrames ResolveFrameSet(MineEnemyAnimState state, out float fps, out bool loop)
    {
        switch (state)
        {
            case MineEnemyAnimState.Walk:
                fps = enemyData.WalkFps;
                loop = true;
                return enemyData.WalkFrames != null && enemyData.WalkFrames.HasAnyFrame
                    ? enemyData.WalkFrames
                    : enemyData.IdleFrames;

            case MineEnemyAnimState.Attack:
                fps = enemyData.AttackFps;
                loop = false;
                return enemyData.AttackFrames != null && enemyData.AttackFrames.HasAnyFrame
                    ? enemyData.AttackFrames
                    : enemyData.WalkFrames;

            case MineEnemyAnimState.Hurt:
                fps = enemyData.HurtFps;
                loop = false;
                return enemyData.HurtFrames != null && enemyData.HurtFrames.HasAnyFrame
                    ? enemyData.HurtFrames
                    : enemyData.IdleFrames;

            case MineEnemyAnimState.Dead:
                fps = enemyData.DeathFps;
                loop = false;
                return enemyData.DeathFrames != null && enemyData.DeathFrames.HasAnyFrame
                    ? enemyData.DeathFrames
                    : enemyData.HurtFrames;

            default:
                fps = enemyData.IdleFps;
                loop = true;
                return enemyData.IdleFrames;
        }
    }

    private IEnumerator FlashRoutine(Color flashColor, float duration)
    {
        if (spriteRenderer != null)
        {
            spriteRenderer.color = flashColor;
        }

        yield return new WaitForSeconds(duration);

        if (spriteRenderer != null)
        {
            spriteRenderer.color = hasExternalTint ? externalTint : baseTint;
        }

        flashCoroutine = null;
    }
}
