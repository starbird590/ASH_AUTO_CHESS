# Unit Detail Panel UI

The unit detail panel shows one chess piece's identity, traits, combat stats, and runtime state without introducing another data source.

Runtime behavior:

- `UnitDetailPanelUI.Show(UnitLogic)` displays a spawned piece from the battlefield or reserve bench.
- `UnitDetailPanelUI.Show(UnitLogicDataSO)` displays preview data, such as a shop slot before purchase.
- Static identity and stats come from `UnitLogicDataSO`.
- Spawned-piece runtime values, such as current HP, current ammo, faction, grid position, veteran state, and combat state, come from `UnitLogic`.
- Trait names are resolved through `UnitDataManager.GetUnitTraitDisplayNames()` so the panel uses the same trait lookup as the shop and synergy UI.
- The panel supports both legacy `Text` and TextMeshPro text slots by accepting `Graphic` references.
- The script owns content refresh and show/hide behavior only. Font size, colors, padding, scrolling, background, and final layout remain Unity UI configuration.
- `UnitClickTarget` still reports selection to `ShopTestController`; after that, it can also open the detail panel.
- `ShopSlotUI.ShowUnitDetails()` can be bound to a separate shop detail button for that slot. Keep the existing buy button bound to the buy method.

Recommended Unity setup:

1. Create a `UnitDetailPanel` GameObject under the main Canvas.
2. Add `UnitDetailPanelUI` to it.
3. Add child UI objects for the icon, name, subtitle, traits, stats, runtime state, skills, and close button.
4. Bind the child `Image` to `iconImage`.
5. Bind legacy `Text` or TextMeshProUGUI components to the six text slots.
6. Bind the close button to `closeButton`; the script will add the hide listener.
7. Keep the `UnitDetailPanel` GameObject in the scene, preferably active at scene load, and leave `hideOnAwake` enabled so the script hides it after `Awake`.
8. On the standard unit prefab, keep `UnitClickTarget.showDetailOnClick` enabled and either bind `detailPanel` or rely on `UnitDetailPanelUI.Instance`.
9. For each shop slot, create a small detail/info button and bind its OnClick to that slot's `ShopSlotUI.ShowUnitDetails()`.
10. Save the scene and Apply prefab changes if the unit prefab is edited.

Suggested hierarchy:

```text
UnitDetailPanel
  Header
    IconImage
    NameText
    SubtitleText
    CloseButton
  TraitsText
  StatText
  RuntimeText
  SkillText
```

Data flow:

```text
Clicked spawned piece
  -> UnitClickTarget
  -> UnitDetailPanelUI.Show(UnitLogic)
  -> UnitLogic runtime values + UnitLogicDataSO static values
  -> UnitDataManager trait name resolution
  -> UI text/icon slots

Shop slot detail button
  -> ShopSlotUI.ShowUnitDetails()
  -> ShopManager.GetShopSlotUnitData(slotIndex)
  -> UnitDetailPanelUI.Show(UnitLogicDataSO)
  -> UnitDataManager trait name resolution
  -> UI text/icon slots
```
