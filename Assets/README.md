# DivineTrade assets

The Windows app, rule previews and live effects use this directory. The project keeps WPF resource paths under Assets/. The old src/DivineTrade.Windows/Assets directory is unused after upgrading.

| File | Purpose |
| --- | --- |
| DivineTrade.png and DivineTrade.ico | App, startup and tray |
| DivineTrade-original.png | Editable source excluded from the build |
| VaalGamba.png | Corruption badge and animation |
| DivineOrb.png and ExaltedOrb.png | Market prices, stack values and volume |
| OrbOfChance.png | Chance badge and animation |
| Icons.xaml | Rune, check marks and arrows |
| HighlightArtwork.cs | Shared highlight geometries, brushes and image mapping |
| HighlightTink.wav | Embedded alert and audio test fixture |

Keep category metadata and text glyphs in data/highlight-categories.json. Animation timing lives in HighlightBurstTimeline.

## Branding and audio

`DivineTrade-original.png` is the selected original generated artwork, approved by the project owner. It is an independently generated coin-like design inspired by the Divine Orb, not a copy of the game icon or an APT asset. `DivineTrade.png` preserves the design and removes only the outer background, with a square transparent canvas. `DivineTrade.ico` is derived from that PNG and contains 16, 20, 24, 32, 40, 48, 64, 96, 128 and 256 pixel frames.

The PNG and ICO are WPF resources; the ICO is also the executable icon. The original source raster is retained for editing, not embedded or published as application content. No fonts or game assets are bundled by this branding change. The project remains GPL-3.0-only; game-related trademark and release clearance remains separate.

- `HighlightTink.wav`: original, procedurally synthesized 0.36 s notification chime by `Core/tools/generate-highlight-tink.py` (offline stdlib-only). No third-party or game audio samples; embedded into the Windows application.

## Crafting icons

The PNGs in Crafting are local, transparent previews up to 64 × 64 px. The
English crafting catalogue maps each item to an icon stem. Several tiers
share artwork. Crafting/sources.json records the upstream WebP for each stem.

The exchange overview for Conquerors of Wraeclast supplied the item names,
market categories and assets.poe.ninja URLs. Additional items use PoE2DB
artwork (db- prefix). No prices are bundled. Visible materials show prices from the current
league cache. Missing or expired categories load through the shared poe.ninja
client after a short delay. Hovering alone never sends another request.

Path of Exile 2 artwork belongs to Grinding Gear Games. The code licence
does not grant rights to the artwork. Check distribution permissions before
publishing a release containing these images.
