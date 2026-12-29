# Quality and listing comparisons

## Q20
An explicit per-row comparison toggle appears for supported physical/total
weapon DPS and armour/evasion/energy shield/runic ward properties. It uses
observed quality and the 20% multiplicative quality estimate, not the raw
affixes. Corrupted, unidentified, mirrored, sanctified, ambiguous-quality and
unsupported items do not show it. Displayed item stats are rounded, so the
projection is approximate. No hidden quality filter or automatic search is
added. The 90% (or configured) lower bound is recalculated on first toggle;
custom actual and projected bounds remain separate.

## Listing indicators
AFK/offline marks use explicit account.online.status only. A question mark
indicates a matching returned stash price and no individual note; a ~price
type alone is not evidence. Missing API data is unknown. Original prices,
server sorting, and bounded fetching are unchanged.

## Currency rates
Local, optional and league-specific. Open ... → Currency comparison.
Enter the Exalted Orbs per currency manually, or import a timestamped JSON
snapshot. Currency comparison processes the snapshot locally. No background
requests, central backend, guessed rates or automatic market-rate retrieval.
Source and time are available on hover. A fresh snapshot is recognized on
the next Search, expires after 24 hours, and leaves original amounts intact.
Comparison is for the price as listed, NOT inferred price per stack unit.

Import schema (illustrative values, NOT live prices; replace time and rates):
```json
{
  "league": "Conquerors of Wraeclast",
  "observedAtUtc": "2026-12-17T12:00:00Z",
  "source": "Example market observation",
  "exaltedPerCurrency": {
    "divine": 200,
    "chaos": 5
  }
}
```
Only use rates observed for the selected league. See [market references](Endgame-Pricing.md) for the separate optional poe.ninja integration.
