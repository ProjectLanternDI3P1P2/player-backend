# Combatant snapshot

`PlayerHeroService.GetCombatantSnapshot` (internal gRPC, `Player.Contracts`) gives Combat
what it needs to put a hero in a fight. Combat calls it once, when the fight opens: the
snapshot is the hero's immutable initial state for that fight.

## Rules

- Unknown hero, or deleted hero: `NOT_FOUND` (a deleted hero can no longer fight; its
  appearance stays readable through `GetHeroAppearance`).
- Invalid or empty `hero_id`: `INVALID_ARGUMENT`.
- Pure read: no write, no outgoing call. The same hero gives the same reply.
- Player does not track hit points during a run: `current_hp = max_hp` and
  `current_mana = max_mana`. Dungeon carries the run's values and sends them to Combat.

## Starting attributes

Player assigns these attributes when creating a hero. The `InitializeHeroAttributes`
migration also applies them to existing heroes of these classes when all four
attributes are zero. It preserves any partially populated profile and the hero's level.

| Class | Strength | Endurance | Agility | Intelligence | Level 1: HP / mana / attack / speed | Level 10: HP / mana / attack / speed |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Warrior | 18 | 16 | 9 | 7 | 156 / 21 / 18 / 9 | 296 / 40 / 34 / 17 |
| Shaman | 8 | 13 | 12 | 17 | 128 / 51 / 17 / 12 | 243 / 97 / 32 / 23 |
| Mage | 6 | 9 | 14 | 20 | 99 / 60 / 20 / 14 | 188 / 114 / 38 / 27 |

Combat values use the default class health and mana, before equipment bonuses. The level-1
health and mana are the `startingHealth` and `startingMana` of each class in
`GET /api/player/v1/hero-classes`.

## Formulas

Isolated in `Player.Domain.Services.CombatantStatsCalculator`; the balance is expected to change.

| Statistic | Level-1 value |
| --- | --- |
| `max_hp` | `HeroClass.BaseHealth + Endurance × 6` |
| `max_mana` | `HeroClass.BaseMana + Intelligence × 3` |
| `attack` | `Strength` for warrior, `Intelligence` for mage and shaman |
| `defense` | Always `0`: heroes have no defense attribute |
| `speed` | `Agility` |

Every statistic but `defense` then grows by 10 % of its level-1 value per level above 1
(`GrowthPerLevel`): `value = level-1 value × (1 + 0.10 × (Level − 1))`, rounded half away
from zero. A mage of level 5 has 139 HP, 84 mana, 28 attack and 20 speed.

Values are never negative; `max_hp` is at least 1. The hero sheet (`maximumHealth`,
`maximumMana`, `attack`, `speed`) and the hero list (`maximumHealth`) use the same
calculator, so they always match the snapshot.

## Attribute points and equipped weapons

The formulas above use the starting attributes. Each level above 1 grants two
points, including levels earned before V1. Only the owner can replace the four
allocations through `PUT /api/player/v1/me/heroes/{heroId}/attributes`. A pending,
active or paused run locks the allocation. Resetting sends four zeros.

After level growth, each allocated point grants 6 HP for endurance, 3 mana for
intelligence, 1 speed for agility or 1 base attack for the class's attack stat.
The snapshot also carries the four independent weapon inputs. Each is the starting
attribute multiplied by `1 + 0.05 × (level − 1)`, rounded half up, plus its allocation.
Combat applies gear bonuses and uses the weapon coefficients on these inputs.
Class attack remains the fallback for an unarmed hero and older snapshots.

## Abilities

Active hero skills whose `RequiredLevel <= Level`, ordered by code. Each skill carries
`mana_cost` and `power` (`skill.mana_cost`, `skill.power`): `power` is a percentage of the
caster's physical attack for a warrior strike, spell power for a mage or shaman
spell, or the target's maximum hit points for a healing ability. Physical weapon
damage never contributes to spell power.

| Skill | Mana cost | Power |
| --- | --- | --- |
| `warrior-strike` | 4 | 150 |
| `mage-bolt` | 6 | 170 |
| `shaman-totem` | 5 | 140 |

## Appearance

`appearance` repeats the `GetHeroAppearance` reply: cosmetic codes only, never an image.
It holds the gender (`female` or `male`), the skin tone, the hair style and the hair color.
