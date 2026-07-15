# ASH Auto Chess

Domain language for ASH Auto Chess. This glossary keeps product, design, and engineering discussions aligned.

## Language

**Web Demo**:
A complete, browser-playable slice of the game for mobile WebGL first. It should let a new player finish one coherent run without external instructions.
_Avoid_: Prototype, test build, official release

**Complete Run**:
One playable arc from starting the demo through map selection, preparation, deployment, battle, rewards, and the final demo encounter. For the Web Demo, a complete run targets roughly 15-20 minutes.
_Avoid_: Session, match, campaign

**Chess Piece**:
A recruitable or spawned combatant with a name, cost, tier, traits, and combat stats.
_Avoid_: Troop, pawn, small soldier

**Unit Detail Panel**:
A player-facing readout for one Chess Piece's identity, traits, and combat numbers.
_Avoid_: Tooltip, inspector, duplicate stat sheet

**Chess Piece Status Bar**:
A compact, in-world readout above a Chess Piece on the battlefield, showing its current combat state. It is not shown for Chess Pieces on the reserve bench and is distinct from the Unit Detail Panel.
_Avoid_: Unit panel, floating detail panel

**Chess Piece Star Tier**:
The current upgrade tier of a Chess Piece, represented by one complete, tier-specific status icon. It is distinct from the logistics or shop level.
_Avoid_: Chess Piece level, unit level

**Current Ammunition**:
The number of shots a Chess Piece can still fire right now. A Chess Piece with no ammunition capacity still displays zero; that zero is a valid combat state, not missing information.
_Avoid_: Ammo capacity, max ammo

**Health Bar**:
A color-filled bar at the top of a Chess Piece Status Bar that communicates the Chess Piece's current health proportion without a numeric label.
_Avoid_: HP number, health text
