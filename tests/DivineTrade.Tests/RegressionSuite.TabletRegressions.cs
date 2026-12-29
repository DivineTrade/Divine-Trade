// SPDX-License-Identifier: GPL-3.0-only
using DivineTrade.Core;
using DivineTrade.Windows;
using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class RegressionSuite
{
    private void TabletRegressions()
    {
        // A no-hit rare tablet still has a complete, editable exact comparison.
        Test("Delirium tablet: real clipboard, four mods, uses, no rule hit, full compact visibility",()=>{
            var game=GameCatalogs.Default;
            foreach(var itemClass in new[]{"Tablet","Tablets","Precursor Tablets"})
            {
                Equal(true,game.Parser.TryParse(Fixture("delirium-tablet.txt").Replace("Item Class: Tablet","Item Class: "+itemClass),out var item));
                Equal("Delirium Tablet",item!.CanonicalBaseType);
                Equal(10,item.TabletUses);
                var analysis=game.Analyze(item);
                var hits=ParseRules(CommunityPackText()).Evaluate(analysis,"Conquerors of Wraeclast");
                Equal(0,hits.Matches.Count);
                var rolls=analysis.Rows.Where(r=>CommunitySearchSelection.IsTabletAffix(item,r)).ToArray();
                Equal(4,rolls.Length);
                Equal(true,rolls.All(r=>r.InspectionResolution?.Resolved==true));
                Equal("11,17,80,30",string.Join(",",rolls.Select(r=>r.Actual)));
                var layout=InspectionPageLayout.For(item);
                var header=layout.Header(item);
                Equal("Delirium Tablet",header.Name);
                Equal("",header.Suffix);
                var rows=analysis.Rows.Select(r=>new InspectionRow(r,r.Key.StartsWith("mod:") ?
                    item.Modifiers[int.Parse(r.Key.Split(':')[1])]:null,false,false)).ToArray();
                var hidden=layout.Hidden(item,rows);
                Equal(true,rolls.All(r=>!hidden.Contains(r.Key)));
                Equal(false,hidden.Contains("pseudo:tablet-uses"));
            }
            var upgraded=Fixture("delirium-tablet.txt").Replace("11(10-15)%","13(10-15)%");
            Equal(true,game.Parser.TryParse(upgraded,out var better));
            Equal(true,ParseRules(CommunityPackText()).Evaluate(game.Analyze(better!),"Conquerors of Wraeclast").Matches.Any(m=>m.Id=="delirium-bosses-effectiveness"));
        });
        Test("Delirium tablet: exact current rolls can auto-search without rarity, incomplete drafts cannot",()=>{
            var game=GameCatalogs.Default;
            Equal(true,game.Parser.TryParse(Fixture("delirium-tablet.txt"),out var item));
            var analysis=game.Analyze(item!);
            var initial=analysis.Rows.Select(r=>new TradeFilterChoice(r,r.DefaultSelected,TradeFilters.SuggestedMinimum(r,90),
                Option:r.Option??"",TradeId:r.IsStat?(r.InspectionResolution??CanonicalStatResolver.Resolve(game.Trade,r,null,item)).Id??"":"")).ToArray();
            var choices=CommunitySearchSelection.TabletRolls(item!,initial);
            var draft=new TradeDraft("Conquerors of Wraeclast","securable","any",choices);
            Equal(false,choices.Single(c=>c.Row.Field==TradeField.Rarity).Selected);
            Equal("10,11,17,30,80",string.Join(",",choices.Where(c=>c.Selected&&c.Row.IsStat).Select(c=>int.Parse(c.Minimum)).Order()));
            var gate=new EndgameInspectionSearch();
            Equal(true,gate.TrySchedule(item!,draft,true));
            Equal(true,gate.TryConsume(draft,true));
            Equal(false,gate.TryConsume(draft,true));
            foreach(var change in new Func<TradeFilterChoice,TradeFilterChoice>[] {
                c=>c.Row.Key=="mod:1:0"?c with {Selected=false}:c,
                c=>c.Row.Key=="mod:1:0"?c with {Minimum="10"}:c,
                c=>c.Row.Key=="mod:1:0"?c with {TradeId=""}:c,
                c=>c.Row.Key=="pseudo:tablet-uses"?c with {Selected=false}:c,
                c=>c.Row.Field==TradeField.BaseType?c with {Option="Breach Tablet"}:c })
                Equal(false,new EndgameInspectionSearch().TrySchedule(item!,draft with {Choices=choices.Select(change).ToArray()},true));
            Equal(0,TradeFilters.Build(draft).Warnings.Count);
            Equal(false,new EndgameInspectionSearch().TrySchedule(item!,draft,false));
        });
        Test("Tablet with unfamiliar modifier retains the visible row but skips it in current-roll draft",()=>{
            var game=GameCatalogs.Default;
            var text=Fixture("delirium-tablet.txt").Replace("Delirium Encounters in Map are 30(15-30)% more likely to spawn Unique Bosses","A never before observed modifier 30%");
            Equal(true,game.Parser.TryParse(text,out var item));
            var analysis=game.Analyze(item!);
            var mod=analysis.Rows.Single(r=>r.Label.Contains("never before observed"));
            Equal(true,CommunitySearchSelection.IsTabletAffix(item!,mod));
            Equal(false,mod.InspectionResolution!.Resolved);
            var snapshot=new InspectionRow(mod,item!.Modifiers.Last(),false,false,false);
            Equal(false,InspectionPageLayout.For(item).Hidden(item,[snapshot]).Contains(mod.Key));
            var choice=CommunitySearchSelection.TabletRolls(item,[new TradeFilterChoice(mod,false)]).Single();
            Equal(false,choice.Selected);
        });
    }
}
