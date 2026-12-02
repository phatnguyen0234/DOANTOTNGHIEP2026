using UnityEngine;

// Chuồng gà / chuồng bò. Bãi quây phía trước là vùng con vật đi lại.
// Cầm con giống (gà con, bê con...) chuột phải vào bãi quây hoặc vào chuồng để thả - việc thả do RanchManager xử lý.
// Tay không chuột phải vào chuồng -> xem số con và số con đang đói.
public class AnimalHouse : MonoBehaviour, IInteractable
{
    // penRect lùi vào trong hàng rào ngần này ô (xem RanchBuilder.ConfigureHouse).
    private const float FenceInset = 1.35f;

    [SerializeField] private string houseId = "Coop";
    [SerializeField] private string displayName = "Chuồng gà";
    [SerializeField] private AnimalHome home = AnimalHome.Coop;
    [SerializeField, Min(1)] private int capacity = 10;
    [SerializeField] private FeedTrough trough;
    [Tooltip("Vùng bãi quây (toạ độ thế giới) cho con vật đi lại.")]
    [SerializeField] private Rect penRect = new Rect(0f, 0f, 6f, 4f);
    [SerializeField, Min(0.5f)] private float maxInteractDistance = 4f;

    public string HouseId => houseId;
    public string DisplayName => displayName;
    public AnimalHome Home => home;
    public int Capacity => capacity;
    public FeedTrough Trough => trough;
    public Rect PenRect => penRect;

    public string InteractionPrompt => displayName;

    public Vector2 RandomPointInPen()
    {
        return new Vector2(Random.Range(penRect.xMin, penRect.xMax), Random.Range(penRect.yMin, penRect.yMax));
    }

    // Điểm bấm có nằm trong bãi quây (tính tới hàng rào) hoặc trên toà chuồng không.
    public bool ContainsPlacementPoint(Vector2 point)
    {
        Rect fenced = new Rect(penRect.xMin - FenceInset, penRect.yMin - FenceInset,
            penRect.width + FenceInset * 2f, penRect.height + FenceInset * 2f);
        if (fenced.Contains(point)) return true;

        foreach (Collider2D col in GetComponents<Collider2D>())
        {
            if (col.OverlapPoint(point)) return true;
        }
        return false;
    }

    // Đưa điểm bấm vào trong vùng con vật đi lại (bấm lên hàng rào / toà chuồng thì thả ở mép bãi gần nhất).
    public Vector2 ClampToPen(Vector2 point)
    {
        return new Vector2(Mathf.Clamp(point.x, penRect.xMin, penRect.xMax - 0.01f),
                           Mathf.Clamp(point.y, penRect.yMin, penRect.yMax - 0.01f));
    }

    public bool CanInteract(GameObject interactor)
    {
        return interactor != null && Vector2.Distance(interactor.transform.position, ClosestPoint(interactor.transform.position)) <= maxInteractDistance;
    }

    public void Interact(GameObject interactor)
    {
        RanchManager ranch = RanchManager.Instance;
        if (ranch == null || ranch.IsHoldingAnimal) return;   // đang cầm con giống: RanchManager lo việc thả

        Vector3 textAt = transform.position + new Vector3(0f, 2.5f, 0f);
        int count = ranch.CountIn(houseId);
        int hungry = ranch.HungryIn(houseId);
        string state = count == 0 ? "" : (hungry > 0 ? $" - {hungry} con đang đói (ấn J để cho ăn)" : " - tất cả đã no");
        RanchFeedback.Text(textAt, $"{displayName}: {count}/{capacity} con{state}", hungry > 0 ? RanchFeedback.Warn : RanchFeedback.Info);
    }

    private Vector2 ClosestPoint(Vector2 from)
    {
        Collider2D col = GetComponent<Collider2D>();
        return col != null ? col.ClosestPoint(from) : (Vector2)transform.position;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.8f);
        Gizmos.DrawWireCube(penRect.center, penRect.size);
    }
}
