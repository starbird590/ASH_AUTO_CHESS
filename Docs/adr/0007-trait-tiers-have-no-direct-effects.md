# Trait tiers have no direct effects

Trait tier battle behavior is defined only by Skill IDs from the trait tier table. We delete the legacy direct `TraitEffect`/`tierEffects` path instead of keeping a compatibility fallback because the project now configures trait behavior through tables, and a fallback would let the same tier affect battle through two channels. `SynergyManager` owns trait counting, active tier selection, and display models; `SkillRuntimeManager` executes and clears trait tier skills, and a tier with no executable Skill ID warns without producing a battle effect.
