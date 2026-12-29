# DivineTrade — Path of Exile 2 Overlay

**Spot valuable items you might otherwise miss.** Hover an item and press **Ctrl+D** to see matching community rules, why they matter, and suggested trade searches.

**Windows x64 · English item text · Alpha**

[**Get started**](#installation) · [Watch demo](https://youtu.be/OD1G1LbKRpQ) · [Discord](https://discord.gg/fNJjKJfmEs) · [Suggest a rule](https://github.com/DivineTrade/Divine-Trade/issues/new?template=community-rule.yml)

<p align="center">
  <a href="docs/images/abyss-tablet.webp"><img src="docs/images/abyss-tablet.webp" alt="Abyss Tablet with matching farming strategies and trade searches" width="520"></a>
</p>

DivineTrade highlights **farming-strategy items, crafting opportunities, corruption candidates, and useful bases** — with explanations contributed by the community.

<p align="center">
  <a href="docs/images/sapphire-jewel.webp"><img src="docs/images/sapphire-jewel.webp" alt="Sapphire Jewel crafting opportunity" width="235"></a>
  &nbsp;
  <a href="docs/images/chernobogs-pillar.webp"><img src="docs/images/chernobogs-pillar.webp" alt="Chernobog's Pillar corruption candidate" width="235"></a>
</p>

## Installation

1. Open [**Windows releases**](https://github.com/DivineTrade/Divine-Trade/releases). Choose **DivineTrade-Setup-x64.exe** under the newest app release. If only community data or source code is listed, a Windows build has not been published yet.
2. Run setup and launch **DivineTrade** from the Start menu. Check your league. Your nickname is optional.
3. Hover an item in PoE 2 and press **Ctrl+D**. Look for the gold tray icon. Right-click it and choose **Exit** before updating.

**Prefer a portable copy?** Extract **DivineTrade-Windows-x64.zip** and double-click **DivineTrade.exe**. Keep the extracted folder together. Portable app updates are manual. Both downloads include .NET and run without a console.

**Updates** — During first launch you can turn off app updates and Default Rule Set updates separately. Both start checked in the installer edition. Change them later under **… → Quick setup**. Checks contact GitHub at startup and every 16 hours. The installed app downloads a verified update in the background and applies it on exit. Use **… → Restart and update** to apply it sooner. New default rules load on the next launch.

Windows may show a publisher warning for unsigned alpha builds. Check the source before running. Only use downloads from this repository.

<details>
<summary>Build from source</summary>

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), [download the source](https://github.com/DivineTrade/Divine-Trade/archive/refs/heads/main.zip), extract it and run this command in the extracted folder.

```powershell
dotnet run --project src/DivineTrade.Windows/DivineTrade.Windows.csproj -c Release
```

</details>

## Community rules

The **Default Rule Set** ships with the app. You can enable or disable individual rules.

Create a rule after a trade search or manage your rules with **Ctrl+Alt+R**. To contribute, open a rule and choose **Share rule → Suggest on GitHub** — no JSON editing required. You can also save a rule and share the file on [Discord](https://discord.gg/fNJjKJfmEs).

[**Suggest a rule**](https://github.com/DivineTrade/Divine-Trade/issues/new?template=community-rule.yml) · [Report a bug](https://github.com/DivineTrade/Divine-Trade/issues/new?template=bug.yml)

<details>
<summary>Shortcuts & technical notes</summary>

| Shortcut | Action |
| --- | --- |
| **Ctrl+D** | Inspect item |
| **Ctrl+Alt+D** | Pin inspection |
| **Ctrl+Alt+R** | Community Rules |
| **Esc** | Close overlay |

Rule matching runs locally. Item inspection uses a clipboard shortcut; trade searches send league and filters to the trade website. No DivineTrade login is required. Optional automatic searches and chat hotkeys are off on fresh installs. Trade integration uses experimental website endpoints. [Technical details](docs/Pricing-Engine-Authentication.md) · [Architecture](ARCHITECTURE.md) · [Release guide](docs/Windows-Releases.md)

</details>

DivineTrade is not affiliated with or endorsed by Grinding Gear Games. Inspired by [Exiled Exchange 2](https://github.com/Kvan7/Exiled-Exchange-2). [Attribution](docs/EE2-MIT.txt) · [License](LICENSE)
