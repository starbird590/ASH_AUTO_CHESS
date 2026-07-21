# Temporary summons may share battlefield cells

Temporary summon units may share a battlefield cell, while ordinary deployed units continue to occupy a cell exclusively. This deliberately departs from the normal one-unit-per-cell board rule so very small self-destruct units can exist in useful numbers without requiring a larger board; each summoned unit type defines its own cell capacity (default 4), and a normal unit always blocks a cell from receiving summons.

## Consequences

Only living temporary summons consume either a cell's summon capacity or their faction's shared per-`ChessId` summon limit. Summon placement searches outward from the unit that earned the qualifying kill; a trigger without a valid cell is consumed and discarded rather than moving or replacing existing units.

Temporary summons are isolated from the trait roster. They never contribute trait member count and neither carry nor receive trait-granted skills; their deaths and kills also remain their own events rather than being attributed to the summoner. They may nevertheless execute `SkillId` and `BayonetId` skills explicitly configured on their own unit data, because those are unit-owned behavior rather than trait participation. The current on-demand unit runtime already follows this boundary.
