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
