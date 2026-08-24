using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Renders the battlefield-only status readout for a Chess Piece.
/// Layout is authored on the base unit prefab; this script only supplies live values.
/// </summary>
[RequireComponent(typeof(UnitLogic))]
public sealed class ChessPieceStatusBarUI : MonoBehaviour
{
    private static readonly HashSet<string> warnedConfigurationKeys = new HashSet<string>();

    [Header("Status Bar Root")]
    [SerializeField] private Canvas statusCanvas;
    [SerializeField] private int sortingOrderOffset = 20;

    [Header("Health")]
    [SerializeField] private Image healthFillImage;
    [SerializeField] private Color playerHealthColor = new Color(0.2f, 0.85f, 0.35f, 1f);
    [SerializeField] private Color enemyHealthColor = new Color(0.9f, 0.24f, 0.22f, 1f);
    [SerializeField] private Color neutralHealthColor = new Color(0.95f, 0.75f, 0.18f, 1f);

    [Header("Shield")]
    [SerializeField] private Image shieldFillImage;
    [SerializeField] private Graphic shieldValueText;
    [SerializeField] private Color shieldColor = new Color(0.18f, 0.78f, 1f, 0.62f);

    [Header("Status Icons")]
    [SerializeField] private Image starTierIcon;
    [SerializeField] private Sprite oneStarSprite;
    [SerializeField] private Sprite twoStarSprite;
    [SerializeField] private Sprite threeStarSprite;
    [SerializeField] private Image attackModeIcon;
    [SerializeField] private Sprite fireModeSprite;
    [SerializeField] private Sprite bayonetModeSprite;

    [Header("Ammunition")]
    [Tooltip("Accepts either a legacy Text component or a TextMeshPro text component.")]
    [SerializeField] private Graphic currentAmmoText;

    private UnitLogic unit;
    private SpriteRenderer unitSpriteRenderer;
    private bool isVisible;

    private void Awake()
    {
        unit = GetComponent<UnitLogic>();
        unitSpriteRenderer = GetComponent<SpriteRenderer>();
        ValidateConfiguration();
        ConfigureHealthFill();
        ConfigureShieldFill();
        ConfigureStatusCanvas();
        RefreshNow();
    }

    private void OnEnable()
    {
        RefreshNow();
    }

    private void Update()
    {
        RefreshNow();
    }

    [ContextMenu("Refresh Status Bar")]
    public void RefreshNow()
    {
        if (unit == null)
        {
            unit = GetComponent<UnitLogic>();
        }

        if (unit == null)
        {
            SetVisible(false);
            WarnOnce("unit-logic", "Missing UnitLogic; the status bar cannot read Chess Piece state.");
            return;
        }

        if (statusCanvas == null)
        {
            WarnOnce("status-canvas", "Assign a child World Space Canvas to Status Canvas.");
            return;
        }

        if (statusCanvas.gameObject == gameObject)
        {
            WarnOnce("status-canvas-child", "Status Canvas must be on a child object, not on the Chess Piece root.");
            return;
        }

        bool shouldShow = ShouldShowStatusBar();
        SetVisible(shouldShow);
        if (!shouldShow)
        {
            return;
        }

        RefreshHealth();
        RefreshShield();
        RefreshStarTier();
        RefreshAttackMode();
        RefreshCurrentAmmo();
        RefreshSortingOrder();
    }

    private bool ShouldShowStatusBar()
    {
        GridManager gridManager = GridManager.Instance;
        if (gridManager == null || gridManager.battlefieldContainer == null || transform.parent != gridManager.battlefieldContainer)
        {
            return false;
        }

        GameFlowManager flowManager = GameFlowManager.Instance;
        if (flowManager == null)
        {
            return false;
        }

        if (flowManager.CurrentState == GameState.Battle)
        {
            return true;
        }

        return unit.faction == UnitFaction.Player && flowManager.CurrentState == GameState.Deployment;
    }

    private void RefreshHealth()
    {
        if (healthFillImage == null)
        {
            WarnOnce("health-fill", "Assign the Image used as the Health Bar fill.");
            return;
        }

        healthFillImage.fillAmount = Mathf.Clamp01((float)unit.CurrentHp / Mathf.Max(1, unit.MaxHp));
        healthFillImage.color = GetHealthColor(unit.faction);
    }

    private void RefreshShield()
    {
        int shieldAmount = unit.TemporaryShield;
        bool hasShield = shieldAmount > 0;
        if (shieldFillImage == null)
        {
            if (hasShield)
            {
                WarnOnce("shield-fill", "Assign the Image used as the Shield overlay fill.");
            }
        }
        else
        {
            shieldFillImage.enabled = hasShield;
            if (hasShield)
            {
                shieldFillImage.fillAmount = Mathf.Clamp01((float)shieldAmount / Mathf.Max(1, unit.MaxHp));
                shieldFillImage.color = shieldColor;
            }
        }

        if (shieldValueText == null)
        {
            if (hasShield)
            {
                WarnOnce("shield-value-text", "Assign a legacy Text or TextMeshPro text component for the Shield value.");
            }

            return;
        }

        shieldValueText.enabled = hasShield;
        if (hasShield && !TrySetText(shieldValueText, shieldAmount.ToString()))
        {
            WarnOnce("shield-value-text-type", "Shield Value must reference a legacy Text or TextMeshPro text component.");
        }
    }

    private void RefreshStarTier()
    {
        Sprite tierSprite = GetTierSprite(unit.StarLevel);
        SetIcon(
            starTierIcon,
            tierSprite,
            "star-tier-icon-slot",
            "Assign the Image slot used for the Chess Piece Star Tier icon.",
            "star-tier-" + Mathf.Clamp(unit.StarLevel, 1, 3),
            "Assign the matching Chess Piece Star Tier sprite.");
    }

    private void RefreshAttackMode()
    {
        Sprite modeSprite = unit.isInBayonetMode ? bayonetModeSprite : fireModeSprite;
        string modeKey = unit.isInBayonetMode ? "bayonet-mode" : "fire-mode";
        string message = unit.isInBayonetMode
            ? "Assign the Bayonet Mode sprite."
            : "Assign the Fire Mode sprite.";
        SetIcon(
            attackModeIcon,
            modeSprite,
            "attack-mode-icon-slot",
            "Assign the Image slot used for the attack-mode icon.",
            modeKey,
            message);
    }

    private void RefreshCurrentAmmo()
    {
        if (currentAmmoText == null)
        {
            WarnOnce("current-ammo-text", "Assign a legacy Text or TextMeshPro text component for Current Ammunition.");
            return;
        }

        if (!TrySetText(currentAmmoText, unit.currentAmmo.ToString()))
        {
            WarnOnce("current-ammo-text-type", "Current Ammunition must reference a legacy Text or TextMeshPro text component.");
        }
    }

    private void RefreshSortingOrder()
    {
        if (statusCanvas == null)
        {
            return;
        }

        statusCanvas.overrideSorting = true;
        statusCanvas.sortingOrder = (unitSpriteRenderer != null ? unitSpriteRenderer.sortingOrder : 0) + sortingOrderOffset;
    }

    private void ConfigureHealthFill()
    {
        if (healthFillImage == null)
        {
            return;
        }

        healthFillImage.type = Image.Type.Filled;
        healthFillImage.fillMethod = Image.FillMethod.Horizontal;
        healthFillImage.fillOrigin = (int)Image.OriginHorizontal.Left;
    }

    private void ConfigureShieldFill()
    {
        if (shieldFillImage == null)
        {
            return;
        }

        shieldFillImage.type = Image.Type.Filled;
        shieldFillImage.fillMethod = Image.FillMethod.Horizontal;
        shieldFillImage.fillOrigin = (int)Image.OriginHorizontal.Left;
    }

    private void ValidateConfiguration()
    {
        if (statusCanvas == null)
        {
            WarnOnce("status-canvas", "Assign a child World Space Canvas to Status Canvas.");
        }
        else if (statusCanvas.gameObject == gameObject)
        {
            WarnOnce("status-canvas-child", "Status Canvas must be on a child object, not on the Chess Piece root.");
        }

        if (healthFillImage == null)
        {
            WarnOnce("health-fill", "Assign the Image used as the Health Bar fill.");
        }

        if (shieldFillImage == null)
        {
            WarnOnce("shield-fill", "Assign the Image used as the Shield overlay fill.");
        }

        if (shieldValueText == null)
        {
            WarnOnce("shield-value-text", "Assign a legacy Text or TextMeshPro text component for the Shield value.");
        }

        if (starTierIcon == null)
        {
            WarnOnce("star-tier-icon-slot", "Assign the Image slot used for the Chess Piece Star Tier icon.");
        }

        if (oneStarSprite == null)
        {
            WarnOnce("star-tier-1", "Assign the 1-star Chess Piece Star Tier sprite.");
        }

        if (twoStarSprite == null)
        {
            WarnOnce("star-tier-2", "Assign the 2-star Chess Piece Star Tier sprite.");
        }

        if (threeStarSprite == null)
        {
            WarnOnce("star-tier-3", "Assign the 3-star Chess Piece Star Tier sprite.");
        }

        if (attackModeIcon == null)
        {
            WarnOnce("attack-mode-icon-slot", "Assign the Image slot used for the attack-mode icon.");
        }

        if (fireModeSprite == null)
        {
            WarnOnce("fire-mode", "Assign the Fire Mode sprite.");
        }

        if (bayonetModeSprite == null)
        {
            WarnOnce("bayonet-mode", "Assign the Bayonet Mode sprite.");
        }

        if (currentAmmoText == null)
        {
            WarnOnce("current-ammo-text", "Assign a legacy Text or TextMeshPro text component for Current Ammunition.");
        }
    }

    private void ConfigureStatusCanvas()
    {
        if (statusCanvas == null)
        {
            return;
        }

        if (statusCanvas.renderMode != RenderMode.WorldSpace)
        {
            WarnOnce("status-canvas-render-mode", "Status Canvas should use World Space render mode.");
        }

        Graphic[] graphics = statusCanvas.GetComponentsInChildren<Graphic>(true);
        for (int i = 0; i < graphics.Length; i++)
        {
            if (graphics[i] != null)
            {
                graphics[i].raycastTarget = false;
            }
        }
    }

    private void SetVisible(bool visible)
    {
        if (statusCanvas == null || (isVisible == visible && statusCanvas.gameObject.activeSelf == visible))
        {
            return;
        }

        isVisible = visible;
        statusCanvas.gameObject.SetActive(visible);
    }

    private Sprite GetTierSprite(int tier)
    {
        switch (Mathf.Clamp(tier, 1, 3))
        {
            case 2:
                return twoStarSprite;
            case 3:
                return threeStarSprite;
            default:
                return oneStarSprite;
        }
    }

    private Color GetHealthColor(UnitFaction faction)
    {
        switch (faction)
        {
            case UnitFaction.Player:
                return playerHealthColor;
            case UnitFaction.Enemy:
                return enemyHealthColor;
            default:
                return neutralHealthColor;
        }
    }

    private void SetIcon(
        Image target,
        Sprite sprite,
        string slotWarningKey,
        string slotWarningMessage,
        string spriteWarningKey,
        string spriteWarningMessage)
    {
        if (target == null)
        {
            WarnOnce(slotWarningKey, slotWarningMessage);
            return;
        }

        target.sprite = sprite;
        target.enabled = sprite != null;
        if (sprite == null)
        {
            WarnOnce(spriteWarningKey, spriteWarningMessage);
        }
    }

    private static bool TrySetText(Graphic target, string value)
    {
        Text legacyText = target as Text;
        if (legacyText != null)
        {
            legacyText.text = value;
            return true;
        }

        TMP_Text tmpText = target as TMP_Text;
        if (tmpText != null)
        {
            tmpText.text = value;
            return true;
        }

        return false;
    }

    private void WarnOnce(string key, string message)
    {
        if (!warnedConfigurationKeys.Add(key))
        {
            return;
        }

        Debug.LogWarning("[Chess Piece Status Bar] " + message, this);
    }
}
