// SPDX-License-Identifier: GPL-3.0-only
using DivineTrade.Core;
using DivineTrade.Windows;
using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class RegressionSuite
{
    private void CaptureAndPresence()
    {
        Test("held shortcut gets one release before copy without any Alt injection", () => {
            foreach(var chord in new[]{CopyChord.ReuseControl, CopyChord.ReuseBoth}) {
                var keys=CopySequence.Build(chord,true);
                Equal(3,keys.Length);
                Equal(new CopyStroke(CopyKey.Inspect,true),keys[0]);
                Equal(new CopyStroke(CopyKey.C,false),keys[1]);
                Equal(new CopyStroke(CopyKey.C,true),keys[2]);
            }
        });
        Test("full copy balances synthetic Ctrl, never presses inspect", () => {
            var keys=CopySequence.Build(CopyChord.FullChord,true);
            Equal(5,keys.Length);
            Equal(new CopyStroke(CopyKey.Control,false),keys[1]);
            Equal(new CopyStroke(CopyKey.Control,true),keys[4]);
            Equal(0,CopySequence.Cleanup(keys,5).Length);
        });
        Test("partial copy cleanup never sends another inspect release", () => {
            var keys=CopySequence.Build(CopyChord.FullChord,true);
            var cleanup=CopySequence.Cleanup(keys,3);
            Equal(2,cleanup.Length);
            Equal(new CopyStroke(CopyKey.C,true),cleanup[0]);
            Equal(new CopyStroke(CopyKey.Control,true),cleanup[1]);
        });
        Test("repeated pinned inspections leave physical key up visible", () => {
            var key=new InspectKeyState();
            for(int i=0;i<5;i++){
                Equal(InspectPress.Pinned,key.Update(false,false,true,true));
                Equal(InspectPress.Consume,key.Update(false,true,false,false));
                Equal(InspectPress.Pass,key.Update(true,true,false,false));
                Equal(false,key.Captured);
            }
        });
        Test("basic and blocked copy remain available", () => { Equal(2,CopySequence.Build(CopyChord.ReuseControl,false).Length); Equal(0,CopySequence.Build(CopyChord.Blocked,true).Length); });
        Test("legacy settings default to advanced copy with opt out", () => { Equal(true,JsonSerializer.Deserialize<InspectorSettings>("{}")!.AdvancedCopy); Equal(false,JsonSerializer.Deserialize<InspectorSettings>("{\"AdvancedCopy\":false}")!.AdvancedCopy); });
        Test("crafted rank is distinct from tier and rendered as C", () => { var i=Parse("Item Class: Bows\nRarity: Rare\nName\nBase\n--------\n{ Master Crafted Prefix Modifier \"Example\" (Rank: 1) }\n10(8-12)% increased Example (crafted)"); var g=i.Modifiers.Single(); Equal(ModifierKind.Prefix,g.Kind); Equal<int?>(1,g.CraftedRank); Equal<int?>(null,g.Tier); Equal("C1",ModifierVisual.Label(g)); });
        Test("noncrafted rank not accepted as a tier", () => { var i=Parse("Item Class: Bows\nRarity: Rare\nName\nBase\n--------\n{ Prefix Modifier (Rank: 2) }\n10% increased Example"); var g=i.Modifiers.Single(); Equal<int?>(null,g.Tier); Equal<int?>(null,g.CraftedRank); });
        Test("compact demo preserves DPS and crafted label", () => { var i=Parse(Fixture("compact-affixes.txt")); Equal<decimal?>(545.4m,calculator.Calculate(i).Total); Equal("C1",ModifierVisual.Label(i.Modifiers.Single(g=>g.CraftedRank==1))); Equal(1,ModifierVisual.Arrange(i.Modifiers).Count(r=>r.SeparatorBefore)); });
        Test("startup banner is centered above the lower fifth at 150% DPI",()=>{
            var view=new ScreenBounds(-1920,0,0,1080);
            Equal<PresencePlacement?>(new(-1185,744,120,450),PresenceLayout.Startup(view,view,144));
            Equal<PresencePlacement?>(null,PresenceLayout.Startup(new(-100,0,0,100),view,96));
        });
        Test("inspector stays high while results grow and fits shorter screens",()=>{
            Equal((710,90),PresenceLayout.Inspector(new(0,0,1920,1080),500,400));
            Equal((710,90),PresenceLayout.Inspector(new(0,0,1920,1080),500,900));
            Equal((390,16),PresenceLayout.Inspector(new(0,0,1280,720),500,704));
        });
        Test("presence requires matching nonzero foreground game", () => { Equal(true, PresenceLayout.IsActive(new IntPtr(42), new IntPtr(42))); Equal(false, PresenceLayout.IsActive(new IntPtr(42), new IntPtr(43))); Equal(false, PresenceLayout.IsActive(IntPtr.Zero, IntPtr.Zero)); });
        Test("presence anchors to upper right of window client rather than screen", () => Equal<PresencePlacement?>(new PresencePlacement(956,112,32), PresenceLayout.Place(new(200,100,1000,700), new(0,0,1920,1080), 96)));
        Test("presence scales margin and icon at 150 percent DPI", () => Equal<PresencePlacement?>(new PresencePlacement(934,118,48), PresenceLayout.Place(new(200,100,1000,700), new(0,0,1920,1080), 144)));
        Test("presence handles negative monitor coordinates", () => Equal<PresencePlacement?>(new PresencePlacement(-44,12,32), PresenceLayout.Place(new(-1920,0,0,1080), new(-1920,0,0,1080), 96)));
        Test("presence clips offscreen client to its monitor", () => Equal<PresencePlacement?>(new PresencePlacement(756,12,32), PresenceLayout.Place(new(-200,-100,800,600), new(0,0,1920,1080), 96)));
        Test("presence clips right edge to selected monitor", () => Equal<PresencePlacement?>(new PresencePlacement(1876,112,32), PresenceLayout.Place(new(1600,100,2300,700), new(0,0,1920,1080), 96)));
        Test("presence hides if bounds cannot fit icon and padding", () => { Equal<PresencePlacement?>(null, PresenceLayout.Place(new(0,0,55,100), new(0,0,1920,1080),96)); Equal<PresencePlacement?>(null, PresenceLayout.Place(new(-800,0,-100,600), new(0,0,1920,1080),96)); Equal<PresencePlacement?>(null, PresenceLayout.Place(new(0,0,800,600), new(0,0,1920,1080),0)); });
        Test("In-game icon toggle persists without replacing unrelated settings",()=>{
            var path=Path.GetTempFileName();
            try
            {
                File.WriteAllText(path,"{\"showRunningIndicator\":true,\"InspectKey\":\"E\",\"other\":42}");
                var settings=new InspectorSettings();
                settings.SaveIndicator(false,path);
                using var doc=JsonDocument.Parse(File.ReadAllText(path));
                Equal(false,settings.ShowRunningIndicator);
                Equal(42,doc.RootElement.GetProperty("other").GetInt32());
                Equal("E",doc.RootElement.GetProperty("InspectKey").GetString());
                settings.SaveIndicator(true,path);
                Equal(true,settings.ShowRunningIndicator);
                File.WriteAllText(path,"broken");
                Throws<JsonException>(()=>settings.SaveIndicator(false,path));
                Equal("broken",File.ReadAllText(path));
            }
            finally { File.Delete(path); }
        });
        Test("legacy settings enable running indicator by default", () => Equal(true, JsonSerializer.Deserialize<InspectorSettings>("{}")!.ShowRunningIndicator));
        Test("running indicator preference supports opt out", () => { var settings = JsonSerializer.Deserialize<InspectorSettings>("{\"ShowRunningIndicator\":false}")!; Equal(false,settings.ShowRunningIndicator); Equal(true,settings.IsValid()); Equal(false,JsonSerializer.Deserialize<InspectorSettings>(JsonSerializer.Serialize(settings))!.ShowRunningIndicator); });
        Test("chat commands require opt-in", () => { var c = new ChatHotkeySettings(); Equal(true,c.IsValid()); Equal(0,c.HideoutKey); Equal(0,c.CharacterSelectionKey); });
        Test("chat keys allow opt out and F9", () => { Equal(true,new ChatHotkeySettings(0,9).IsValid()); Equal(true,ChatHotkeySettings.Disabled.IsValid()); });
        Test("chat keys reject duplicate and reserved function keys", () => { foreach (var c in new[]{new ChatHotkeySettings(5,5),new ChatHotkeySettings(12,0),new ChatHotkeySettings(0,-1),new ChatHotkeySettings{SchemaVersion=2}}) Equal(false,c.IsValid()); });
        Test("chat settings roundtrip keeps remapped keys", () => { var c = new ChatHotkeySettings(6,9); Equal(c,JsonSerializer.Deserialize<ChatHotkeySettings>(JsonSerializer.Serialize(c))!); });
        Test("chat key mapping matches Windows function keys", () => { Equal(0u,ChatHotkeySettings.VirtualKey(0)); Equal(0x74u,ChatHotkeySettings.VirtualKey(5)); Equal(0x78u,ChatHotkeySettings.VirtualKey(9)); Equal(0u,ChatHotkeySettings.VirtualKey(12)); });
        Test("chat input sends exactly one fixed command", () => { foreach(var action in Enum.GetValues<ChatAction>()) { var plan = ChatInputPlan.Build(action); Equal(4,plan.Count(x=>!x.Unicode)); Equal(new ChatStroke(13,false,false),plan[0]); Equal(new ChatStroke(13,false,true),plan[^1]); Equal(ChatHotkeySettings.Command(action),new string(plan.Where(x=>x.Unicode&&!x.Up).Select(x=>(char)x.Code).ToArray())); for(int i=0;i<plan.Length;i+=2) Equal(plan[i] with { Up=true },plan[i+1]); } });
        Test("chat input cleanup never submits or retries", () => { var plan=ChatInputPlan.Build(ChatAction.Hideout); for(int n=0;n<=plan.Length;n++) { var cleanup=ChatInputPlan.Cleanup(plan,n); Equal(n%2,cleanup.Length); if(cleanup.Length!=0) { Equal(true,cleanup[0].Up); Equal(plan[n-1] with { Up=true },cleanup[0]); } } });
        Test("chat input requires game focus and no competing capture or modifiers", () => { Equal(true,ChatInputPlan.CanSend(true,false,false,false)); Equal(false,ChatInputPlan.CanSend(false,false,false,false)); Equal(false,ChatInputPlan.CanSend(true,true,false,false)); Equal(false,ChatInputPlan.CanSend(true,false,true,false)); Equal(false,ChatInputPlan.CanSend(true,false,false,true)); });
    }
}
