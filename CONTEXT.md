# ASH Auto Chess

ASH Auto Chess is a 2D auto-chess game about choosing stages, preparing a squad, deploying units, and resolving automatic battles. This glossary keeps gameplay terms precise so data tables, Unity assets, and code describe the same concepts.

## Language

**Unit**:
A combat piece that can be owned by the player, the enemy, or neither side during battle.
_Avoid_: Character, chess object, prefab

**Deployed Unit**:
A unit that starts or participates on the battlefield as part of the current battle lineup.
_Avoid_: Board unit, active prefab

**Summoned Unit**:
A temporary unit created by an in-battle effect. Summoned units can fight, but they are not counted as lineup members for trait activation.
_Avoid_: Spawn, clone, extra unit

**Trait**:
A squad tag that can activate when enough distinct deployed player units share it.
_Avoid_: Synergy, union, faction

**Trait Tier**:
The active strength level of a trait after its unit count reaches a configured threshold.
_Avoid_: Trait level, breakpoint

**Trait Tier Description**:
Player-facing text that explains what a trait tier appears to do. Battle behavior is defined by the tier's skills, not by parsing this description.
_Avoid_: Effect script, parsed description

**Trait Tier Skill**:
A skill made available by one active trait tier during a battle. Team-wide trait tier skills resolve for the tier, while local or event-bound trait tier skills may use qualifying deployed units as skill sources.
_Avoid_: Per-unit trait skill, repeated synergy cast

**Team-Wide Trait Tier Skill**:
A trait tier skill whose target group affects the whole eligible side or battle. It resolves once per active trait tier, and target-side percentage effects use each target's own attributes.
_Avoid_: Global per-unit cast

**Local Trait Tier Skill**:
A trait tier skill whose target group is centered on a qualifying unit. Each qualifying deployed unit may act as a skill source because the effect depends on that unit's position or source-side attributes.
_Avoid_: Accidental duplicate buff

**Event-Bound Trait Tier Skill**:
A trait tier skill triggered by a qualifying deployed unit's battle event, such as taking damage, killing an enemy, or making a counted attack. The event unit is the skill source for that trigger.
_Avoid_: Global event skill, copied native skill

**Trait Count**:
The number of distinct deployed player units that qualify a trait for activation. Summoned units do not contribute to trait count.
_Avoid_: Synergy count, tag count

**Trait Identity Key**:
The stable identity used to count whether deployed units are the same unit for trait activation. Different star tiers of the same unit share one trait identity key and therefore count once.
_Avoid_: Star-specific unit ID, object instance

**Trait Summary**:
The compact in-battle presentation of a trait's name, current count, and tier thresholds.
_Avoid_: Full trait details

**Trait Details**:
The expanded player-facing view of a trait's description and all tier descriptions.
_Avoid_: Parsed effect source

**Skill**:
A data-defined battle effect with a trigger, target group, effect type, and effect parameters.
_Avoid_: Ability, spell, passive

**Skill Bearer**:
The unit that owns or receives a native skill. Trait tier skills do not require a bearer for team-wide calculation.
_Avoid_: Caster

**Skill Source**:
The unit a skill is launched from when the effect needs a position, radius, attack event, or source-side attribute. A trait tier skill only has a skill source when its targeting rule is local to a unit.
_Avoid_: Representative unit

**Skill Target**:
A unit selected by a skill's target group and affected by the resolving effect. Target-side percentage effects use each target's own attributes.
_Avoid_: Affected prefab

**Skill Target Group**:
The group of units selected by a skill's targeting rule when the skill resolves.
_Avoid_: Skill range, affected scope

**Native Skill**:
A skill that belongs to a unit by its own unit data.
_Avoid_: Base ability, built-in skill

**Bayonet Skill ID**:
A unit's table slot for a native Skill ID. Despite the name, the skill's trigger and behavior still come from the skill table rather than from the slot name.
_Avoid_: Separate bayonet system, attack animation ID

**Bayonet Mode**:
An in-battle weapon state used when a unit has no current ammunition and must fight with bayonet attacks. Restored current ammunition exits bayonet mode, but the unit keeps its engaged target until that target is resolved or no longer valid.
_Avoid_: Melee mode, permanent white-blade mode

**Engaged Target**:
The enemy a unit is currently committed to fighting. A weapon-state change does not by itself drop the engaged target; the unit chooses a new target after the engaged target is defeated or becomes invalid.
_Avoid_: Retarget, target lock, current target

**Trait-Granted Skill**:
A skill made available by an active trait tier for the duration of a battle. It is the only way a trait tier produces battle behavior; direct trait effects are not part of the model. For trait tiers, the skill resolves once per active tier rather than once per unit that has the trait.
_Avoid_: Trait effect, synergy buff skill, direct trait effect

**Mechanism**:
A special skill behavior selected inside a mechanism-class skill effect.
_Avoid_: Custom effect, special case

**Public Card Pool**:
The shared supply of player-recruitable unit cards available to the shop. A card shown in a shop slot is temporarily held out of the pool until it is bought or released by a later refresh.
_Avoid_: Infinite shop list, unit data list

**Shop Slot**:
One visible offer in the shop that may hold one recruitable unit card for the player to buy.
_Avoid_: Button, UI cell, generated unit

**Held Shop Card**:
A card currently shown in a shop slot. It is not yet owned by the player, but it is also not available for another shop roll while held.
Buying a held shop card transfers it to player ownership without deducting the public card pool again.
_Avoid_: Bought unit, spawned unit

**Sold Shop Slot**:
A shop slot whose held card was bought by the player. The bought card is not replaced immediately; the slot stays empty until a later refresh fills it.
A sold shop slot may keep the bought card's `chessId` for display or bookkeeping, but it is no longer a held shop card and must not be released back to the public card pool.
When a later refresh fills the slot with a new held shop card, the sold state is cleared.
_Avoid_: Auto refill, hidden card

**Shop Purchase Failure**:
A failed attempt to buy a held shop card. It does not change the shop slot, the held card, or the public card pool.
_Avoid_: Sold slot, released card

**Shop Lock**:
A player toggle that preserves the remaining held shop cards. When a locked shop is refreshed, only sold or empty slots are rerolled, while the still-held cards stay in place and continue to occupy the public card pool. A locked shop entering the next intermission keeps held cards, refills sold or empty slots for free, and then unlocks.
A paid manual refresh still costs funds while the shop is locked. If a locked shop has no sold or empty slots to refill, a manual refresh does nothing and costs nothing.
When a locked shop refills sold or empty slots, the number of rolls equals the number of slots being refilled.
_Avoid_: Freeze all shop behavior, duplicate held cards

**Refresh Blacklist**:
A temporary set of card identities excluded only while one shop refresh is generating its five shop slots, so cards the player just passed on do not immediately return in that same refresh.
The identity is the recruitable card's `chessId` currently used by shop slots.
It is a soft exclusion: each selected rarity first tries to respect it, but if no eligible card remains after applying it, the refresh may ignore it and roll from all cards of that rarity that still have remaining count.
Cards released from shop slots and cards returned to the public card pool by player retirement before a refresh can both seed this blacklist. Retirement only seeds the next refresh, manual or automatic, then that memory is cleared. It records card identity only, not quantity, and is not saved across sessions.
_Avoid_: Ban list, permanent removal

**Shop Rarity Fallback**:
The rule used when a shop refresh rolls a rarity whose public card pool is exhausted. Instead of leaving the shop slot empty, the shop tries lower rarities one step at a time until it finds an available card or reaches rarity 1.
Each fallback rarity uses the same refresh blacklist rule. If no rarity can provide a card for a slot, the refresh continues with other slots and later returns to retry the unresolved slot. Retry stops when a full pass over unresolved slots produces no new held shop cards. The slot is only left empty when the public card pool has no available cards at all.
_Avoid_: Empty slot, broken roll

**Shop Refresh Attempt**:
One attempt to update shop slots. A paid manual refresh must pass its state and funds checks before it releases held cards, builds a refresh blacklist, or changes the public card pool.
Initial shop generation also creates held shop cards, so those cards occupy the public card pool. One refresh may show multiple copies of the same card if the public card pool has enough remaining count.
An unlocked refresh first releases all unsold held shop cards back to the public card pool and into the refresh blacklist, then rolls all target slots.
If a locked shop has no sold or empty slots during an automatic post-battle refresh, it unlocks without changing slots.
_Avoid_: Partial refresh, free failed reroll
