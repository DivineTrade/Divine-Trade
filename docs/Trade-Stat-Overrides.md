# Reviewed trade stat overrides

Edit `Core/data/trade-stat-overrides.json`, then build/restart DivineTrade. It is copied into the output and embedded as a safe fallback. No network request or UI editor is needed. The official catalog remains the source of truth for actual stat IDs and source namespaces.

- `aliases`: exact single-slot clipboard-to-trade grammar (e.g. Has # Charm Slots → Has # Charm Slot). Does not force an ID; actual source and candidate ambiguity still apply.
- `signedTemplates`: exact templates that accept signed numeric rolls.
- `contextRules`: exact normalized template (numbers as #), optional rarity, category/category prefix, modifier kind, source (empty string = no source tag), advanced header, unique name, exact tags and required item property. Local rules use (Local) and require the expected hash. `preferredHash` identifies the stat, `allowedHashes` lists reviewed collisions. Unknown candidate IDs or multiple matching rules fail closed.
- `fallbackReplacement`: only used when source-scoped direct matches are absent. When `negativeUnits` is true the query negates and reverses the endpoints for the selected hash (reduced slowing potency).
- `pseudoIds`, `rarityAggregateIds`, `additiveIds`, `elementalHashes`: reviewed ID lists; algorithms remain in C#.
- `schemaVersion` and `gameVersion` describe the supported format and target pack version, not a live game-version check.

Startup loads the file once; invalid syntax/structure falls back to the embedded copy with a diagnostic. The catalog diagnostics show missing expected IDs. Local and collision rules confirm candidate IDs against the actual loaded catalog. Existing separately reviewed, league-scoped personal `trade-mappings.en.json` remains independent; it has different trust and numeric-reduction semantics.

To add a case: verify exact item text, source, official catalog template and ID(s); use the narrowest necessary context. Do not copy IDs based only on similar wording. Add a regression test with the real clipboard and a counterexample. At league start refresh the official snapshot through the existing metadata process and check every reported missing ID; there is no new background poll.

Offline check: `python tools/check-trade-overrides.py`. C# regression tests: `dotnet run --project tests/DivineTrade.Tests`.
