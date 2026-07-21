# Maximum health resolves before shields

Within one combat trigger, maximum-health modifiers resolve before temporary shields. A positive maximum-health delta also restores the same amount of current health; when a temporary maximum-health modifier expires, only the cap is reduced and current health is clamped to that cap. This deliberately makes percentage shields calculate from the post-change maximum health, avoids a buff expiry dealing damage, and keeps shield layers independently timed while damage consumes the oldest layer first. A duration-bearing shield accepts only a positive number of seconds or exactly `-1` for the remainder of the battle; `0` and values below `-1` are invalid, produce no shield, and report a configuration warning.

Once a temporary shield has been created, it is independent of its source: source death or departure does not remove or recalculate that shield. A source-bound shield would require a separately declared aura or continuous-link mechanism rather than ordinary snapshot semantics.

The shield belongs to the target only while that life remains active. Target death clears every temporary shield immediately, including shields bypassed by direct health loss; revival never restores those discarded layers unless the revive skill creates a new shield explicitly.
