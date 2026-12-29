// SPDX-License-Identifier: GPL-3.0-only
using DivineTrade.Core;
using DivineTrade.Windows;
using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class RegressionSuite
{
    private void InspectorPresentationFeedback()
    {
        Test("Market icons use the quoted unit independently for stack, each and volume",()=>{
            var market=new EconomyReference(17.51m,"exalted",null,100,DateTimeOffset.UnixEpoch,true)
                { Rates=new() {["divine"]=.01m,["chaos"]=.5m} };
            Equal((17.51m,"exalted"),market.Quote(market.UnitPrice,"Auto"));
            Equal((17.51m,"divine"),market.Quote(market.StackPrice!.Value,"Auto"));
            Equal((108.6m,"divine"),market.Quote(10860m,"Auto"));
            Equal((8.755m,"chaos"),market.Quote(market.UnitPrice,"Chaos"));
            Equal((240m,"exalted"),market.Quote(240m,"Exalted"));
            Equal((2.4m,"divine"),market.Quote(240m,"Divine"));
        });
        Test("Inspector layout shares compact, expanded and listing contracts across item types",()=>{
            var ring=Parse(Fixture("storm-grip.txt"));
            var page=InspectionPageLayout.For(ring);
            Equal(true,page.HasModeSwitch);
            Equal(false,page.BaseMode);
            Equal(true,page.AsBase().BaseMode);
            Equal(false,page.BaseMode);
            Equal("Storm Grip",page.Header(ring).Name);
            Equal(" · Ring",page.Header(ring).Suffix);
            Equal("",page.AsBase().Header(ring).Suffix);
            Equal(true,page.AsBase().Header(ring).Caption.Contains("Unset Ring"));
            Equal("All mods",InspectionPageLayout.ToggleLabel(false,0));
            Equal("All mods · 3",InspectionPageLayout.ToggleLabel(false,3));
            Equal("Compact view",InspectionPageLayout.ToggleLabel(true,3));
            var items=new[]{
                ring,ring with {Rarity="Unique"},Parse(Fixture("celestial-invocation.txt")),
                Parse("Item Class: Skill Gems\nRarity: Gem\nHerald of Thunder\n--------\nLevel: 19"),
                Parse("Item Class: Stackable Currency\nRarity: Currency\nExalted Orb\n--------\nStack Size: 5/20"),
                ring with {Rarity="Unknown",ItemClass="Unknown"}};
            Equal(Enum.GetValues<InspectionKind>().Length,items.Select(InspectionLayout.Kind).Distinct().Count());
            foreach(var item in items)
            {
                var layout=InspectionPageLayout.For(item);
                Equal(layout.Columns.Count,layout.ColumnWidths.Count);
                Equal(true,layout.ColumnWidths.All(x=>x>0));
                Equal(layout.Kind!=InspectionKind.Currency,layout.ShowCorruption);
                Equal(!InspectionLayout.IdentityOnly(layout.Kind),layout.ShowRarity);
                var selected=new TradeFilterRow("mod:0:0",TradeField.ExactStat,"test",null,null,"");
                Equal(0,layout.Hidden(item,[new(selected,null,true,false)]).Count);
                Equal(0,layout.Hidden(item,[new(selected,null,false,true)]).Count);
            }
        });
        Test("Compact tablet hides only the identical base and inactive implicit, never edits the draft",()=>{
            var tablet=Parse(Fixture("celestial-invocation.txt"));
            var layout=InspectionPageLayout.For(tablet);
            Equal(true,layout.Tablet);
            Equal("Abyss Tablet",layout.Header(tablet).Name);
            var basis=new TradeFilterRow("base",TradeField.BaseType,"Base",null,"Abyss Tablet","");
            var implicitRow=new TradeFilterRow("mod:0:0",TradeField.ExactStat,"Adds Abysses",null,null,"");
            var rows=new InspectionRow[]{new(basis,null,true,false),
                new(implicitRow,tablet.Modifiers.First(x=>x.Kind==ModifierKind.Implicit),false,false)};
            var hidden=layout.Hidden(tablet,rows);
            Equal(true,hidden.SetEquals(["base","mod:0:0"]));
            Equal(0,layout.Hidden(tablet,[rows[0] with {CurrentOption="Other"},rows[1] with {Selected=true}]).Count);
            Equal(0,layout.AsBase().Hidden(tablet,rows).Count);
            Equal(true,rows[0].Selected);
            Equal(false,rows[1].Selected);
        });
        Test("All category motions use the same 2100 ms visible clock and fade",()=>{
            Equal(2100,HighlightBurstTimeline.DurationMs);
            Equal(0d,HighlightBurstTimeline.Opacity(0));
            Equal(1d,HighlightBurstTimeline.Opacity(.5));
            Equal(0d,HighlightBurstTimeline.Opacity(1));
            Equal("shatter",HighlightCategories.All["corruption-gamba"].Motion);
            var clock=new HighlightBurstTimeline();
            foreach(var category in HighlightCategories.All.Values)
            {
                Equal(true,category.Icon.Length>0 && category.Motion.Length>0);
                clock.Arm(0);
                Equal(true,clock.TryFrame(1000,out _));
                Equal(true,clock.TryFrame(2050,out var elapsed));
                Equal(.5,HighlightBurstTimeline.Progress(elapsed));
                Equal(false,clock.IsExpired(3099));
                Equal(true,clock.IsExpired(3100));
            }
        });
        Test("burst clock begins at first visible render instead of hotkey or layout time", () =>
        {
            var t=new HighlightBurstTimeline();
            Equal(false,t.TryFrame(0,out _));t.Arm(100);
            Equal(false,t.IsExpired(1400));
            Equal(true,t.TryFrame(1400,out var elapsed));Equal(0d,elapsed);
            Equal(true,t.TryFrame(1400+HighlightBurstTimeline.FractureMs,out elapsed));
            Equal((double)HighlightBurstTimeline.FractureMs,elapsed);
            Equal(false,t.IsExpired(1400+HighlightBurstTimeline.DurationMs-1));
            Equal(true,t.IsExpired(1400+HighlightBurstTimeline.DurationMs));
            t.Arm(6000);Equal(false,t.TryFrame(6000+HighlightBurstTimeline.MaxWaitForFrameMs,out _));
            t.Arm(10000);t.Reset();Equal(false,t.TryFrame(10000,out _));
        });
        Test("highlight celebration only marks first visible category hit and normalizes clipboard line endings", () =>
        {
            var gate=new HighlightFeedbackGate();
            string raw=Fixture("community-dagger-plate-piercer.txt");
            Equal(false,gate.TryTrigger(raw,null,true,true)); // no match
            Equal(false,gate.TryTrigger(raw,"crafting-base",false,true)); // both effects off
            Equal(true,gate.TryTrigger(raw,"crafting-base",true,true));
            Equal(false,gate.TryTrigger(raw.Replace("\r\n","\n").Replace("\n","\r\n")+"\r\n","crafting-base",true,true));
            Equal(false,gate.TryTrigger(raw,"mod-combination",true,true)); // one effect for several categories
            Equal(true,gate.TryTrigger(raw,"crafting-base",true,false)); // user explicitly allows repeats
            Equal(true,gate.TryTrigger(raw.Replace("21(20-22)","22(20-22)"),"crafting-base",true,true));
            Equal(true,new HighlightFeedbackGate().TryTrigger(raw,"crafting-base",true,true)); // new app session
        });
        Test("highlight celebration is bounded and fails quiet at capacity in first-only mode", () =>
        {
            var gate=new HighlightFeedbackGate(2);
            Equal(true,gate.TryTrigger("item 1","crafting-base",true,true));
            Equal(true,gate.TryTrigger("item 2","chancing-base",true,true));
            Equal(false,gate.TryTrigger("item 3","mod-combination",true,true));
            Equal(false,gate.TryTrigger("item 1","crafting-base",true,true));
            Equal(true,gate.TryTrigger("item 3","mod-combination",true,false));
            Equal(false,gate.TryTrigger("item 4","legacy",true,false));
        });
        Test("original WAV resource supports private playback volume without changing the source", () =>
        {
            var wav=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"fixtures","HighlightTink.wav"));
            var original=(byte[])wav.Clone();
            var silent=HighlightSoundWave.WithVolume(wav,0);
            var half=HighlightSoundWave.WithVolume(wav,50);
            Equal(true,silent.Skip(44).All(b=>b==0));
            Equal(true,wav.SequenceEqual(original));
            Equal(true,wav.Take(44).SequenceEqual(half.Take(44)));
            Equal(true,wav.SequenceEqual(HighlightSoundWave.WithVolume(wav,100)));
            for(int i=44;i<wav.Length;i+=2)
            {
                short src=System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(i,2));
                short actual=System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(half.AsSpan(i,2));
                Equal((short)(src/2),actual);
            }
            Throws<InvalidDataException>(()=>HighlightSoundWave.WithVolume(new byte[64],50));
            Throws<ArgumentOutOfRangeException>(()=>HighlightSoundWave.WithVolume(wav,101));
        });
        Test("highlight feedback preferences are default-on once, compatible with older settings and persist", () => InTemp(dir=>
        {
            var path=Path.Combine(dir,"settings.json");
            File.WriteAllText(path,"""{"SchemaVersion":1,"League":"Standard","ManualMinimumPercent":90}""");
            var value=PriceCheckSettings.Load(path,"Standard",out var warning);
            Equal<string?>(null,warning);
            Equal(true,value.HighlightAnimation);Equal(true,value.HighlightSound);
            Equal(true,value.HighlightOncePerItem);Equal(50,value.HighlightVolumePercent);
            var custom=value with { HighlightAnimation=false, HighlightSound=false, HighlightOncePerItem=false, HighlightVolumePercent=15, HighlightSoundPath=@"C:\Sounds\divine.wav" };
            custom.Save(path);Equal(custom,PriceCheckSettings.Load(path,"Standard",out warning));
            Throws<InvalidDataException>(()=>(custom with { HighlightVolumePercent=101 }).Save(path));
        }));
    }
}
