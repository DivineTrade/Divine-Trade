# Unique auto-search

This feature is optional. See the [README](../README.md) for build instructions.

## Behavior

- After a fresh explicit item inspection (Ctrl+D, pinned inspection or manual clipboard paste), an identified Unique with a real name and base automatically starts its existing Search flow after **700 ms**, provided its original draft still contains exactly the three identity filters (name, base, rarity `unique`). Configured league, listing availability and corruption preference are preserved. No individual roll or pseudo minimums are selected for the initial query.
- Results appear in the same compact pricing table as a manual Search. No browser is opened automatically. The normal Search and Trade actions stay available.
- All other rarities, unidentified uniques and additional stat/filter comparisons require manual Search. Changing the draft, clicking Search/Trade, opening settings, hiding or replacing the current inspection cancels a pending initial attempt. A stale overlay or repeated timer tick cannot dispatch a second attempt. Reset and opening an existing overlay never arm a new timer.
- Settings → **Auto-search uniques after inspection** is off by default. Existing profiles keep their saved choice.

## API protection

The timer uses the same guest client, caches, request limits and cancellation as manual Search. A search sends at most one POST and one details GET. Cooldown expiry never triggers an automatic retry.

## Test locally

```powershell
dotnet run --project tests/DivineTrade.Tests -c Release
dotnet run --project src/DivineTrade.Windows -c Release
```

Enable unique auto-search first. Inspect an identified Evergrasping Ring, Gloomform or The Sunken Vessel and leave the overlay visible. The same normal unique query should run once after the delay; results should appear below. Close or change a filter before 700 ms, inspect a rare item, or turn the setting off: none should automatically search. During an active cooldown, inspecting another unique should show the cooldown (or reuse a valid cached result) and must not send a new request or retry after expiration. Offline regression cases cover identity, cancellation, settings migration, fake HTTP and shared budget.
