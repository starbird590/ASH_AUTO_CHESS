# BayonetId stores a native Skill ID

The unit table's `BayonetId` column is treated as a native Skill ID slot for both player and enemy units. This preserves the existing table shape while letting unit skills resolve through the skill table; `TriggerType` determines whether the skill is battle-start, periodic, damaged, killed, fire-attack, or bayonet-attack behavior, so `BayonetId` is not a separate white-blade effect system.
