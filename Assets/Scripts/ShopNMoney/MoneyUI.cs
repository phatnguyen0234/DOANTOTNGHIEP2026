using TMPro;
using Unity.Netcode;
using UnityEngine;

public class MoneyUI : MonoBehaviour
{
    [SerializeField] private PlayerMoney playerMoney;
    [SerializeField] private TextMeshProUGUI moneyText;

    // [MP-HOOK] Lazy rebind state so MoneyUI binds to spawned local Player_Network(Clone)
    private bool _isBound;
    private float _rebindTimer;
    private const float RebindInterval = 0.25f;

    private void OnEnable()
    {
        PlayerMoney.OnMoneyChanged += UpdateMoneyDisplay;
        TryBindPlayerMoney();
    }

    private void Start()
    {
        TryBindPlayerMoney();
    }

    private void Update()
    {
        if (_isBound)
        {
            // [MP-HOOK] Rebind if bound PlayerMoney is despawned or deactivated
            if (playerMoney == null || !playerMoney.gameObject.activeInHierarchy)
            {
                _isBound = false;
                _rebindTimer = 0f;
            }
            return;
        }

        _rebindTimer -= Time.unscaledDeltaTime;
        if (_rebindTimer <= 0f)
        {
            _rebindTimer = RebindInterval;
            TryBindPlayerMoney();
        }
    }

    private void OnDisable()
    {
        PlayerMoney.OnMoneyChanged -= UpdateMoneyDisplay;
        _isBound = false;
    }

    // [MP-HOOK] Resolve active local PlayerMoney (ignoring inactive legacy Player and remote avatars)
    private void TryBindPlayerMoney()
    {
        bool isNetListening = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
        if (playerMoney == null || !playerMoney.gameObject.activeInHierarchy || (isNetListening && !playerMoney.IsOwner))
        {
            playerMoney = ResolveLocalPlayerMoney(isNetListening);
        }

        if (playerMoney != null && playerMoney.gameObject.activeInHierarchy)
        {
            UpdateMoneyDisplay(playerMoney.CurrentMoney);
            _isBound = true;
        }
    }

    private PlayerMoney ResolveLocalPlayerMoney(bool isNetListening)
    {
        if (PlayerMoney.Instance != null && PlayerMoney.Instance.gameObject.activeInHierarchy)
        {
            return PlayerMoney.Instance;
        }

        if (!isNetListening)
        {
            return FindFirstObjectByType<PlayerMoney>();
        }

        return null;
    }

    private void UpdateMoneyDisplay(int currentMoney)
    {
        if (moneyText != null)
        {
            moneyText.text = currentMoney.ToString() + " G";
        }
    }
}