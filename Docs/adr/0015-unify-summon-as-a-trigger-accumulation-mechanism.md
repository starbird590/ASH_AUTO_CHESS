# Unify Summon as a trigger-accumulation mechanism

All summons use `{Summon,ChessId,y,x,z}`. `TriggerType` first determines when an event becomes effective, then `x` counts those events before generating `y` units subject to the faction-specific cap `z`; this replaces the separate `KillSummon` mechanism so trait and unit summons share one predictable configuration model.
