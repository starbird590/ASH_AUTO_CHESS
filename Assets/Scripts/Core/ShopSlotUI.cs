using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Renders one of the five shop slots as a touch-first champion card.
/// The scene's existing Button binding remains responsible for the purchase itself.
/// </summary>
public class ShopSlotUI : MonoBehaviour
{
    [Header("Shop Slot")]
    [SerializeField] private int slotIndex;

    [Header("Detail Panel")]
    [SerializeField] private UnitDetailPanelUI detailPanel;

    [Header("Card Visual")]
    [Tooltip("Shared editable shop-card prefab. Assign Assets/Prefab/UI/ShopCardContent here.")]
    [SerializeField] private ShopCardContentUI cardContentPrefab;

    private static readonly Color EmptySlotColor = new Color(0.055f, 0.07f, 0.095f, 0.95f);
    private static readonly Color CardBaseColor = new Color(0.09f, 0.11f, 0.15f, 0.98f);
    private static readonly Color InsufficientFundsColor = new Color(0.95f, 0.27f, 0.24f, 1f);

    private Button button;
    private Image buttonBackground;
    private Text legacyText;
    private GameObject cardContent;
    private ShopCardContentUI cardVisual;
    private CanvasGroup cardCanvasGroup;
    private Image tierAccent;
    private Image portraitImage;
    private Image priceBadge;
    private Text nameText;
    private Text traitsText;
    private Text priceText;

    private int cachedFunds = int.MinValue;
    private string cachedChessId = string.Empty;
    private bool cachedSoldOut;
    private bool cachedIntermission;

    private static GameObject toastObject;
    private static Text toastText;
    private static float toastHideAt;

    private void Awake()
    {
        button = GetComponent<Button>();
        buttonBackground = GetComponent<Image>();
        legacyText = GetComponentInChildren<Text>(true);
        BuildCardVisual();
    }

    private void Start()
    {
        if (ShopManager.Instance != null)
        {
            ShopManager.Instance.ShopRefreshed += RefreshCard;
        }

        if (button != null)
        {
            // Persistent scene listeners run first, so this observes the result of the existing purchase call.
            button.onClick.AddListener(ShowPurchaseBlockReasonIfNeeded);
        }

        RefreshCard();
    }

    private void OnDestroy()
    {
        if (ShopManager.Instance != null)
        {
            ShopManager.Instance.ShopRefreshed -= RefreshCard;
        }

        if (button != null)
        {
            button.onClick.RemoveListener(ShowPurchaseBlockReasonIfNeeded);
        }
    }

    private void Update()
    {
        RefreshWhenStateChanges();
        HideToastWhenDue();
    }

    /// <summary>
    /// Kept for any existing Inspector binding. The card body itself remains a direct purchase button.
    /// </summary>
    public void ShowUnitDetails()
    {
        UnitLogicDataSO unitData = ShopManager.Instance != null
            ? ShopManager.Instance.GetShopSlotUnitData(slotIndex)
            : null;

        UnitDetailPanelUI panel = detailPanel != null ? detailPanel : UnitDetailPanelUI.ResolveInstance();
        if (panel == null)
        {
            return;
        }

        if (unitData == null)
        {
            panel.Hide();
            return;
        }

        panel.Show(unitData);
    }

    private void BuildCardVisual()
    {
        if (legacyText != null)
        {
            legacyText.gameObject.SetActive(false);
        }

        if (buttonBackground != null)
        {
            buttonBackground.color = EmptySlotColor;
        }

        if (cardContentPrefab == null)
        {
            Debug.LogError("[ShopSlotUI] Missing cardContentPrefab. Assign Assets/Prefab/UI/ShopCardContent.prefab.", this);
            return;
        }

        cardVisual = Instantiate(cardContentPrefab, transform, false);
        cardContent = cardVisual.gameObject;
        cardContent.name = "Shop Card Content";
        Stretch(cardVisual.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        if (!cardVisual.HasRequiredReferences)
        {
            Debug.LogError("[ShopSlotUI] ShopCardContent prefab has unassigned visual references.", cardVisual);
            return;
        }

        cardCanvasGroup = cardVisual.CardCanvasGroup;
        tierAccent = cardVisual.TierAccent;
        portraitImage = cardVisual.PortraitImage;
        nameText = cardVisual.NameText;
        traitsText = cardVisual.TraitsText;
        priceBadge = cardVisual.PriceBadge;
        priceText = cardVisual.PriceText;
    }

    private void RefreshWhenStateChanges()
    {
        ShopManager manager = ShopManager.Instance;
        if (manager == null)
        {
            return;
        }

        string chessId = slotIndex >= 0 && slotIndex < manager.ShopSlotChessIds.Count
            ? manager.ShopSlotChessIds[slotIndex]
            : string.Empty;
        bool soldOut = slotIndex >= 0 && slotIndex < manager.SoldOutSlots.Count && manager.SoldOutSlots[slotIndex];
        bool intermission = GameFlowManager.Instance == null || GameFlowManager.Instance.CurrentState == GameState.Intermission;

        if (cachedFunds != manager.Funds
            || cachedChessId != chessId
            || cachedSoldOut != soldOut
            || cachedIntermission != intermission)
        {
            RefreshCard();
        }
    }

    private void RefreshCard()
    {
        ShopManager manager = ShopManager.Instance;
        if (manager == null)
        {
            SetEmptySlot();
            return;
        }

        bool soldOut = slotIndex >= 0 && slotIndex < manager.SoldOutSlots.Count && manager.SoldOutSlots[slotIndex];
        UnitLogicDataSO unitData = soldOut ? null : manager.GetShopSlotUnitData(slotIndex);

        cachedFunds = manager.Funds;
        cachedChessId = slotIndex >= 0 && slotIndex < manager.ShopSlotChessIds.Count ? manager.ShopSlotChessIds[slotIndex] : string.Empty;
        cachedSoldOut = soldOut;
        cachedIntermission = GameFlowManager.Instance == null || GameFlowManager.Instance.CurrentState == GameState.Intermission;

        if (unitData == null)
        {
            SetEmptySlot();
            return;
        }

        Color tierColor = GetTierColor(unitData.unitRare);
        bool canAfford = manager.Funds >= unitData.unitPrice;

        if (cardContent != null)
        {
            cardContent.SetActive(true);
        }

        if (button != null)
        {
            button.interactable = true;
        }

        if (buttonBackground != null)
        {
            buttonBackground.color = Color.Lerp(CardBaseColor, tierColor, 0.16f);
        }

        if (tierAccent != null)
        {
            tierAccent.color = tierColor;
        }

        if (portraitImage != null)
        {
            portraitImage.sprite = unitData.unitSprite;
            portraitImage.enabled = unitData.unitSprite != null;
        }

        if (nameText != null)
        {
            nameText.text = string.IsNullOrWhiteSpace(unitData.chessName) ? unitData.chessId : unitData.chessName;
        }

        if (traitsText != null)
        {
            traitsText.text = GetTraitLabel(unitData);
        }

        if (priceBadge != null)
        {
            priceBadge.color = tierColor;
        }

        if (priceText != null)
        {
            priceText.text = unitData.unitPrice.ToString();
            priceText.color = canAfford ? Color.white : InsufficientFundsColor;
        }

        if (cardCanvasGroup != null)
        {
            cardCanvasGroup.alpha = canAfford ? 1f : 0.52f;
        }
    }

    private void SetEmptySlot()
    {
        if (cardContent != null)
        {
            cardContent.SetActive(false);
        }

        if (buttonBackground != null)
        {
            buttonBackground.color = EmptySlotColor;
        }

        if (button != null)
        {
            button.interactable = false;
        }
    }

    private void ShowPurchaseBlockReasonIfNeeded()
    {
        ShopManager manager = ShopManager.Instance;
        if (manager == null || (slotIndex >= 0 && slotIndex < manager.SoldOutSlots.Count && manager.SoldOutSlots[slotIndex]))
        {
            RefreshCard();
            return;
        }

        if (GameFlowManager.Instance != null && GameFlowManager.Instance.CurrentState != GameState.Intermission)
        {
            ShowToast("只能在整备阶段购买");
            return;
        }

        UnitLogicDataSO unitData = manager.GetShopSlotUnitData(slotIndex);
        if (unitData == null)
        {
            ShowToast("该商店卡不可购买");
            return;
        }

        Vector2Int emptyReserveSlot;
        if (GridManager.Instance == null || !GridManager.Instance.GetEmptyReserveSlot(out emptyReserveSlot))
        {
            ShowToast("备战席已满");
            return;
        }

        if (manager.Funds < unitData.unitPrice)
        {
            ShowToast("资金不足");
            return;
        }

        ShowToast("购买失败");
    }

    private string GetTraitLabel(UnitLogicDataSO unitData)
    {
        string traits = UnitDataManager.Instance != null
            ? UnitDataManager.Instance.GetUnitTraitDisplayNames(unitData)
            : unitData.unionId;

        if (string.IsNullOrWhiteSpace(traits))
        {
            return string.Empty;
        }

        return traits.Length <= 24 ? traits : traits.Substring(0, 23) + "…";
    }

    private static Color GetTierColor(int unitRare)
    {
        switch (Mathf.Clamp(unitRare, 1, 5))
        {
            case 1: return new Color(0.52f, 0.56f, 0.61f, 1f);
            case 2: return new Color(0.25f, 0.72f, 0.36f, 1f);
            case 3: return new Color(0.23f, 0.53f, 0.96f, 1f);
            case 4: return new Color(0.68f, 0.34f, 0.91f, 1f);
            default: return new Color(0.96f, 0.72f, 0.20f, 1f);
        }
    }

    private static Text CreateText(string objectName, Transform parent, int fontSize, TextAnchor alignment, FontStyle style)
    {
        GameObject child = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        child.transform.SetParent(parent, false);
        Text text = child.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.fontStyle = style;
        text.color = Color.white;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Truncate;
        text.raycastTarget = false;
        return text;
    }

    private static void Stretch(RectTransform rectTransform, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        rectTransform.anchorMin = anchorMin;
        rectTransform.anchorMax = anchorMax;
        rectTransform.offsetMin = offsetMin;
        rectTransform.offsetMax = offsetMax;
    }

    private static void ShowToast(string message)
    {
        EnsureToast();
        if (toastObject == null || toastText == null)
        {
            return;
        }

        toastText.text = message;
        toastObject.SetActive(true);
        toastHideAt = Time.unscaledTime + 1.2f;
    }

    private static void EnsureToast()
    {
        if (toastObject != null)
        {
            return;
        }

        Canvas canvas = FindObjectOfType<Canvas>();
        if (canvas == null)
        {
            return;
        }

        toastObject = new GameObject("Shop Purchase Toast", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        toastObject.transform.SetParent(canvas.transform, false);
        RectTransform toastRect = toastObject.GetComponent<RectTransform>();
        toastRect.anchorMin = new Vector2(0.5f, 0.72f);
        toastRect.anchorMax = new Vector2(0.5f, 0.72f);
        toastRect.pivot = new Vector2(0.5f, 0.5f);
        toastRect.sizeDelta = new Vector2(260f, 42f);

        Image toastBackground = toastObject.GetComponent<Image>();
        toastBackground.color = new Color(0.1f, 0.12f, 0.16f, 0.96f);
        toastBackground.raycastTarget = false;
        toastText = CreateText("Message", toastObject.transform, 18, TextAnchor.MiddleCenter, FontStyle.Bold);
        Stretch(toastText.rectTransform, Vector2.zero, Vector2.one, new Vector2(8f, 4f), new Vector2(-8f, -4f));
        toastObject.SetActive(false);
    }

    private static void HideToastWhenDue()
    {
        if (toastObject != null && toastObject.activeSelf && Time.unscaledTime >= toastHideAt)
        {
            toastObject.SetActive(false);
        }
    }
}
