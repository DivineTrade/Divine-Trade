// SPDX-License-Identifier: GPL-3.0-only
using DivineTrade.Core;
using DivineTrade.Windows;
using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class RegressionSuite
{
    private void ParserDamage()
    {
        Test("demo full DPS, physical/elemental/chaos, identity, raw", () => { var raw = Fixture("rare-bow.txt"); var i = Parse(raw); var d = calculator.Calculate(i); Equal<decimal?>(412.5m,d.Total); Equal<decimal?>(240m,d.Physical); Equal<decimal?>(142.5m,d.Elemental); Equal<decimal?>(30m,d.Chaos); Equal("Dread Branch",i.Name); Equal("Example Bow",i.BaseType); Equal(raw,i.RawText); Equal("Corrupted",i.States.Single()); Equal(7,i.OtherSections.Sum(s=>s.Lines.Count)); });
        Test("armour has properties but no DPS", () => { var i = Parse(Fixture("armour.txt")); Equal<decimal?>(null,calculator.Calculate(i).Total); Equal("900 (augmented)",i.Properties.Single(x=>x.Label=="Armour").Value); });
        Test("individual elemental and chaos", () => { var d=Calc("Fire Damage: 10-20\nCold Damage: 20-40\nLightning Damage: 1-99\nChaos Damage: 5-15\nAttacks per Second: 2"); Equal<decimal?>(210m,d.Total); Equal<decimal?>(190m,d.Elemental); Equal(4,d.Breakdown.Count); });
        Test("aggregate and typed not double counted", () => { var d=Calc("Physical Damage: 10-20\nElemental Damage: 10-30\nFire Damage: 10-20\nCold Damage: 0-10\nAttacks per Second: 2"); Equal<decimal?>(70m,d.Total); Equal(3,d.Breakdown.Count); Equal(0,d.Warnings.Count); });
        Test("aggregate disagreement warning", () => { var d=Calc("Elemental Damage: 10-30\nFire Damage: 10-20\nAttacks per Second: 1"); Equal<decimal?>(20m,d.Total); Equal(1,d.Breakdown.Count); Equal(1,d.Warnings.Count); });
        Test("missing rate", () => Equal<decimal?>(null,Calc("Physical Damage: 10-20").Total));
        Test("malformed range", () => Equal<decimal?>(null,Calc("Physical Damage: 20-10\nAttacks per Second: 2").Total));
        Test("duplicate property", () => Equal<decimal?>(null,Calc("Physical Damage: 10-20\nPhysical Damage: 20-30\nAttacks per Second: 2").Total));
        Test("zero rate", () => Equal<decimal?>(null,Calc("Physical Damage: 10-20\nAttacks per Second: 0").Total));
        Test("unicode ranges and annotations", () => Equal<decimal?>(45m,Calc("Physical Damage: 10–20 (augmented)\nAttacks per Second: 3 (augmented)").Total));
        Test("CRLF + BOM", () => Equal("Dread Branch",Parse("\uFEFF"+Fixture("rare-bow.txt").Replace("\r\n","\n").Replace("\n","\r\n")).Name));
        Test("non item rejected", () => Equal(false,parser.TryParse("ordinary text",out _)));
        Test("unknown damage label fails closed", () => Equal<decimal?>(null,Calc("Physical Damage: 10-20\nMystery Damage: 4-10\nAttacks per Second: 2").Total));
        Test("unknown modifiers preserved", () => { var item=Parse("Item Class: Rings\nRarity: Normal\nUnknown Ring\n--------\nItem Level: 80\n--------\nA brand new modifier from a future patch"); Equal("A brand new modifier from a future patch",item.OtherSections.Single().Lines.Single()); });
        Test("local modifiers not reapplied", () => Equal<decimal?>(30m,Calc("Physical Damage: 10-20\nAttacks per Second: 2\n--------\n200% increased Physical Damage\n40% increased Attack Speed").Total));
        Test("catalog candidates remain ambiguous", () => { string path=Path.GetTempFileName(); try { File.WriteAllText(path,"""{"result":[{"label":"Explicit","entries":[{"id":"explicit.a","text":"+# to maximum Life"}]},{"label":"Implicit","entries":[{"id":"implicit.b","text":"+# to maximum Life"}]}]}"""); var cat=TradeStatCatalog.Load(path); Equal(2,cat.Count); Equal(2,cat.Candidates("+100 to maximum Life").Count); Equal(0,cat.Candidates("new mod").Count); } finally {File.Delete(path);} });
        Test("trade stats source overrides explicit affix kind", () => { string path=Path.GetTempFileName(); try { File.WriteAllText(path,"""{"result":[{"label":"Explicit","entries":[{"id":"explicit.a","text":"+# to maximum Life"}]},{"label":"Desecrated","entries":[{"id":"desecrated.b","text":"+# to maximum Life"}]},{"label":"Crafted","entries":[{"id":"crafted.c","text":"+# to maximum Life"}]}]}"""); var cat=TradeStatCatalog.Load(path); Equal("desecrated.b",cat.Candidates("+123 to maximum Life",ModifierKind.Prefix,"Desecrated").Single().Id); Equal("crafted.c",cat.Candidates("+123 to maximum Life",ModifierKind.Suffix,"Crafted").Single().Id); Equal("explicit.a",cat.Candidates("+123 to maximum Life",ModifierKind.Prefix,null).Single().Id); Equal(0,cat.Candidates("+123 to maximum Life",ModifierKind.Prefix,"Fractured").Count); } finally {File.Delete(path);} });
        Test("Torment Impaler screenshot regression", () => { var raw=Fixture("torment-impaler-reconstructed.txt"); var item=Parse(raw); var d=calculator.Calculate(item); Equal<decimal?>(237m,d.Total); Equal<decimal?>(230.4m,d.Physical); Equal<decimal?>(6.6m,d.Elemental); Equal<decimal?>(0m,d.Chaos); Equal<decimal?>(1.20m,d.AttacksPerSecond); Equal(0,d.Warnings.Count); Equal("1-10 (lightning)",item.Properties.Single(p=>p.Label=="Lightning Damage").Value); Equal(raw,item.RawText); });
        Test("each elemental range has its own annotation", () => { var d=Calc("Elemental Damage: 10-20 (fire), 20-40 (cold), 1-99 (lightning)\nAttacks per Second: 2"); Equal<decimal?>(190m,d.Total); });
        Test("multiple trailing numeric annotations", () => Equal<decimal?>(11m,Calc("Lightning Damage: 1-10 (lightning) (augmented)\nAttacks per Second: 2").Total));
        Test("unknown numeric annotation fails closed", () => Equal<decimal?>(null,Calc("Lightning Damage: 1-10 (unknown)\nAttacks per Second: 2").Total));
        Test("embedded annotation cannot join malformed numbers", () => Equal<decimal?>(null,Calc("Lightning Damage: 1(augmented)0-20\nAttacks per Second: 2").Total));
    }
}
