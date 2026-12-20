using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Panel Nhân vật & 6 ô Trang bị nằm trong prefab độc lập CharacterScreen.prefab (được UIManager mở cùng InventoryScreen khi nhấn Esc/Tab).
// Bao gồm 6 ô EquipmentSlotUI và phần tóm tắt nhanh (HP, thể lực, vũ khí, 8 chỉ số chính + Breakdown Tooltip).
public class CharacterInventoryPanel : MonoBehaviour
{
    [Header("Equipment (6 Slots + Quick Summary)")]
    [SerializeField] private List<EquipmentSlotUI> equipmentSlots = new List<EquipmentSlotUI>();
    [SerializeField] private TMP_Text resourceSummaryText;
    [SerializeField] private TMP_Text weaponSummaryText;
    [SerializeField] private Transform quickStatsContainer;
    [SerializeField] private CharacterStatRowUI statRowPrefab;

    private readonly List<CharacterStatRowUI> quickRows = new List<CharacterStatRowUI>();

    private CharacterStats characterStats;
    private EquipmentSystem equipmentSystem;
    private PlayerHealth playerHealth;
    private PlayerStamina playerStamina;
    private HotbarController hotbarController;

    public IReadOnlyList<EquipmentSlotUI> EquipmentSlots => equipmentSlots;
    public int QuickRowCount => quickRows.Count;
    public string CurrentResourceSummaryText => resourceSummaryText != null ? resourceSummaryText.text : string.Empty;
    public string CurrentWeaponSummaryText => weaponSummaryText != null ? weaponSummaryText.text : string.Empty;

    public void ConfigureReferences(
        List<EquipmentSlotUI> slots,
        TMP_Text resSummary,
        TMP_Text wepSummary,
        Transform quickContainer,
        CharacterStatRowUI rowPrefab = null)
    {
        equipmentSlots = slots ?? new List<EquipmentSlotUI>();
        resourceSummaryText = resSummary;
        weaponSummaryText = wepSummary;
        quickStatsContainer = quickContainer;
        statRowPrefab = rowPrefab;
    }

    private void OnEnable()
    {
        ResolveAndSubscribe();
        RefreshAll();
    }

    private void OnDisable()
    {
        UnsubscribeAll();
    }

    private void OnDestroy()
    {
        UnsubscribeAll();
    }

    public void BindDependencies(
        CharacterStats stats,
        EquipmentSystem equipment,
        PlayerHealth health = null,
        PlayerStamina stamina = null,
        HotbarController hotbar = null)
    {
        UnsubscribeAll();
        characterStats = stats;
        equipmentSystem = equipment;
        playerHealth = health;
        playerStamina = stamina;
        hotbarController = hotbar;
        ResolveAndSubscribe();
        RefreshAll();
    }

    public void RefreshAll()
    {
        ResolveDependencies();
        RefreshEquipmentSlots();
        RefreshQuickSummary();
    }

    private void ResolveDependencies()
    {
        if (characterStats == null) characterStats = CharacterStats.Instance;
        if (characterStats == null && PlayerMovement.instance != null)
        {
            characterStats = PlayerMovement.instance.GetComponent<CharacterStats>();
        }

        if (equipmentSystem == null) equipmentSystem = EquipmentSystem.Instance;
        if (equipmentSystem == null && PlayerMovement.instance != null)
        {
            equipmentSystem = PlayerMovement.instance.GetComponent<EquipmentSystem>();
        }

        if (playerHealth == null) playerHealth = PlayerHealth.Instance;
        if (playerHealth == null && PlayerMovement.instance != null)
        {
            playerHealth = PlayerMovement.instance.GetComponent<PlayerHealth>();
        }

        if (playerStamina == null) playerStamina = PlayerStamina.Instance;
        if (playerStamina == null && PlayerMovement.instance != null)
        {
            playerStamina = PlayerMovement.instance.GetComponent<PlayerStamina>();
        }

        if (hotbarController == null)
        {
            hotbarController = FindAnyObjectByType<HotbarController>(FindObjectsInactive.Include);
        }
    }

    private void ResolveAndSubscribe()
    {
        ResolveDependencies();

        if (characterStats != null)
        {
            characterStats.OnStatsBatchChanged -= HandleStatsChanged;
            characterStats.OnStatsBatchChanged += HandleStatsChanged;
        }

        if (equipmentSystem != null)
        {
            equipmentSystem.OnEquipmentChanged -= HandleEquipmentChanged;
            equipmentSystem.OnEquipmentChanged += HandleEquipmentChanged;
            equipmentSystem.OnEquipmentReloaded -= HandleEquipmentReloaded;
            equipmentSystem.OnEquipmentReloaded += HandleEquipmentReloaded;
            equipmentSystem.OnEquipmentActionFailed -= HandleEquipmentActionFailed;
            equipmentSystem.OnEquipmentActionFailed += HandleEquipmentActionFailed;
        }

        if (playerHealth != null)
        {
            playerHealth.OnHealthChanged -= HandleHealthChanged;
            playerHealth.OnHealthChanged += HandleHealthChanged;
        }

        PlayerStamina.onStaminaChanged -= HandleStaminaChanged;
        PlayerStamina.onStaminaChanged += HandleStaminaChanged;

        if (hotbarController != null)
        {
            hotbarController.OnSelectedSlotChanged -= HandleSelectedSlotChanged;
            hotbarController.OnSelectedSlotChanged += HandleSelectedSlotChanged;
        }
    }

    private void UnsubscribeAll()
    {
        if (characterStats != null)
        {
            characterStats.OnStatsBatchChanged -= HandleStatsChanged;
        }

        if (equipmentSystem != null)
        {
            equipmentSystem.OnEquipmentChanged -= HandleEquipmentChanged;
            equipmentSystem.OnEquipmentReloaded -= HandleEquipmentReloaded;
            equipmentSystem.OnEquipmentActionFailed -= HandleEquipmentActionFailed;
        }

        if (playerHealth != null)
        {
            playerHealth.OnHealthChanged -= HandleHealthChanged;
        }

        PlayerStamina.onStaminaChanged -= HandleStaminaChanged;

        if (hotbarController != null)
        {
            hotbarController.OnSelectedSlotChanged -= HandleSelectedSlotChanged;
        }
    }

    private void HandleStatsChanged() => RefreshAll();
    private void HandleEquipmentChanged(EquipmentSlotType slot, ItemData oldItem, ItemData newItem) => RefreshAll();
    private void HandleEquipmentReloaded() => RefreshAll();
    private void HandleEquipmentActionFailed(string message)
    {
        if (string.IsNullOrEmpty(message)) return;
        if (MineToastUI.Instance != null)
        {
            MineToastUI.Instance.ShowToast(message, MineToastType.Warn);
            return;
        }
        if (PlayerMovement.instance != null)
        {
            RanchFeedback.Text(PlayerMovement.instance.transform.position, message, RanchFeedback.Warn);
        }
        else
        {
            Debug.LogWarning($"[CharacterInventoryPanel] {message}");
        }
    }
    private void HandleHealthChanged(int cur, int max) => RefreshQuickSummary();
    private void HandleStaminaChanged(float cur, float max) => RefreshQuickSummary();
    private void HandleSelectedSlotChanged(int index) => RefreshQuickSummary();

    private void RefreshEquipmentSlots()
    {
        if (equipmentSlots == null) return;

        for (int i = 0; i < equipmentSlots.Count; i++)
        {
            EquipmentSlotUI slotUI = equipmentSlots[i];
            if (slotUI == null) continue;

            ItemData item = equipmentSystem != null ? equipmentSystem.GetEquippedItem(slotUI.SlotType) : null;
            slotUI.Refresh(item);
        }
    }

    private void RefreshQuickSummary()
    {
        int curHp = playerHealth != null ? playerHealth.CurrentHp : Mathf.RoundToInt(GetStat(StatType.MaxHealth, 100f));
        int maxHp = playerHealth != null ? playerHealth.MaxHp : Mathf.RoundToInt(GetStat(StatType.MaxHealth, 100f));
        int curSta = playerStamina != null ? Mathf.RoundToInt(playerStamina.CurrentStamina) : Mathf.RoundToInt(GetStat(StatType.MaxStamina, 270f));
        int maxSta = playerStamina != null ? Mathf.RoundToInt(playerStamina.Max) : Mathf.RoundToInt(GetStat(StatType.MaxStamina, 270f));

        if (resourceSummaryText != null)
        {
            resourceSummaryText.text = $"<color=#FF7A7A>HP: {curHp}/{maxHp}</color>   |   <color=#80E580>Thể lực: {curSta}/{maxSta}</color>";
        }

        ItemData heldItem = GetHeldHotbarItem();
        ResolvedAttackProfile attack = CombatStatResolver.Resolve(heldItem, characterStats);
        ResolvedMiningProfile mining = MiningStatResolver.Resolve(
            heldItem != null && heldItem.ToolType == ToolType.Pickaxe ? heldItem : null,
            characterStats);

        if (weaponSummaryText != null)
        {
            string heldLabel = heldItem != null ? heldItem.ItemName : "Tay không";
            weaponSummaryText.text = $"Đang cầm: <color=#FFD580>{heldLabel}</color>  •  DPS: <b>{attack.TheoreticalDps:0.0}</b>";
        }

        if (quickStatsContainer == null) return;

        EnsureRowPool(quickStatsContainer, quickRows, 8);

        BindStatRow(quickRows[0], "Máu tối đa", $"{maxHp}", BuildBreakdownTooltip(StatType.MaxHealth));
        BindStatRow(quickRows[1], "Sát thương", $"{attack.FinalDamage}", BuildCombatDamageTooltip(attack));
        BindStatRow(quickRows[2], "Phòng thủ", $"{Mathf.RoundToInt(GetStat(StatType.Defense, 0f))}", BuildDefenseTooltip());
        BindStatRow(quickRows[3], "Chí mạng", $"{Mathf.RoundToInt(attack.CritChance * 100f)}%", BuildCritTooltip(attack));
        BindStatRow(quickRows[4], "Tốc đánh", $"{attack.AttacksPerSecond:0.00}/s", BuildBreakdownTooltip(StatType.AttackSpeed));
        BindStatRow(quickRows[5], "Đào quặng", $"{mining.MiningDamage}", BuildMiningTooltip(mining));
        BindStatRow(quickRows[6], "Tốc độ", $"{GetStat(StatType.MoveSpeed, 8f):0.0}", BuildBreakdownTooltip(StatType.MoveSpeed));
        BindStatRow(quickRows[7], "May mắn", $"{Mathf.RoundToInt(GetStat(StatType.Luck, 0f) * 100f)}%", BuildBreakdownTooltip(StatType.Luck));
    }

    private ItemData GetHeldHotbarItem()
    {
        if (hotbarController == null) return null;
        InventorySlot slot = hotbarController.SelectedSlot;
        return slot != null && !slot.IsEmpty() ? slot.ItemData : null;
    }

    private float GetStat(StatType type, float fallback)
    {
        return characterStats != null ? characterStats.GetValue(type) : fallback;
    }

    private string BuildBreakdownTooltip(StatType statType)
    {
        if (characterStats == null) return statType.ToString();
        StatBreakdown breakdown = characterStats.GetStatBreakdown(statType);
        StatDefinition def = characterStats.GetDefinition(statType);
        return breakdown.BuildTooltipText(def);
    }

    private string BuildCombatDamageTooltip(ResolvedAttackProfile attack)
    {
        float atkBonus = GetStat(StatType.AttackBonus, 0f);
        float dmgMult = GetStat(StatType.DamageMultiplier, 1f);
        return $"<b>Sát thương ({attack.WeaponDisplayName})</b>\n<size=85%>Vũ khí gốc: {attack.BaseWeaponDamage}\nCộng thêm nhân vật: +{Mathf.RoundToInt(atkBonus)}\nHệ số sát thương: x{dmgMult:0.##}\n<color=#FFD580><b>Tổng: {attack.FinalDamage} (DPS: {attack.TheoreticalDps:0.0})</b></color></size>";
    }

    private string BuildCritTooltip(ResolvedAttackProfile attack)
    {
        float bonus = GetStat(StatType.CriticalChanceBonus, 0f);
        return $"<b>Chí mạng</b>\n<size=85%>Tỉ lệ tổng: {Mathf.RoundToInt(attack.CritChance * 100f)}% (Tối đa 50%)\nBổ trợ nhân vật: +{Mathf.RoundToInt(bonus * 100f)}%\nHệ số sát thương chí mạng: x{attack.CritMultiplier:0.##}</size>";
    }

    private string BuildDefenseTooltip()
    {
        float def = GetStat(StatType.Defense, 0f);
        float reduction = StatCalculator.CalculateDefenseReduction(def);
        return BuildBreakdownTooltip(StatType.Defense) + $"\n<size=85%><color=#9EE6FF>Giảm sát thương nhận vào: {reduction * 100f:0.0}% (tối đa 75%)</color></size>";
    }

    private string BuildMiningTooltip(ResolvedMiningProfile mining)
    {
        float miningPowerBonus = GetStat(StatType.MiningPowerBonus, 0f);
        float miningSpeed = GetStat(StatType.MiningSpeed, 1f);
        float yieldBonus = GetStat(StatType.MiningYieldBonus, 0f);
        return $"<b>Khai thác ({mining.ToolDisplayName})</b>\n<size=85%>Sức đào công cụ gốc: {mining.BaseToolPower}\nCộng thêm nhân vật: +{Mathf.FloorToInt(miningPowerBonus)}\nTốc độ đào: {Mathf.RoundToInt(miningSpeed * 100f)}% (Cooldown: {mining.Cooldown:0.00}s)\nTỉ lệ thêm quặng: +{Mathf.RoundToInt(yieldBonus * 100f)}%\n<color=#FFD580><b>Sát thương lên đá: {mining.MiningDamage}</b></color></size>";
    }

    private void BindStatRow(CharacterStatRowUI row, string label, string value, string tooltip)
    {
        if (row == null) return;
        row.gameObject.SetActive(true);
        row.Bind(label, value, tooltip);
    }

    private void EnsureRowPool(Transform container, List<CharacterStatRowUI> pool, int requiredCount)
    {
        // Thu thập các row đã tạo sẵn trong prefab nếu pool đang trống
        if (pool.Count == 0)
        {
            for (int i = 0; i < container.childCount; i++)
            {
                if (container.GetChild(i).TryGetComponent<CharacterStatRowUI>(out CharacterStatRowUI existing))
                {
                    pool.Add(existing);
                }
            }
        }

        TMP_FontAsset sharedFont = resourceSummaryText != null ? resourceSummaryText.font : null;
        Material sharedMaterial = resourceSummaryText != null ? resourceSummaryText.fontSharedMaterial : null;
        while (pool.Count < requiredCount)
        {
            CharacterStatRowUI created = statRowPrefab != null
                ? Instantiate(statRowPrefab, container)
                : CreateRuntimeStatRow(container, $"StatRow_{pool.Count}", sharedFont, sharedMaterial);
            pool.Add(created);
        }

        for (int i = requiredCount; i < pool.Count; i++)
        {
            if (pool[i] != null) pool[i].gameObject.SetActive(false);
        }
    }

    private static CharacterStatRowUI CreateRuntimeStatRow(Transform parent, string name, TMP_FontAsset sharedFont = null, Material sharedMaterial = null)
    {
        GameObject rowObj = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(CharacterStatRowUI));
        rowObj.transform.SetParent(parent, false);

        Image bg = rowObj.GetComponent<Image>();
        bg.color = new Color(0.12f, 0.10f, 0.08f, 0.72f);

        HorizontalLayoutGroup layout = rowObj.GetComponent<HorizontalLayoutGroup>();
        layout.padding = new RectOffset(8, 8, 3, 3);
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = true;

        LayoutElement le = rowObj.AddComponent<LayoutElement>();
        le.minHeight = 24f;
        le.preferredHeight = 26f;

        GameObject labelObj = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        labelObj.transform.SetParent(rowObj.transform, false);
        TextMeshProUGUI labelTmp = labelObj.GetComponent<TextMeshProUGUI>();
        if (sharedFont != null) labelTmp.font = sharedFont;
        if (sharedMaterial != null) labelTmp.fontSharedMaterial = sharedMaterial;
        labelTmp.fontSize = 15f;
        labelTmp.fontStyle = FontStyles.Normal;
        labelTmp.alignment = TextAlignmentOptions.MidlineLeft;
        labelTmp.color = Color.white;
        labelTmp.raycastTarget = false;

        GameObject valueObj = new GameObject("Value", typeof(RectTransform), typeof(TextMeshProUGUI));
        valueObj.transform.SetParent(rowObj.transform, false);
        TextMeshProUGUI valueTmp = valueObj.GetComponent<TextMeshProUGUI>();
        if (sharedFont != null) valueTmp.font = sharedFont;
        if (sharedMaterial != null) valueTmp.fontSharedMaterial = sharedMaterial;
        valueTmp.fontSize = 15f;
        valueTmp.fontStyle = FontStyles.Normal;
        valueTmp.alignment = TextAlignmentOptions.MidlineRight;
        valueTmp.color = Color.white;
        valueTmp.raycastTarget = false;

        CharacterStatRowUI rowUI = rowObj.GetComponent<CharacterStatRowUI>();
        rowUI.Configure(labelTmp, valueTmp);
        return rowUI;
    }
}
