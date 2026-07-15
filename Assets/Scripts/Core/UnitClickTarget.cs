using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// 挂在每个小兵预制体身上，负责把鼠标点击事件无缝上报给主控台。
/// </summary>
public class UnitClickTarget : MonoBehaviour, IPointerClickHandler
{
    [Header("Detail Panel")]
    public UnitDetailPanelUI detailPanel;
    public bool showDetailOnClick = true;

    private UnitLogic unitLogic;

    private void Awake()
    {
        unitLogic = GetComponent<UnitLogic>();
    }

    /// <summary>
    /// Unity自带的内置鼠标点击检测方法（当鼠标左键点击该物体的 Collider 时自动触发）
    /// </summary>
    public void OnPointerClick(PointerEventData eventData)
    {
        if (unitLogic != null && ShopTestController.Instance != null)
        {
            // 向主控台报到：我被点击了！
            ShopTestController.Instance.SelectUnit(unitLogic);
        }

        if (showDetailOnClick && unitLogic != null)
        {
            UnitDetailPanelUI panel = detailPanel != null ? detailPanel : UnitDetailPanelUI.ResolveInstance();
            if (panel != null)
            {
                panel.Show(unitLogic);
            }
        }
    }
}
