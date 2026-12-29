# Runtime architecture for the source alpha

One solution, two production assemblies, one offline test project and a Windows smoke test.

| Project | Responsibility |
|---|---|
| DivineTrade.Core | Clipboard parsing, DPS/quality/pseudo calculations, trade stat and base catalogs, resolver, query assembly, community rule validation/evaluation, pricing client, request budget/cache |
| DivineTrade.Windows | WPF UI, overlay, hotkeys, local settings, rule editor, listing presentation, feedback |
| DivineTrade.Tests | Offline console regression harness, linking platform-independent WPF helpers, fake HTTP transport and clocks |
| DivineTrade.Windows.Smoke | Windows-only checks of the rendered inspector and editable drafts |

Windows references Core; tests reference Core and link selected presentation/policy
files. Core has no project dependency.
No runtime dependency on DataBuilder, GameData or TradeData.

## Inspection lifecycle

Clipboard text → ItemParser → ParsedItem → ItemAnalysis (DPS, pseudo and canonical
stat resolution) → highlight evaluation → InspectionPresets → typed filter panel
→ validated TradeDraft → TradePricingClient or browser link.
Flavour/instruction text is not a modifier. Rule hits preselect relevant trade
criteria only when valid. Base item is a separate draft with exact base, rarity,
optional item level, supported original modifiers (high-tier ordinary and persistent
implicit/fractured defaults, other sources opt-in), and proven empty crafting slots,
not rolled DPS or aggregate stats. A mode/filter change invalidates pending/old results.

The request client owns bounded in-memory results/search-ID caches, serialized
network work and request-budget enforcement. The overlay and rule editor share
one guest client. Access errors stop the request without an automatic retry.
See [network details](docs/Pricing-Engine-Authentication.md).

Endgame items have their own presentation and query route: exact type and rarity,
or Waystone category plus exact tier. A separate application-wide economy client
retrieves anonymous poe.ninja overview references on demand, matches identity
strictly, and keeps a bounded league/category cache. It never alters the Trade
draft. A missing market reference does not block the
ordinary Trade query. See [endgame pricing](docs/Endgame-Pricing.md).

## Inspector presets

`InspectionPresets` is the per-item composition root for initial filter selections.
It combines `InspectionDefaults` (smart profile policy), `BaseItemSearch` (exact
base and modifier origin), canonical stat resolution, `CommunitySearchSelection`
(rule and tablet variants), and detected item properties. The initial snapshots
are read-only and Base is prepared lazily. The WPF editors consume them and own
only the editable state, input controls, and mode/variant switching. User edits
do not modify defaults; each tablet variant and each mode keeps its own draft.

Change profile thresholds in `data/smart-filter-defaults.json`; change composition
and precedence in Core, not in UI checkboxes. Trade-ID resolution and text still
use the central catalog/resolver. No preset schema or new settings format.

| UI responsibility | File |
|---|---|
| Inspector setup and shared controls | TradeFilterPanel.cs |
| Mounting presets, mode and tablet switching | TradeFilterPanel.Presets.cs |
| Per-row editor and interactive bounds | TradeFilterPanel.RowEditor.cs |
| Draft validation, search and auto-search | TradeFilterPanel.Search.cs |
| Rule editor structure, details, condition tree, actions | CommunityRulesWindow.cs, .Details.cs, .Conditions.cs, .Actions.cs |
| Main window lifecycle, inspection/layout, highlight feedback | MainWindow.xaml.cs, MainWindow.Inspection.cs, MainWindow.Highlights.cs |

These are partial classes: no additional WPF windows or MVVM framework.

## Data

Bundled and versioned in data/: clipboard schema, base catalog, official trade
stat snapshot (also embedded as fallback), pseudo rules, community rule pack/schema,
category definitions, league list and game-window configuration.
The optional reviewed local trade-mappings.en.json remains a runtime extension
point for unresolved official IDs. The inspector uses category mode and reads older mode values for compatibility.

`InspectorSettings` separates shared preferences from versioned data. The league
is a selection in the shared price settings. Historical `trade-league.txt` is
read only when price settings are absent. Rules can specify league and time
constraints. Manual search history keys include the league. The runtime
directory and its rate budget remain shared across league changes.

A maintainer can review/import an authorized local trade snapshot using
tools/update-trade-stats.py. There is no scheduled fetch, signed data package
pipeline or separate repository. The original source artwork is retained for
future editing, not published as application content.

## Validation

One offline regression harness, including the former standalone block-chance
checks, parser/unique/jewel/affix cases, community rules, base comparison,
trade-ID resolution and fake HTTP pricing/rate-limit tests. CI builds the
explicit solution and runs the test harness and Windows smoke checks. The alpha workflow uploads no Windows binaries. The console entry
point is `tests/DivineTrade.Tests/Program.cs`; test groups are in
`RegressionSuite.<Topic>.cs` (including `Presets`, `BaseItem`, `TabletRegressions`,
`CanonicalRulePipeline`, and `RuleConversionAndEditors`), fixtures and assertions in
`RegressionSuite.TestSupport.cs`, and pricing tests in `TradePricingTests.cs`.
The original test order, exit code and command-line flags are retained.
Real WPF/game interaction requires a local Windows smoke test.

## Inspector layout and feedback

The tablet comparison is the visual baseline. New item types should reuse the existing inspector and describe their differences in the layout profile.

| Change | Edit under Core |
| --- | --- |
| Title, state caption, supported controls, compact visibility or listing columns | src/DivineTrade.Core/InspectionPageLayout.cs and the listing field definitions in InspectionLayout.cs |
| Identity row, property placement, modifier order, sections, stripes or expanding details | src/DivineTrade.Windows/TradeFilterPanel.FilterPage.cs |
| Column widths for controls, label wrapping, numeric inputs, divider spacing | src/DivineTrade.Windows/InspectorRowLayout.cs |
| Window height, work-area cap and scroll viewport | src/DivineTrade.Windows/InspectorViewport.cs and MainWindow.xaml |
| Reference price, exchange total, unit caption, trend, source and refresh | src/DivineTrade.Windows/TradeFilterPanel.Market.cs |
| Result cells and availability | src/DivineTrade.Windows/TradePricingPanel.cs |
| Shared dialog typography, headings, insets and action buttons | src/DivineTrade.Windows/DialogLayout.cs and Themes/PoE.xaml |
| Category icon and motion | data/highlight-categories.json |
| Shared artwork and badge size | Assets/HighlightArtwork.cs |
| Duration and opacity envelope | src/DivineTrade.Core/HighlightBurstTimeline.cs |
| Centering, available space, effects and motion implementations | src/DivineTrade.Windows/HighlightBurstLayer.cs |

The inspector sizes itself from the natural height of the mounted presentation, then caps that height to the available work area. The header, toolbar and search actions have fixed layout tracks, while only the item/details/results document scrolls. A Community match is not required for a tablet modifier to be rendered. The current-roll tablet comparison selects resolvable non-implicit modifiers and the uses counter at their copied values; an incomplete no-rarity draft cannot auto-search. Unmapped modifiers remain visible but are not automatically selected.

The Windows build workflow runs the isolated-profile WPF smoke executable against a real no-match Delirium Tablet fixture, including compact mode and a constrained viewport. The portable tests exercise the same clipboard, exact comparison and auto-search guard.

### Adding a variant

1. Start with InspectionPageLayout.For(item). Use a record copy for differences in content. AsBase creates the second profile when a separate base draft is needed.
2. Build the draft with the relevant trade defaults. Compose the same FilterPage for each mode and pass any item-specific primary fields or note into its slots. Keep trade mapping, the tablet strategy count and search bounds outside layout code.
3. Render the existing editors on expansion. Reordering controls must leave the order and values of the underlying draft intact. The shared All mods control exposes identity and extended properties. An exact base already named in the header can be omitted from compact rows.
4. Add an offline layout test and a trade-query fixture for new item behavior.

### Category feedback

The live hit, silent badge replay, settings preview and rule preview all use HighlightBurstLayer. A category can select its artwork and motion independently. The category palette supplies accents. Valid motions are pulse, strike, spin, shatter, assemble, roll, focus and join. A missing motion defaults to pulse. Duration is shared across categories and starts on the first drawable frame. Rule and global preferences still control automatic playback. The app launch notice has a separate lifecycle.

### Windows smoke test

Check Celestial Invocation, Storm Grip, an unrevealed unique, Widowhail, a skill gem and a currency stack. Switch between compact and expanded, then change comparison mode where available. Confirm that edited bounds survive, the base caption uses the quoted currency, and the currency stack still shows its total, unit price and seven-day trend. Verify a rule preview and a silent replay at 100% and 150% scaling.
