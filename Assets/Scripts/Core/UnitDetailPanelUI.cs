using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Shows player-facing details for either a spawned UnitLogic instance or raw UnitLogicDataSO.
/// </summary>
public class UnitDetailPanelUI : MonoBehaviour
{
    public static UnitDetailPanelUI Instance { get; private set; }

    [Header("Text Slots")]
    public Graphic nameText;
    public Graphic subtitleText;
    public Graphic traitsText;
    public Graphic statText;
    public Graphic runtimeText;
    public Graphic skillText;

    [Header("Visual Slots")]
    public Image iconImage;

    [Header("Controls")]
    public Button closeButton;
    public bool hideOnAwake = true;

    private CanvasGroup canvasGroup;
    private UnitLogic shownUnit;

    public static UnitDetailPanelUI ResolveInstance()
    {
        if (Instance != null)
        {
            return Instance;
        }

        Instance = FindObjectOfType<UnitDetailPanelUI>(true);
        return Instance;
    }

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }

        canvasGroup = GetComponent<CanvasGroup>();
        if (canvasGroup == null)
        {
            canvasGroup = gameObject.AddComponent<CanvasGroup>();
        }

        if (closeButton != null)
        {
            closeButton.onClick.RemoveListener(Hide);
            closeButton.onClick.AddListener(Hide);
        }

        if (hideOnAwake)
        {
            Hide();
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }

        if (closeButton != null)
        {
            closeButton.onClick.RemoveListener(Hide);
        }
    }

    public void Show(UnitLogic unit)
    {
        if (unit == null)
        {
            Hide();
            return;
        }

        shownUnit = unit;
        Refresh(unit.unitDataConfig, unit);
        ShowPanel();
    }

    public void Show(UnitLogicDataSO unitData)
    {
        if (unitData == null)
        {
            Hide();
            return;
        }

        shownUnit = null;
        Refresh(unitData, null);
        ShowPanel();
    }

    public void Hide()
    {
        shownUnit = null;
        if (canvasGroup != null)
        {
            canvasGroup.alpha = 0f;
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;
        }

        gameObject.SetActive(false);
    }

    public void RefreshIfShowing(UnitLogic unit)
    {
        if (unit == null || shownUnit != unit || !gameObject.activeInHierarchy)
        {
            return;
        }

        Refresh(unit.unitDataConfig, unit);
    }

    private void ShowPanel()
    {
        gameObject.SetActive(true);
        if (canvasGroup == null)
        {
            canvasGroup = GetComponent<CanvasGroup>();
            if (canvasGroup == null)
            {
                canvasGroup = gameObject.AddComponent<CanvasGroup>();
            }
        }

        if (canvasGroup != null)
        {
            canvasGroup.alpha = 1f;
            canvasGroup.interactable = true;
            canvasGroup.blocksRaycasts = true;
        }
    }

    private void Refresh(UnitLogicDataSO unitData, UnitLogic unit)
    {
        if (unitData == null && unit == null)
        {
            Hide();
            return;
        }

        UnitLogicDataSO displayData = unitData != null ? unitData : unit.unitDataConfig;
        string displayName = unit != null ? unit.GetDisplayName() : GetDataDisplayName(displayData);

        SetText(nameText, displayName);
        SetText(subtitleText, BuildSubtitle(displayData, unit));
        SetText(traitsText, BuildTraitsText(displayData, unit));
        SetText(statText, BuildStatsText(displayData, unit));
        SetText(runtimeText, BuildRuntimeText(unit));
        SetText(skillText, BuildSkillText(displayData));
        RefreshIcon(displayData);
    }

    private void RefreshIcon(UnitLogicDataSO unitData)
    {
        if (iconImage == null)
        {
            return;
        }

        Sprite sprite = unitData != null ? unitData.unitSprite : null;
        iconImage.sprite = sprite;
        iconImage.enabled = sprite != null;
    }

    private string BuildSubtitle(UnitLogicDataSO unitData, UnitLogic unit)
    {
        StringBuilder builder = new StringBuilder();
        if (unitData != null && !string.IsNullOrWhiteSpace(unitData.chessId))
        {
            AppendSeparated(builder, "ID " + unitData.chessId);
        }

        AppendSeparated(builder, "Tier " + GetTier(unitData, unit));
        AppendSeparated(builder, "Cost " + GetCost(unitData, unit));
        AppendSeparated(builder, "Price " + GetPrice(unitData, unit));
        AppendSeparated(builder, "Rare " + GetRare(unitData, unit));

        UnitFaction faction = unit != null ? unit.faction : ConvertFaction(unitData != null ? unitData.faction : 0);
        AppendSeparated(builder, faction.ToString());

        return builder.ToString();
    }

    private string BuildTraitsText(UnitLogicDataSO unitData, UnitLogic unit)
    {
        if (unitData != null && UnitDataManager.Instance != null)
        {
            return "Traits: " + UnitDataManager.Instance.GetUnitTraitDisplayNames(unitData);
        }

        if (unit != null && unit.RuntimeTraits != null && unit.RuntimeTraits.Count > 0)
        {
            string[] names = new string[unit.RuntimeTraits.Count];
            for (int i = 0; i < unit.RuntimeTraits.Count; i++)
            {
                TraitSO trait = unit.RuntimeTraits[i];
                names[i] = trait == null
                    ? string.Empty
                    : (string.IsNullOrWhiteSpace(trait.traitName) ? trait.name : trait.traitName);
            }

            return "Traits: " + string.Join(" / ", names);
        }

        return "Traits: None";
    }

    private string BuildStatsText(UnitLogicDataSO unitData, UnitLogic unit)
    {
        StringBuilder builder = new StringBuilder();
        builder.AppendLine("Core");
        builder.AppendLine("HP " + GetMaxHp(unitData, unit) + "  Armor " + GetArmor(unitData, unit) + "  Bayonet Armor " + GetBayonetArmor(unitData, unit));
        builder.AppendLine("Move " + FormatFloat(GetMoveSpeed(unitData, unit)) + "  Capture " + FormatFloat(GetCaptureSpeed(unitData, unit)) + "  Threat " + GetThreatValue(unitData, unit));
        builder.AppendLine();
        builder.AppendLine("Fire");
        builder.AppendLine("Damage " + FormatDamageComparedToBase(GetFireDamage(unitData, unit), GetBaseFireDamage(unitData), unit != null) + "  Range " + GetFireRange(unitData, unit) + "  Rate " + FormatFloat(GetFireRate(unitData, unit)));
        builder.AppendLine("Speed " + FormatFloat(GetFireSpeed(unitData, unit)) + "  Ammo " + GetMaxAmmo(unitData, unit) + "  Reload " + GetAmmoSpeed(unitData, unit));
        builder.AppendLine("Pen " + FormatPercent(GetFirePenPct(unitData, unit)) + " + " + FormatFloat(GetFirePenFlat(unitData, unit)) + "  AOE " + GetDamageAoe(unitData, unit));
        builder.AppendLine();
        builder.AppendLine("Bayonet");
        builder.AppendLine("Damage " + FormatDamageComparedToBase(GetBayonetDamage(unitData, unit), GetBaseBayonetDamage(unitData), unit != null) + "  Range " + GetBayonetRange(unitData, unit) + "  Speed " + FormatFloat(GetBayonetSpeed(unitData, unit)));
        builder.AppendLine("Pen " + FormatPercent(GetBayonetPenPct(unitData, unit)) + " + " + FormatFloat(GetBayonetPenFlat(unitData, unit)));
        builder.AppendLine();
        builder.AppendLine("Crit");
        builder.Append("Rate " + FormatPercent(GetCritRate(unitData, unit)) + "  Damage " + FormatFloat(GetCritDamage(unitData, unit)));
        return builder.ToString();
    }

    private string BuildRuntimeText(UnitLogic unit)
    {
        if (unit == null)
        {
            return "Runtime: preview data";
        }

        StringBuilder builder = new StringBuilder();
        builder.AppendLine("Runtime");
        builder.AppendLine("HP " + unit.CurrentHp + " / " + unit.MaxHp + "  Ammo " + unit.currentAmmo + " / " + unit.maxAmmo);
        builder.AppendLine("Mode " + (unit.isInBayonetMode ? "Bayonet" : "Fire") + "  Veteran " + YesNo(unit.IsVeteran) + "  Summoned " + YesNo(unit.IsSummoned));

        if (unit.HasGridPosition)
        {
            builder.AppendLine("Grid (" + unit.GridPosition.x + ", " + unit.GridPosition.y + ")");
        }

        builder.Append("Combat " + (unit.IsCombatEnabled ? "Enabled" : "Disabled"));
        return builder.ToString();
    }

    private string BuildSkillText(UnitLogicDataSO unitData)
    {
        if (unitData == null)
        {
            return "Skills: None";
        }

        StringBuilder builder = new StringBuilder();
        builder.Append("Skills: ");
        builder.Append(string.IsNullOrWhiteSpace(unitData.skillIds) ? "None" : unitData.skillIds.Trim());

        if (!string.IsNullOrWhiteSpace(unitData.bayonetId))
        {
            builder.AppendLine();
            builder.Append("Bayonet ID: " + unitData.bayonetId.Trim());
        }

        if (!string.IsNullOrWhiteSpace(unitData.bayonetCost))
        {
            builder.AppendLine();
            builder.Append("Bayonet Cost: " + unitData.bayonetCost.Trim());
        }

        return builder.ToString();
    }

    private static void SetText(Graphic textSlot, string value)
    {
        if (textSlot == null)
        {
            return;
        }

        Text legacyText = textSlot as Text;
        if (legacyText != null)
        {
            legacyText.text = value;
            return;
        }

        TMP_Text tmpText = textSlot as TMP_Text;
        if (tmpText != null)
        {
            tmpText.text = value;
        }
    }

    private static void AppendSeparated(StringBuilder builder, string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        if (builder.Length > 0)
        {
            builder.Append(" | ");
        }

        builder.Append(value);
    }

    private static string GetDataDisplayName(UnitLogicDataSO unitData)
    {
        if (unitData == null)
        {
            return "Unit";
        }

        if (!string.IsNullOrWhiteSpace(unitData.chessName))
        {
            return unitData.chessName;
        }

        return string.IsNullOrWhiteSpace(unitData.chessId) ? unitData.name : unitData.chessId;
    }

    private static UnitFaction ConvertFaction(int value)
    {
        return System.Enum.IsDefined(typeof(UnitFaction), value) ? (UnitFaction)value : UnitFaction.Neutral;
    }

    private static string FormatFloat(float value)
    {
        return value.ToString("0.##");
    }

    private static string FormatPercent(float value)
    {
        return (value * 100f).ToString("0.#") + "%";
    }

    private static string FormatDamageComparedToBase(int currentValue, int baseValue, bool isRuntimeUnit)
    {
        if (!isRuntimeUnit || currentValue == baseValue)
        {
            return currentValue.ToString();
        }

        string color = currentValue > baseValue ? "#00C853" : "#E53935";
        return "<color=" + color + ">" + currentValue + "</color>";
    }

    private static string YesNo(bool value)
    {
        return value ? "Yes" : "No";
    }

    private static int GetTier(UnitLogicDataSO data, UnitLogic unit) => unit != null ? unit.unitTier : Mathf.Max(1, data != null ? data.unitTier : 1);
    private static int GetCost(UnitLogicDataSO data, UnitLogic unit) => unit != null ? unit.unitCost : Mathf.Max(0, data != null ? data.unitCost : 0);
    private static int GetPrice(UnitLogicDataSO data, UnitLogic unit) => unit != null ? unit.unitPrice : Mathf.Max(0, data != null ? data.unitPrice : 0);
    private static int GetRare(UnitLogicDataSO data, UnitLogic unit) => unit != null ? unit.unitRare : Mathf.Max(0, data != null ? data.unitRare : 0);
    private static int GetMaxHp(UnitLogicDataSO data, UnitLogic unit) => unit != null ? unit.maxHp : Mathf.Max(1, data != null ? data.baseHp : 1);
    private static int GetArmor(UnitLogicDataSO data, UnitLogic unit) => unit != null ? unit.armor : Mathf.Max(0, data != null ? data.baseArmor : 0);
    private static int GetBayonetArmor(UnitLogicDataSO data, UnitLogic unit) => unit != null ? unit.bayonetArmor : Mathf.Max(0, data != null ? data.bayonetArmor : 0);
    private static float GetCritRate(UnitLogicDataSO data, UnitLogic unit) => unit != null ? unit.critRate : Mathf.Max(0f, data != null ? data.critRate : 0f);
    private static float GetCritDamage(UnitLogicDataSO data, UnitLogic unit) => unit != null ? unit.critDamage : Mathf.Max(0f, data != null ? data.critDamage : 0f);
    private static int GetFireDamage(UnitLogicDataSO data, UnitLogic unit) => unit != null ? unit.fireDamage : Mathf.Max(0, data != null ? data.fireDamage : 0);
    private static int GetBaseFireDamage(UnitLogicDataSO data) => Mathf.Max(0, data != null ? data.fireDamage : 0);
    private static float GetFireRate(UnitLogicDataSO data, UnitLogic unit) => unit != null ? unit.fireRate : Mathf.Max(0f, data != null ? data.fireRate : 0f);
    private static float GetFireSpeed(UnitLogicDataSO data, UnitLogic unit) => unit != null ? unit.fireSpeed : Mathf.Max(0.01f, data != null ? data.fireSpeed : 0.01f);
    private static int GetFireRange(UnitLogicDataSO data, UnitLogic unit) => unit != null ? unit.fireRange : Mathf.Max(0, data != null ? data.fireRange : 0);
    private static int GetMaxAmmo(UnitLogicDataSO data, UnitLogic unit) => unit != null ? unit.maxAmmo : Mathf.Max(0, data != null ? data.ammo : 0);
    private static int GetAmmoSpeed(UnitLogicDataSO data, UnitLogic unit) => unit != null ? unit.ammoSpeed : Mathf.Max(1, data != null ? data.ammoSpeed : 1);
    private static float GetFirePenPct(UnitLogicDataSO data, UnitLogic unit) => unit != null ? unit.firePenPct : Mathf.Max(0f, data != null ? data.firePenPct : 0f);
    private static float GetFirePenFlat(UnitLogicDataSO data, UnitLogic unit) => unit != null ? unit.firePenFlat : Mathf.Max(0f, data != null ? data.firePenFlat : 0f);
    private static int GetDamageAoe(UnitLogicDataSO data, UnitLogic unit) => unit != null ? unit.damageAoe : Mathf.Max(0, data != null ? data.damageAoe : 0);
    private static int GetBayonetDamage(UnitLogicDataSO data, UnitLogic unit) => unit != null ? unit.bayonetDamage : Mathf.Max(0, data != null ? data.bayonetDamage : 0);
    private static int GetBaseBayonetDamage(UnitLogicDataSO data) => Mathf.Max(0, data != null ? data.bayonetDamage : 0);
    private static float GetBayonetSpeed(UnitLogicDataSO data, UnitLogic unit) => unit != null ? unit.bayonetSpeed : Mathf.Max(0.01f, data != null ? data.bayonetSpeed : 0.01f);
    private static int GetBayonetRange(UnitLogicDataSO data, UnitLogic unit) => unit != null ? unit.bayonetRange : Mathf.Max(0, data != null ? data.bayonetRange : 0);
    private static float GetBayonetPenPct(UnitLogicDataSO data, UnitLogic unit) => unit != null ? unit.bayonetPenPct : Mathf.Max(0f, data != null ? data.bayonetPenPct : 0f);
    private static float GetBayonetPenFlat(UnitLogicDataSO data, UnitLogic unit) => unit != null ? unit.bayonetPenFlat : Mathf.Max(0f, data != null ? data.bayonetPenFlat : 0f);
    private static float GetMoveSpeed(UnitLogicDataSO data, UnitLogic unit) => unit != null ? unit.moveSpeed : Mathf.Max(0f, data != null ? data.moveSpeed : 0f);
    private static float GetCaptureSpeed(UnitLogicDataSO data, UnitLogic unit) => unit != null ? unit.captureSpeed : Mathf.Max(0f, data != null ? data.captureSpeed : 0f);
    private static int GetThreatValue(UnitLogicDataSO data, UnitLogic unit) => unit != null ? unit.threatValue : Mathf.Max(0, data != null ? data.threatValue : 0);
}
