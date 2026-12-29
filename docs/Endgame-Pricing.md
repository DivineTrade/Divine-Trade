# Endgame items and economy references

DivineTrade separates a standardized commodity's price from a rolled item's
individual Trade comparison. The design is inspired by the separation used in
Exiled Exchange 2, using DivineTrade's own overlay and query builder.

| Clipboard item | Default comparison | Market reference |
| --- | --- | --- |
| Currency, exchange commodities, logbooks | Exact name; no equipment stats | poe.ninja exchange, only if exact match |
| Normal, magic or rare tablets | Exact canonical base + rarity; selected stats | poe.ninja stash tablet base/rarity, if exact match |
| Unique tablet | Exact unique identity; optional rolls | poe.ninja unique tablet, if unambiguous |
| Waystone | Waystone category, exact tier, rarity | Official Trade listings only |
| Relics, trial items, Wombgifts | Exact type + rarity when applicable; optional stats | Official Trade listings only |
| Normal equipment | Existing Base Item comparison | Unchanged |

Waystone tiers must be unambiguous. Both the header (e.g. `Waystone (Tier 15)`)
and a discrete tier property are recognized. If both are present they must agree.
The default range is tier 15 through tier 15, not tier 15 and higher. Known map
properties such as pack size, quantity, rarity and revives remain editable when
available. A property without a reviewed trade field is informational only;
never guess a field. Modifier selection uses the same reviewed trade stat catalog
and validation as equipment.

In Price Check settings, **Auto-search endgame items after inspection** enables
one comparison per newly inspected eligible item. **Show poe.ninja market
references** controls the separate reference line. Both default off. Community
rule searches retain priority. Cancel on change/hide, manual search remains
available. An unresolved magic base, conflicting tier or invalid stat cannot
start a broad automatic search.

Reference price is an aggregate, not a valuation of selected modifiers. Currency
quotes show unit price and stack total when known; reference listing counts and
retrieval time are shown when provided. An absent, ambiguous or unavailable
reference is labelled as such; it never becomes a zero price. Search and the
Trade browser button remain usable. This is not a bulk-exchange listing client.

## Market references

Market currency defaults to Auto (Exalted below one Divine, Divine otherwise).
Choose Exalted, Chaos or Divine for a fixed preference. Self-quotes switch to
another available currency. Missing conversion rates fall back to the original
quote. Stack and unit values are converted independently before rounding.

Exchange volume is expressed as traded value without assuming a time window.
The trend and percentage describe the highest-volume pair. Missing samples
leave gaps. Listing counts are used only for stash prices. Checked shows local
retrieval or revalidation time. The link opens the league category or item.
English Lineage support gems use known names or a Lineage marker followed by
an exact match in the LineageSupportGems response.

Public snapshots with ETags persist under %LOCALAPPDATA%/DivineTrade/Economy
(up to 48 files). Close DivineTrade and delete this folder to clear the cache.
Disabling references prevents requests and cache lookups for new inspections.

## Data and requests

- [poe.ninja documented economy API](https://poe.ninja/docs/api), exchange and
  stash item overviews; category chosen locally as a hint and exact returned
  metadata required before displaying a price.
- One app-wide anonymous client, one request at a time, at least three seconds
  between requests, one-hour-or-longer league/category cache, ETag reuse,
  bounded response sizes/cache entries, timeout and server Retry-After handling.
- Requests transmit only the selected league and known overview category; no
  copied item text, account information or credentials. No startup fetch,
  polling or automatic retries. Disable references to disable this integration.
- Before wider distribution, follow the economy provider's guidance and use a
  shared caching backend rather than uncoordinated desktop calls.

## Windows smoke test before release

1. Build Release with warnings as errors and run the offline suite per README.
2. Inspect a normal and magic tablet and check exact base, rarity, reference
   label and a selected explicit modifier against the official browser query.
3. Inspect a rare Waystone with tier in the header; verify exact tier bounds,
   editable known map properties and no equipment pseudo filters.
4. Check a logbook, known currency stack and Wombgift. A missing economy
   reference must not prevent a manual Trade comparison.
5. Switch league/re-inspect, toggle both preferences and quickly hide the
   overlay while a reference is loading. Do not reuse stale quotes/results.
6. Recheck a normal sword/belt, rare equipment, unique and Community hints;
   their existing modes and interactions must still work.

The implementation is covered by added offline regression cases. A Windows
build and live response validation are still required; an unavailable or changed
provider response falls back to the existing manual Trade workflow.
