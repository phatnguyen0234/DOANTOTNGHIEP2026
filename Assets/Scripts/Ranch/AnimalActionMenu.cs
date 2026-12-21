using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// BF-19: right-click menu of a farm animal with two choices: feed, take out of the pen
/// (BF-20 removed petting: farm animals have no hearts).
/// The panel is designed in the Editor (built once by Tools > Map > Build Animal Menu, restyle freely);
/// this script only shows it above the selected animal, refreshes the labels and forwards the clicks.
/// It is local to each machine, like the ranch itself.
/// </summary>
public class AnimalActionMenu : MonoBehaviour
{
    public static AnimalActionMenu Instance { get; private set; }

    [Header("Panel")]
    [Tooltip("Root of the menu panel (Screen Space Overlay canvas child). Hidden while no animal is selected.")]
    [SerializeField] private RectTransform panel;
    [Tooltip("Title line: species name.")]
    [SerializeField] private TMP_Text titleText;
    [Tooltip("Small line under the title: grown up, or how many fed days until it grows up.")]
    [SerializeField] private TMP_Text statusText;

    [Header("Buttons")]
    [Tooltip("Feed with the held food, or the first matching food in the bag.")]
    [SerializeField] private Button feedButton;
    [SerializeField] private TMP_Text feedLabel;
    [Tooltip("Adults only: the animal becomes a live item in the bag (sell it in the shipping bin or place it back).")]
    [SerializeField] private Button takeOutButton;
    [SerializeField] private TMP_Text takeOutLabel;

    [Header("Behaviour")]
    [Tooltip("World offset above the animal's feet where the panel is anchored.")]
    [SerializeField] private float worldHeight = 1.3f;
    [Tooltip("The menu closes when the player is farther than this from the animal (world units).")]
    [SerializeField, Min(0.5f)] private float closeDistance = 3f;

    private FarmAnimal target;
    private GameObject interactor;
    private int openedFrame = -1;

    public bool IsOpen => target != null;

    private void Awake()
    {
        Instance = this;
        if (feedButton != null) feedButton.onClick.AddListener(OnFeed);
        if (takeOutButton != null) takeOutButton.onClick.AddListener(OnTakeOut);
        Close();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public void Open(FarmAnimal animal, GameObject who)
    {
        if (animal == null || who == null || panel == null) return;
        target = animal;
        interactor = who;
        openedFrame = Time.frameCount;
        panel.gameObject.SetActive(true);
        RefreshLabels();
        Place();
    }

    public void Close()
    {
        target = null;
        interactor = null;
        if (panel != null) panel.gameObject.SetActive(false);
    }

    private void LateUpdate()
    {
        if (panel == null || !panel.gameObject.activeSelf) return;
        if (ShouldClose())
        {
            Close();
            return;
        }
        RefreshLabels();
        Place();
    }

    private bool ShouldClose()
    {
        if (target == null || target.Record == null || interactor == null || !GameplayInputGate.CanRead) return true;
        if (Vector2.Distance(interactor.transform.position, target.transform.position) > closeDistance) return true;
        if (Input.GetKeyDown(KeyCode.Escape)) return true;
        if (Time.frameCount == openedFrame) return false;   // the right-click that opened it (or re-opened it on another animal)

        bool clickOutside = Input.GetMouseButtonDown(0) && !RectTransformUtility.RectangleContainsScreenPoint(panel, Input.mousePosition, null);
        return clickOutside || Input.GetMouseButtonDown(1);
    }

    private void Place()
    {
        Camera cam = Camera.main;
        if (cam == null || target == null) return;
        Vector3 screen = cam.WorldToScreenPoint(target.transform.position + Vector3.up * worldHeight);
        panel.position = new Vector3(screen.x, screen.y, 0f);
    }

    private void RefreshLabels()
    {
        if (target == null || target.Species == null) return;

        bool adult = target.IsAdult;
        bool canTakeOut = adult && target.Species.liveItem != null;
        if (titleText != null) titleText.text = target.Species.displayName;
        if (statusText != null)
        {
            string status = target.GrowthStatus;
            statusText.text = status.Length > 0 ? char.ToUpper(status[0]) + status.Substring(1) : status;
        }
        if (feedLabel != null) feedLabel.text = target.IsHungry ? "Cho ăn" : "Cho ăn (đã no)";
        if (feedButton != null) feedButton.interactable = target.IsHungry;
        if (takeOutLabel != null)
        {
            takeOutLabel.text = !adult ? "Lấy ra (còn nhỏ)"
                : canTakeOut ? $"Lấy ra khỏi chuồng ({target.Species.liveItem.SellPrice}đ)"
                : "Lấy ra khỏi chuồng";
        }
        if (takeOutButton != null) takeOutButton.interactable = canTakeOut;
    }

    private void OnFeed()
    {
        if (target != null) target.FeedFromInventory(interactor);
        Close();
    }

    private void OnTakeOut()
    {
        if (target != null && RanchManager.Instance != null) RanchManager.Instance.TakeOut(target);
        Close();
    }
}
