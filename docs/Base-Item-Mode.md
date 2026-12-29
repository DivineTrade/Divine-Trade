# Base item mode

Equipment with a recognized exact base has two independent comparison drafts:
**Mods / Pseudo** and **Base item**. Both open compact on a fresh inspection,
and each remembers its own compact/expanded selection while switching. A
normal item or an unrevealed unique starts in Base item. No magic display
name is used as a fallback if canonical base extraction failed.

Base item keeps the exact type, editable rarity, item level (where applicable),
corruption, fractured state, quality and sockets. The original, supported
modifier rows remain visible in compact mode. Based on EE2's exact preset:

| Original source | Default |
| --- | --- |
| Ordinary T1–T2 rolls | Selected, unless the item is fractured |
| Ordinary lower-tier or unknown-tier rolls | Optional |
| Implicit | Selected unless fractured (or unrevealed unique) |
| Fractured, enchant / anointment | Selected with an exact verified source ID |
| Crafted, desecrated and other supported special origins | Optional |
| Rune / augment, DPS and aggregate pseudo stats | Mods / Pseudo only |

The existing exact-mod smart-filter setting controls the tier threshold
(default T2). Base numeric roll suggestions use at least 98% of the
inspected value, except the proven empty-slot count, which uses the full
count. Empty modifier slots are available when the official pseudo ID,
known slot capacity and advanced affix headers establish the count; a
hybrid affix occupies one slot. No guessed counts for incomplete,
unmodifiable or unusual slot-changing items. Normal rarity deselects
rolled modifier and empty-slot constraints. Unrevealed unique identity
and minimum unrevealed count retain their special handling.

All source-specific IDs are resolved through the canonical resolver and
trade catalog. A source comparison must not substitute a comparable
explicit ID for a fractured, crafted or desecrated ID. A rule created
from one of these exact IDs evaluates the original source locally and
preserves the source when selecting a comparison for a rule hit. Automatic
pricing is blocked if the draft does not contain that required origin.
The existing
equipment pipeline covers weapons, armour, jewellery, jewels, flasks
and charms. Tablets, waystones and other endgame layouts keep their own
comparison presets; this change adds no duplicate preset for them.

Switching cancels any pending automatic price check, invalidates the
displayed result without resetting the API cooldown, and issues no request.
Search, Trade, and Create rule use the active draft. Community selection
does not overwrite Base item defaults. There is no separate community rule
category: an exact base comparison is a search method, and valuable crafting
starting points still belong to `crafting-base`. The Create rule action in
an equipment Base item draft therefore defaults to this existing category,
even when ordinary trade stats are selected. Trade-only constraints (such
as empty modifier slots) are reported by the existing import/creation
omission warning until a local evaluator supports them.

Reference: [EE2 create-presets.ts](https://github.com/Kvan7/Exiled-Exchange-2/blob/a025aebee21c7cda8076186806df482bba791204/renderer/src/web/price-check/filters/create-presets.ts)
and [create-stat-filters.ts](https://github.com/Kvan7/Exiled-Exchange-2/blob/a025aebee21c7cda8076186806df482bba791204/renderer/src/web/price-check/filters/create-stat-filters.ts).
DivineTrade retains its existing layouts, type routing, official catalog and
rarity preferences rather than copying the EE2 interface.
