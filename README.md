# DivineTrade — Path of Exile 2 Overlay

**Spot valuable items you might otherwise miss.** Hover an item and press **Ctrl+D** to see matching community rules, why they matter, and suggested trade searches.

**Windows x64 · English item text · Alpha**

[**Get started**](#installation) · [Watch demo](https://youtu.be/OD1G1LbKRpQ) · [Discord](https://discord.gg/fNJjKJfmEs) · [Suggest a rule](https://github.com/DivineTrade/Divine-Trade/issues/new?template=community-rule.yml)

<p align="center">
  <a href="docs/images/abyss-tablet.webp"><img src="docs/images/abyss-tablet.webp" alt="Tablet strategies — Abyss Tablet with matching farming strategies and trade searches" width="520"></a>
</p>

### More examples

Click any screenshot to enlarge it. Prices shown are example listings.

High-roll uniques | Mod combinations | Sniping items
:---:|:---:|:---:
[![High-roll uniques](docs/images/high-roll-uniques.webp)](docs/images/high-roll-uniques.webp) | [![Mod combinations](docs/images/mod-combinations.webp)](docs/images/mod-combinations.webp) | [![Sniping items](docs/images/sniping-items.webp)](docs/images/sniping-items.webp)
**Crafting bases** | **Corruption gamba** | **Chancing bases**
[![Crafting bases](docs/images/sapphire-jewel.webp)](docs/images/sapphire-jewel.webp) | [![Corruption gamba](docs/images/chernobogs-pillar.webp)](docs/images/chernobogs-pillar.webp) | [![Chancing bases](docs/images/utility-belt.webp)](docs/images/utility-belt.webp)

## Installation

1. Open [**Windows releases**](https://github.com/DivineTrade/Divine-Trade/releases). Choose **DivineTrade-Setup-x64.exe** under the newest app release. If only community data or source code is listed, a Windows build has not been published yet.
2. Run setup and launch **DivineTrade** from the Start menu. Check your league. Your nickname is optional.
3. Hover an item in PoE 2 and press **Ctrl+D**. The [gold tray icon](docs/images/system-tray.webp) shows DivineTrade is running. Right-click it to exit.

**Prefer a portable copy?** Extract **DivineTrade-Windows-x64.zip** and double-click **DivineTrade.exe**. Keep the extracted folder together. Portable app updates are manual. Both downloads include .NET and run without a console.

**Updates** — During first launch you can turn off app updates and Default Rule Set updates separately. Both start checked in the installer edition. Change them later under **Settings → Updates via GitHub**. Checks contact GitHub at startup and every 16 hours. The installed app downloads a verified update in the background and applies it on exit. Use **tray icon → Restart and update** to apply it sooner. New default rules load on the next launch.

Windows may show a publisher warning for unsigned alpha builds. Check the source before running. Only use downloads from this repository.

<details>
<summary>Build from source</summary>

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), [download the source](https://github.com/DivineTrade/Divine-Trade/archive/refs/heads/main.zip), extract it and run this command in the extracted folder.

```powershell
dotnet run --project src/DivineTrade.Windows/DivineTrade.Windows.csproj -c Release
```

</details>

## Community rules

[Browse the categories](docs/images/community-rules.webp) in the bundled **Default Rule Set**. These starter rules reflect personal picks and community strategies. You can enable or disable individual rules.

Create a rule after a trade search or manage your rules with **Rules** or **Ctrl+Alt+R**. To contribute, open a rule and choose **Share rule → Suggest on GitHub** — no JSON editing required. You can also save a rule and share the file on [Discord](https://discord.gg/fNJjKJfmEs).

[**Suggest a rule**](https://github.com/DivineTrade/Divine-Trade/issues/new?template=community-rule.yml) · [Report a bug](https://github.com/DivineTrade/Divine-Trade/issues/new?template=bug.yml)

## Privacy and trade access

DivineTrade uses a global keyboard hook for shortcuts. Inspecting an item triggers a copy in PoE 2 and reads the item from the clipboard. Rules run locally. Chat hotkeys and automatic searches start off.

Searches send your league, filters and listing IDs to the PoE trade website without account cookies. The in-app search uses undocumented website endpoints. GGG approval is unconfirmed. [Developer guidelines](https://www.pathofexile.com/developer/docs)

Turning off manual search history still leaves a local rule journal with item fingerprints, matched rules and rule search results. [Data and storage](docs/Pricing-Engine-Authentication.md)

<details>
<summary>Shortcuts & technical notes</summary>

| Shortcut | Action |
| --- | --- |
| **Ctrl+D** | Inspect item |
| **Ctrl+Alt+D** | Pin inspection |
| **Ctrl+Alt+R** | Community Rules |
| **Esc** | Close overlay |

[Technical details](docs/Pricing-Engine-Authentication.md) · [Architecture](ARCHITECTURE.md) · [Release guide](docs/Windows-Releases.md)

</details>

DivineTrade is not affiliated with or endorsed by Grinding Gear Games. Inspired by [Exiled Exchange 2](https://github.com/Kvan7/Exiled-Exchange-2). [Attribution](docs/EE2-MIT.txt) · [License](LICENSE)
