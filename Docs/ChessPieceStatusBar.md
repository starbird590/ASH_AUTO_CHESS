# Chess Piece Status Bar

`ChessPieceStatusBarUI` renders the live status readout above a Chess Piece on the battlefield. It reads all values from `UnitLogic`; it does not introduce new unit data.

## Display rules

- Only Chess Pieces whose direct parent is the battlefield container can show the bar.
- Player Chess Pieces show it in Deployment and Battle.
- Enemy and neutral Chess Pieces show it only in Battle.
- The Health Bar has no number: player is green, enemy is red, neutral is yellow.
- The Shield overlay is a semi-transparent cyan fill directly above the Health Bar. It fills from the left by `total shield / current maximum health`, caps visually at a full bar, and shows the real total shield number only while a shield exists.
- Current Ammunition is one number. A pure melee Chess Piece correctly shows `0`.
- The Star Tier icon switches between one complete image for each tier (1, 2, and 3).
- The attack icon switches between Fire and Bayonet mode.
- Missing sprites hide their icon. Entering Play Mode validates all five Star Tier and attack-mode sprites, then emits one Unity Console warning per missing configuration category.
- The status canvas uses its own sorting order. The script disables `Raycast Target` on all child graphics at runtime so the bar cannot block Chess Piece interaction.

## Unity setup

1. Open `Assets/Prefab/Chacter/basePrefab.prefab` in Prefab Mode.
2. Add `ChessPieceStatusBarUI` to the root `basePrefab` object.
3. Create a child named `ChessPieceStatusBar`; add a `Canvas` and set **Render Mode** to **World Space**.
4. Under that canvas, create and freely position:
   - a background `Image` and a separate fill `Image` for the Health Bar;
   - another fill `Image` directly above the Health Bar fill for the Shield overlay, plus a Text or TextMeshProUGUI object for its total value;
   - one `Image` for the Star Tier icon;
   - one `Image` for the attack-mode icon;
   - one Text or TextMeshProUGUI object for Current Ammunition.
5. Drag the child Canvas, Health Bar fill Image, Shield overlay Image, Shield value text, Star Tier Image, mode Image, and ammunition text into the matching script fields.
6. Assign your one-/two-/three-star images plus Fire and Bayonet mode images. Until you do, the missing icon stays hidden and a Console Warning tells you what is missing.
7. You may turn off **Raycast Target** on every Image and text object for clarity; the script also enforces this at runtime so the bar cannot interfere with selecting or dragging Chess Pieces.
8. Apply the prefab changes and save the scene.

The script forces both the Health Bar fill Image and Shield overlay Image to left-to-right Filled Images at runtime. Keep the Shield overlay after the Health Bar fill in the Canvas hierarchy so it renders on top; its position, size, backgrounds, fonts, and every icon position remain your Prefab settings.
