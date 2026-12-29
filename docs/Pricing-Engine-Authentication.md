# Data flow and account access in the source alpha

Local rule evaluation works without an account. Running the desktop app can still make network requests. This page describes the defaults for a fresh build of the source tree. Saved preferences may change them.

| Trigger | Data and destination | Code |
| --- | --- | --- |
| Inspect an item | A hotkey triggers a copy command. The app checks the foreground window, clipboard sequence and owner where available, then parses the text locally. | [Capture](../src/DivineTrade.Windows/InspectionHotkey.cs) |
| Startup and rule editor | The editor combines bundled unique names with names found in the default rule pack. No catalog request is sent. | [Catalog](../src/DivineTrade.Core/UniqueNameCatalog.cs) |
| Search or eligible inspection | League, selected filters and result IDs go to www.pathofexile.com through the website's `/api/trade2/` routes. Guest requests only. Searches for eligible uniques, rule hits and endgame items are off by default. | [Client](../src/DivineTrade.Core/TradePricingClient.cs) · [Defaults](../src/DivineTrade.Windows/PriceCheckSettings.cs) |
| Market reference | The app can fetch a league and category overview from poe.ninja and match the item locally. This option starts disabled. | [Economy](../src/DivineTrade.Core/PoeNinjaReference.cs) |
| Community updates | Builds with a configured `CommunityRepository` check GitHub for a JSON data package at startup. The README build leaves that setting empty. | [Updates](../src/DivineTrade.Core/CommunityUpdates.cs) |
| Open an external link | The browser receives the URL, which can include search filters. Websites can use their own browser cookies. | [Links](../src/DivineTrade.Windows/BrowserLinks.cs) |

## Guest access

DivineTrade has no embedded browser or account connection. The app disables cookie storage on its HTTP clients. Access errors and complex queries stop the search without an automatic retry. You can open the same filters in your browser. See the [mock HTTP tests](../tests/DivineTrade.Tests/TradePricingTests.cs).

## Local files

Under `Documents\My Games\Path of Exile 2\Divine Trade`, Windows may sync these files with your Documents folder.

- `Settings\` holds `settings.json`, optional `chat-hotkeys.json` and `price-check-settings.json`. These preferences follow you across game versions. Saving price settings records the last selected league.
- On first launch the app moves these files from `1.0\` if no shared copy exists. If both copies exist, the shared one wins and the older file remains untouched. Older builds still use the old location.
- `<game version>\` holds personal rules, optional mapping and smart filter overrides, and optional search history. Each history entry includes its league. Use rule validity to restrict a rule to one league or league start. Rules without a league restriction apply across leagues.
- `community-rules.json.previous.json` is a rollback copy from the previous save or reset. Keep it until you have verified your rules. Keep `.migration-complete` to prevent another import from the pre-versioned local folder.
- `%LOCALAPPDATA%\DivineTrade` holds runtime state including caches, request budgets, optional diagnostic logs and a separate [rule activity journal](../src/DivineTrade.Core/RuleActivity.cs). This journal can include item fingerprints, matched rule IDs, search summaries and listing details even when manual search history is off. This directory also serves as a fallback for personal settings.
- To remove local data, exit from the tray, back up your own rules and remove only the DivineTrade folders above. Avoid sharing these directories or complete logs.

## Limits

GGG documents public OAuth requirements for standalone API clients and limits support to documented resources. This alpha uses website Trade endpoints. These are outside the published API reference. The rate limiter and local tests do not establish GGG approval or guarantee account safety. See [GGG's developer documentation](https://www.pathofexile.com/developer/docs). For a source review without running the desktop app, use the console tests in the [README](../README.md).
