using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// References the editable visual elements of one shop card prefab.
/// ShopSlotUI owns the live data; this component only describes the card layout.
/// </summary>
public sealed class ShopCardContentUI : MonoBehaviour
{
    [Header("Visual References")]
    [SerializeField] private CanvasGroup cardCanvasGroup;
    [SerializeField] private Image tierAccent;
    [SerializeField] private Image portraitImage;
    [SerializeField] private Text nameText;
    [SerializeField] private Text traitsText;
    [SerializeField] private Image priceBadge;
    [SerializeField] private Text priceText;

    public CanvasGroup CardCanvasGroup => cardCanvasGroup;
    public Image TierAccent => tierAccent;
    public Image PortraitImage => portraitImage;
    public Text NameText => nameText;
    public Text TraitsText => traitsText;
    public Image PriceBadge => priceBadge;
    public Text PriceText => priceText;

    public bool HasRequiredReferences =>
        cardCanvasGroup != null
        && tierAccent != null
        && portraitImage != null
        && nameText != null
        && traitsText != null
        && priceBadge != null
        && priceText != null;
}
