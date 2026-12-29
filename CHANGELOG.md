# Changelog

## Unreleased · Source alpha

- Use guest-only Trade queries. Automatic comparisons, market references and chat shortcuts start disabled.
- Share preferences across game versions and retain version-specific rule packs.
- Use the bundled unique-name list and curated rule names in the editor.
- Add two optional Obliterator Bow comparisons and support free modifier slots in rules.

## 0.6.3.54
- Add an Endgame inspection route for tablets, waystones, relics, trial items and Wombgifts. Exact base/rarity or exact map tier first; optional modifiers and supported map properties, no equipment pseudos.
- Keep standardized commodities, including logbooks, in the identity-only currency route. Show optional poe.ninja exchange and tablet references, with exact identity matching and no fuzzy value fallback.
- Add independently configurable, one-shot automatic endgame comparisons; existing community selections have priority. No new bulk-exchange trade calls.
- Cache economy data separately from official Trade searches; bounded anonymous on-demand requests, no polling or automatic retry. Add offline parser, query, reference and cancellation regression cases.
- CLR/WPF build and live API smoke test required on Windows.

## 0.6.3.53
- Centralize reviewed trade stat exceptions, aliases, signed values, pseudo IDs and additive/elemental ID tables in trade-stat-overrides.json. Validate against the official snapshot, reject conflicting context selectors, preserve origin matching.
- Include UniqueNameCatalog and its metadata/client dependencies again for incomplete delta installations.

## 0.6.3.52
- Separate bundled default and personal community configurations; select a valid personal config only when its schema and game version match. No automatic merging or seeding.
- Reset defaults archives the personal config; editor indicates the selected source.
- Resolve plural Charm Slots against the official singular stat template.

## 0.6.3.51
- Fix button-template content alignment so rule titles, subtitles and condition summaries share a left edge; regular buttons stay centered.
- Surface High-roll unique rules first, with count and a non-destructive Add missing uniques action.
- Upgrade old or incomplete starter packs to 0.7.1-preview and always copy the bundled starter into build output.

## 0.6.3.50
- New High-roll unique Community Rule category, exact unique-name selector, 13 researched rules (8 on, 5 opt-in), local amber star burst and per-rule animation preference.
- Fixed offline list of 503 unique names and best-effort public trade item metadata refresh per selected league, using the existing request gate and budget. No credentials sent for metadata.
- Preserve personal rules when upgrading the starter to 0.7.0-preview; no market scraping or automatic valuation.
- Signed cooldown and same-affix multi-line roll support; safe unique-specific stat resolution and upper-bound auto selection.

## 0.6.3.49

- Present confirmed advanced multi-stat affixes as one striped modifier band with one shared tier/source tag; retain independent stat checkboxes and minimum/maximum bounds.
- Group only identical parsed modifier objects, not equal text or tiers. Preserve the tier on the first visible stat when another stat is hidden.
- Add Emperor's Flamberge fixture and grouping/trade-ID regression. No query or network changes.

## 0.6.3.48

- Prefer the normal item-rarity modifier for single-source items; keep the explicit + implicit sum selectable in All filters. Multi-source sums are retained.
- Combine known additive explicit rarity contributions into one stat; preserve deliberately selected bounds, official native pseudo IDs and existing query validation.
- Show guest/signed-in status on query complexity errors with a manual alternative. No automatic retry or search widening.
- Exclude retired SmartFilters/Replay sources from SDK compilation in old ZIP-overlay installs; migration accepts 0.6.3.47 and 0.6.3.48.
- Add offline Boots query, rarity visibility/aggregation and bounded fake-HTTP regressions. Cache and request budgets unchanged.

## 0.6.3.47

- One Core solution; remove retired DataBuilder/Data projects, Smart Profiles, Trade Replay, manual weighted search and snapshot fixtures.
- Retain real pricing, aggregate rarity, legacy preference/community migration and active regression coverage. Integrate standalone block chance checks into main tests.
- Add offline trade-catalog review/import tool and one-time cleanup migration.
- No changes to the rate-limit or caching implementation, highlight rules or runtime catalog.

## 0.5.0

- Local reviewed contextual trade-ID rules, explicit reductions and signed scaling factors; negative factors reverse bounds.
- League-bound mappings, locked mapped IDs, overlap/complexity warnings and unchanged manual fallback.
- No real TradeData bundled, no HTTP client, no credentials. 224 Core checks defined; 45 Builder checks (updated compatibility coverage).

## 0.4.1 UI hotfix 2

- Search by default after inspection; explicit Search / Overview / Details navigation.
- Editable offline league dropdown, current softcore league preselected and last valid choice stored locally.
- Six additional Core checks. Assembly version stays 0.4.1; no changes to signed package compatibility or network behavior.

## 0.4.1
- Offline Trade filters view: Pseudo, Exact, Base Item; explicit identity/rarity/property/stat selection, min/max, presence-only, preset, corruption and listing status, preview, reset, local copy and explicit browser handoff.
- Direct gzip/base64url PoE 2 website URL; reviewed manual stat IDs or unselected candidates from an optional local catalog. Local decoder for manually copied compressed trade links. No HTTP client or verified real stat mappings bundled.
- 19 new Core checks (203 total); Builder synthetic package range extends to 0.4.1 (45 checks). Windows build, tests and browser compatibility pending.

## 0.4.0
- Offline, explicit English clipboard pseudo-stat rules for resistance and attribute sums, plus separately classified weapon-context and explicitly global physical damage. Partial contributions only; no verified trade IDs or locality inference.
- Recognized stat sums below Properties; distinct affixes contributing to the same semantic stat receive independent split bars. Original affixes and raw DPS are unchanged. Details → Pseudo demo.
- 20 new Core checks (184 total) and one Builder compatibility check (44 total). Synthetic demo packages now target app 0.3.7–0.4.0; older signed bounds are unchanged. Build and tests pending.

## 0.3.7
- Local synthetic signed data envelope, independently configured test trust key, compatibility checks, two-slot installation and explicit rollback. Tray shows data status; restart loads a new catalog. No network or production trust root.
- 15 new Core package checks (164 total), three Builder checks (43 total). Windows build and tests pending.

## 0.3.6
- Maintainer-only synthetic league rehearsal and hash-bound local review in the separate DataBuilder repository. Client behavior and 149 runtime checks unchanged; version marker only.

## 0.3.5.4
- Optional fixed chat command hotkeys: F5 hideout, character selection disabled by default; F1–F11 or Disabled configurable in tray dialog. Changes apply immediately.
- Shared foreground-scoped native hotkey registration with no-repeat, no clipboard changes or command chains. Use only with closed chat and default Enter binding; native input not yet validated.
- Eight new runtime policy and input-plan checks (149 total).

## 0.3.5.3
- Unified original DivineTrade gold medallion branding: passive game indicator, notification-area icon, inspector header and executable icon. Transparent PNG and multi-resolution ICO embedded in the application; original raster retained as source.
- No changes to indicator behavior, parsing, DataBuilder or regression harnesses. Native Windows display pending local validation.

## 0.3.5.2
- Passive 32-DIP DT running indicator appears in the active PoE 2 client, follows its bounds and hides on focus loss/exit. Optional `ShowRunningIndicator` setting (default true).
- Reuses foreground tracking; no new keyboard hooks, game access or packages. Native click-through and no-activation styles.
- Eight new runtime policy/layout/settings checks (141 total); native Windows behavior pending local validation.

## 0.3.5.1
- One full roll bar per displayed stat line. Damage intervals combine both endpoint values and their bounds; unrelated or invalid ranges are not combined.
- Hybrid lines retain a shared tier label and each line has its own aligned bar. Split tracks are reserved for explicitly grouped contributions from distinct affixes; the inspector does not merge text-only matches.
- 133 runtime checks defined, including nine new roll-bar regressions. Local build and Windows rendering still require validation.

## 0.3.5 (development checkpoint)
- Structural multi-stat translation coverage API for the independent maintainer pipeline; no client schema or matching changes.
- 124 runtime checks defined, including two new coverage regressions.
- Generated domain/tier/semantic metadata is review-only and is not read by the client.

## 0.3.4 (development checkpoint)
- Client/generator separation, runtime snapshot fixtures and independent client solution.
- Remove legacy ExileLens tests; consolidate docs; strengthen ignore rules and CI warning checks.
- Exclude reconstructed item fixture from app publish output.
- No real data extraction, activation or publication changes in the client. Windows validation pending.

## 0.3.3
- Compact affix labels, roll bars, special icons, advanced copy, candidate review and activation tooling.

## 0.3.2
- Conservative translation-aware modifier matching and numerical roll position.

## 0.3.1
- Versioned snapshot pipeline, validation and backup; nullability fix.

## 0.3.0 / 0.3.0.1
- Structured advanced clipboard parsing and compact inspector.

## 0.2.x
- Tray, hotkey, focus, theme, clipboard performance, overlay lifecycle, settings and local logging.

## 0.1
- Initial offline item parser and weapon DPS.
