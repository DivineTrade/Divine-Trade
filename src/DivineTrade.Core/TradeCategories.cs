// SPDX-License-Identifier: GPL-3.0-only
namespace DivineTrade.Core;

public sealed record TradeCategory(string Id, string Label);

// Explicit English clipboard classes and browser-query protocol IDs. No fuzzy
// inference, live data retrieval or inferred category for unknown classes.
// Reference: EE2 renderer/src/web/price-check/trade/pathofexile-trade.ts,
// CATEGORY_TO_TRADE_ID (reviewed 2026-12-15). Browser acceptance remains a smoke test.
public static class TradeCategories
{
    private static readonly Dictionary<string, TradeCategory> Categories = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Two Hand Swords"] = new("weapon.twosword", "Two-handed Sword"),
        ["One Hand Swords"] = new("weapon.onesword", "One-handed Sword"),
        ["Two Hand Axes"] = new("weapon.twoaxe", "Two-handed Axe"),
        ["One Hand Axes"] = new("weapon.oneaxe", "One-handed Axe"),
        ["Two Hand Maces"] = new("weapon.twomace", "Two-handed Mace"),
        ["One Hand Maces"] = new("weapon.onemace", "One-handed Mace"),
        ["Bows"] = new("weapon.bow", "Bow"),
        ["Crossbows"] = new("weapon.crossbow", "Crossbow"),
        ["Wands"] = new("weapon.wand", "Wand"),
        ["Sceptres"] = new("weapon.sceptre", "Sceptre"),
        ["Staves"] = new("weapon.staff", "Staff"),
        ["Warstaves"] = new("weapon.warstaff", "Warstaff"),
        ["Daggers"] = new("weapon.dagger", "Dagger"),
        ["Spears"] = new("weapon.spear", "Spear"),
        ["Flails"] = new("weapon.flail", "Flail"),
        ["Rings"] = new("accessory.ring", "Ring"),
        ["Amulets"] = new("accessory.amulet", "Amulet"),
        ["Belts"] = new("accessory.belt", "Belt"),
        ["Body Armours"] = new("armour.chest", "Body Armour"),
        ["Boots"] = new("armour.boots", "Boots"),
        ["Gloves"] = new("armour.gloves", "Gloves"),
        ["Helmets"] = new("armour.helmet", "Helmet"),
        ["Quivers"] = new("armour.quiver", "Quiver"),
        ["Shields"] = new("armour.shield", "Shield"),
        ["Foci"] = new("armour.focus", "Focus"),
        ["Bucklers"] = new("armour.buckler", "Buckler"),
        ["Traps"] = new("weapon.trap", "Trap"),
        ["Talismans"] = new("weapon.talisman", "Talisman"),
        ["Waystones"] = new("map.waystone", "Waystone"),
        ["Precursor Tablets"] = new("map.tablet", "Precursor Tablet"),
        ["Tablet"] = new("map.tablet", "Precursor Tablet"),
        ["Tablets"] = new("map.tablet", "Precursor Tablet"),
        ["Relics"] = new("sanctum.relic", "Relic"),
        ["Sanctified Relics"] = new("sanctum.relic", "Relic"),
        ["Trial Coins"] = new("map.barya", "Trial Coin"),
        ["Ultimatums"] = new("map.ultimatum", "Ultimatum"),
        ["Inscribed Ultimatum"] = new("map.ultimatum", "Ultimatum"),
        ["Inscribed Ultimatums"] = new("map.ultimatum", "Ultimatum"),
        ["Life Flasks"] = new("flask", "Life Flask"),
        ["Mana Flasks"] = new("flask", "Mana Flask"),
        ["Charms"] = new("flask.charm", "Charm"),
        ["Skill Gems"] = new("gem.activegem", "Skill Gem"),
        ["Support Gems"] = new("gem.supportgem", "Support Gem"),
        ["Meta Gems"] = new("gem.metagem", "Meta Gem"),
        ["Jewels"] = new("jewel", "Jewel")
    };
    public static IReadOnlyList<string> ItemClasses => Categories.Keys.OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).ToArray();
    public static TradeCategory? ForItemClass(string itemClass) => Categories.GetValueOrDefault(itemClass.Trim());
    public static TradeCategory? ForId(string? id) => Categories.Values.FirstOrDefault(c => c.Id == id);
}
