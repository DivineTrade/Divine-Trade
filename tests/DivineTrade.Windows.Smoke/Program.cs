// SPDX-License-Identifier: GPL-3.0-only
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using DivineTrade.Windows;
using DivineTrade.Core;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        string profile=Path.Combine(Path.GetTempPath(),"DivineTrade-Wpf-"+Guid.NewGuid().ToString("N"));
        InspectorSettings.UseIsolatedProfile(profile);
        try
        {
            // Resource URIs explicitly name DivineTrade, so the smoke host
            // can keep its own WPF ResourceAssembly.
            var app=new App();
            app.InitializeComponent();
            var recipe=new TextBlock();
            RuleLinks.Render(recipe,"Sell as is | 1. Ancient Rib | 2. Abyssal Echoes");
            Check(recipe.Inlines.OfType<System.Windows.Documents.LineBreak>().Count()==2 &&
                recipe.Inlines.OfType<System.Windows.Documents.Span>().Count(s=>s.ToolTip!=null)==2,"Missing crafting instructions or hover text.");
            foreach(var label in recipe.Inlines.OfType<System.Windows.Documents.Span>())
                Check(label.Foreground is SolidColorBrush ink && ink.Color==Color.FromRgb(245,223,182) &&
                    label.Inlines.OfType<System.Windows.Documents.Run>().Single().TextDecorations.Any(d=>d.Pen?.DashStyle==DashStyles.Dot),
                    "Expected beige dotted item labels.");
            foreach(var term in CraftGlossary.Search("").Where(t=>t.Icon!=null))
            {
                var panel=(DockPanel)CraftingItems.Suggestion(term).Content;
                Check(panel.Children[0] is System.Windows.Controls.Image {Source: System.Windows.Media.Imaging.BitmapSource {PixelWidth: >0}},
                    "Missing crafting artwork for "+term.Name);
            }
            var card=new StackPanel();
            var example=new HighlightMatch("craft","Warlord Cuirass","",[])
                {Category="crafting-base",Reason="Sell as is, or craft at your own risk: | 1. Greater Essence of Insulation. | 2. Sinistral Necromancy + Ancient Rib."};
            RuleCopy.Text(card,example,preview:true);
            var steps=card.Children.OfType<Expander>().Single();
            Check(steps.IsExpanded && ((StackPanel)steps.Content).Children.OfType<DockPanel>().Count()==2,"Preview should show two aligned steps.");
            card.Children.Clear();
            RuleCopy.Text(card,example);
            Check(!card.Children.OfType<Expander>().Single().IsExpanded,"Overlay recipe should start collapsed.");
            CheckCraftPreview();
            foreach (var filename in new[]{"DivineTrade.png","DivineTrade.ico","VaalGamba.png","OrbOfChance.png"})
            {
                var uri=new Uri("pack://application:,,,/DivineTrade;component/Assets/"+filename);
                using var stream=Application.GetResourceStream(uri)?.Stream;
                Check(stream is {Length:>0},"Missing application resource: "+filename);
            }
            foreach (var category in HighlightCategories.All.Values)
            {
                var art = CategoryVisual.Artwork(category);
                Check(art.Width > 0 && art.Height > 0, $"Empty category artwork: {category.Id}");
            }
            Console.WriteLine($"PASS WPF: loaded artwork for {HighlightCategories.All.Count} categories.");
            var feedback = new UpdateWindow();
            feedback.Render("Checking for updates…", "Hide");
            feedback.Show();
            Check(feedback.ShowActivated && !feedback.Topmost, "Update feedback must allow focus changes.");
            Check(feedback.Title == $"DivineTrade v{typeof(MainWindow).Assembly.GetName().Version!.ToString(3)}", "Incorrect running version.");
            var buttons = (StackPanel)((StackPanel)feedback.Content).Children[1];
            var primary = (Button)buttons.Children[0];
            Check(primary.Visibility == Visibility.Collapsed, "Checking must not offer a restart.");
            bool clicked = false;
            feedback.Render("Ready", "Later", "Restart now", () => clicked = true);
            primary.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(clicked && primary.IsVisible, "Ready action unavailable.");
            feedback.Close();
            using var pricing=new TradePricingClient(Path.Combine(profile,"budget.json"));
            var pack=new HighlightRuleStore(Path.Combine(AppContext.BaseDirectory,"data","community-rules.json"),Path.Combine(profile,"personal.json"));
            var rules=new CommunityRulesWindow(pack,GameCatalogs.Default,pricing,new PriceCheckSettings("Standard"),new RuleActivity(Path.Combine(profile,"activity.jsonl")));
            DialogLayout.RequestForeground(rules);
            rules.Show();
            Check(rules.ShowActivated && !rules.Topmost,"Rules must be an ordinary activating dialog.");
            rules.WindowState=WindowState.Minimized;
            DialogLayout.RequestForeground(rules);
            Check(rules.WindowState==WindowState.Normal && !rules.Topmost,"Reopen must restore Rules without pinning.");
            var focusProbe=new Window {Title="Focus probe",Topmost=true,Width=180,Height=100,ShowActivated=true};
            focusProbe.Show();
            DialogLayout.ActivateOnce(focusProbe);
            var probeHandle=new System.Windows.Interop.WindowInteropHelper(focusProbe).Handle;
            var rulesHandle=new System.Windows.Interop.WindowInteropHelper(rules).Handle;
            // Windows can deny foreground activation in unattended test sessions.
            // If this test owns foreground, verify an explicit Rules recall takes it.
            if(NativeMethods.GetForegroundWindow()==probeHandle &&
                !NativeMethods.IsKeyDown(NativeMethods.VkControl) && !NativeMethods.IsKeyDown(NativeMethods.VkMenu))
            {
                DialogLayout.RequestForeground(rules,fromGame:true);
                Check(rules.Topmost,"Rules must rise above a topmost game.");
                Check(NativeMethods.GetForegroundWindow()==rulesHandle,"Rules recall did not take focus.");
                focusProbe.Activate();
                Check(!rules.Topmost,"Rules must release the topmost band on deactivation.");
                Console.WriteLine("PASS WPF: Rules recall over topmost game and release on switch.");
            }
            focusProbe.Close();

            void ClickRuleButton(string caption)
            {
                rules.UpdateLayout();
                var button=Descendants(rules).OfType<Button>().First(b=>b.IsVisible &&
                    (b.Content as string==caption || b.Content is StackPanel p && p.Children.OfType<TextBlock>().Any(t=>t.Text==caption)));
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                rules.UpdateLayout();
            }
            ClickRuleButton("All rules");
            foreach(var caption in new[]{"Edit","Price Check","Duplicate","Share…","+ New rule"})
                Check(Descendants(rules).OfType<Button>().Count(b=>b.IsVisible && Equals(b.Content,caption))==1,"Missing or duplicate browser action "+caption);
            var ruleRow=Descendants(rules).OfType<Button>().FirstOrDefault(b=>b.IsVisible &&
                System.Windows.Automation.AutomationProperties.GetAutomationId(b).StartsWith("RuleRow.",StringComparison.Ordinal))
                ?? throw new InvalidOperationException("All rules opened but no visible rule row was rendered.");
            ruleRow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            rules.UpdateLayout();
            Check(Descendants(rules).OfType<Button>().Any(b=>b.IsVisible && Equals(b.Content,"Edit")),"Single click should stay in the rule browser.");
            MouseButtonEventArgs DoubleClick(MouseButton button)=>new(Mouse.PrimaryDevice,0,button)
                {RoutedEvent=Control.PreviewMouseDoubleClickEvent};
            ruleRow.RaiseEvent(DoubleClick(MouseButton.Right));
            rules.UpdateLayout();
            Check(Descendants(rules).OfType<Button>().Any(b=>b.IsVisible && Equals(b.Content,"Edit")),"Right double click should not open the editor.");
            var doubleClick=DoubleClick(MouseButton.Left);
            ruleRow.RaiseEvent(doubleClick);
            rules.UpdateLayout();
            Check(doubleClick.Handled && Descendants(rules).OfType<Button>().Any(b=>b.IsVisible && Equals(b.Content,"← Rules")),
                "Left double click should open the selected rule in edit mode.");
            var labels=Descendants(rules).OfType<TextBlock>().Where(t=>t.IsVisible).Select(t=>t.Text).ToArray();
            foreach(var label in new[]{"TYPE FILTERS","EQUIPMENT FILTERS","ENDGAME FILTERS","MISCELLANEOUS","Item Level","Identified","Corrupted"})
                Check(labels.Contains(label),"Missing trade field "+label);
            var min=Descendants(rules).OfType<TextBox>().First(t=>t.IsVisible && t.ToolTip as string=="Item Level min");
            ClickRuleButton("Clear");
            rules.UpdateLayout();
            Check(!Descendants(rules).OfType<Button>().Any(b=>b.IsVisible && b.ToolTip as string is "Remove stat group" or "Remove stat filter"),"Clear left stat filters behind.");
            min=Descendants(rules).OfType<TextBox>().First(t=>t.IsVisible && t.ToolTip as string=="Item Level min");
            Check(min.Text=="","Clear left an item level.");
            ClickRuleButton("Undo clear");
            Button[] GroupDeletes()=>Descendants(rules).OfType<Button>().Where(b=>b.IsVisible && b.ToolTip as string=="Remove stat group").ToArray();
            var dropdown=Descendants(rules).OfType<System.Windows.Controls.Primitives.Popup>().First(p=>p.PlacementTarget is DockPanel host && Equals(host.ToolTip,"Add stat filter"));
            Check(dropdown.StaysOpen,"Stat picker must not capture the initiating mouse click.");
            var field=Descendants(dropdown.PlacementTarget!).OfType<TextBox>().Single();
            field.Focus();
            field.Text="cold resistance";
            Check(dropdown.IsOpen,"Stat search did not open.");
            dropdown.IsOpen=false;
            var initialDeletes=GroupDeletes().Length;
            Check(Descendants(rules).OfType<Button>().Count(b=>b.IsVisible && b.ToolTip as string=="Clear stat filters")==1,"Missing first group clear action.");
            Check(initialDeletes+1==Descendants(rules).OfType<Button>().Count(b=>b.IsVisible && b.ToolTip as string=="Edit stat group type"),"The first group must be protected.");
            var addGroup=Descendants(rules).OfType<ComboBox>().Single(b=>b.IsVisible && b.ToolTip as string=="Add stat group");
            addGroup.SelectedValue="count";
            rules.UpdateLayout();
            Check(GroupDeletes().Length==initialDeletes+1,"Missing group delete action.");
            var edit=Descendants(rules).OfType<Button>().Last(b=>b.IsVisible && b.ToolTip as string=="Edit stat group type");
            edit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            rules.UpdateLayout();
            var picker=Descendants(rules).OfType<ComboBox>().Single(b=>b.IsVisible && b.ToolTip as string=="Stat group type");
            picker.SelectedValue="weightedSum";
            rules.UpdateLayout();
            Check(Descendants(rules).OfType<TextBlock>().Any(t=>t.IsVisible && t.Text=="WEIGHTED SUM"),"Group conversion failed.");
            GroupDeletes().Last().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            rules.UpdateLayout();
            Check(GroupDeletes().Length==initialDeletes,"Wrong group removed.");
            var next=Descendants(rules).OfType<Button>().Single(b=>b.IsVisible && Equals(b.Content,"Price Check →"));
            next.ApplyTemplate();
            Check(Descendants(next).OfType<TextBlock>().Any(t=>Equals(t.Foreground,next.Foreground)),"Primary button caption contrast.");
            ClickRuleButton("Price Check →");
            rules.UpdateLayout();
            Check(Descendants(rules).OfType<Button>().Any(b=>b.IsVisible && Equals(b.Content,"Search listings")),"Missing pricing action");
            Check(!Descendants(rules).OfType<TextBox>().Any(t=>t.IsVisible && Equals(t.ToolTip,"Item Level min")),"Search filters visible in pricing step");
            Check(!Descendants(rules).OfType<Button>().Any(b=>b.IsVisible && Equals(b.Content,"Clear")),"Clear must be search-only");
            ClickRuleButton("Context & Preview →");
            rules.UpdateLayout();
            Check(Descendants(rules).OfType<TextBlock>().Any(t=>t.IsVisible && t.Text=="Live preview"),"Missing preview heading.");
            Check(Descendants(rules).OfType<TextBlock>().Any(t=>t.IsVisible && t.Text=="Guides (optional)"),"Missing direct guides section");
            Check(Descendants(rules).OfType<ComboBox>().Any(t=>t.IsVisible && System.Windows.Automation.AutomationProperties.GetName(t)=="Contributor"),"Contributor must always be visible");
            ClickRuleButton("Search");
            rules.UpdateLayout();
            Check(Descendants(rules).OfType<TextBox>().Any(t=>t.IsVisible && Equals(t.ToolTip,"Item Level min")),"Search did not restore");
            ClickRuleButton("← Rules");
            ClickRuleButton("← Overview");
            rules.Close();
            Console.WriteLine("PASS WPF: rules overview, browser, search, preview and back.");
            var window=new MainWindow {Width=465,MaxHeight=900,ShowActivated=false};
            try
            {
                string raw=File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"fixtures","delirium-tablet.txt"));
                Check(window.TryInspect(raw,"UI smoke test"),"Clipboard inspection failed.");
                InspectorViewport.Fit(window);
                window.Show();
                Check(window.FindName("RulesButton") is Button { Content: "Rules", ContextMenu: null }, "Expected direct Rules button.");
                Check(!window.Topmost,"Manual inspector must allow other windows to come forward.");
                window.UpdateLayout();
                var scroll=(ScrollViewer)window.FindName("InspectorScroll");
                var panel=(ContentControl)window.FindName("TradePanelHost");
                var footer=(ContentControl)window.FindName("TradeFooterHost");
                var title=(TextBlock)window.FindName("CompactCategory");
                Check(title.Text=="Delirium Tablet",
                    $"Wrong tablet header. Expected 'Delirium Tablet', got '{title.Text}' (length {title.Text.Length}). Item: {title.ToolTip}");
                Check(scroll.ViewportHeight>0 && footer.ActualHeight>0,"Missing modifier viewport or footer.");
                CheckRows(panel);
                var tabletDraft=((TradeFilterPanel)panel.Content).Draft();
                Check(string.Join(",",tabletDraft.Choices.Where(c=>c.Selected&&c.Row.IsStat)
                    .Select(c=>int.Parse(c.Minimum)).Order())=="10,11,17,30,80","Tablet preset lost an exact roll.");
                Check(!tabletDraft.Choices.Single(c=>c.Row.Field==TradeField.Rarity).Selected,"Tablet rarity must not be forced.");
                Check(TradeFilters.Build(tabletDraft).Warnings.Count==0,"Tablet query has warnings.");
                var expanded=(CheckBox)window.FindName("AdvancedSearch");
                Check(expanded.IsChecked==false,"A new tablet inspection must open compact.");
                SetExpanded(expanded,true);
                InspectorViewport.Fit(window);
                window.UpdateLayout();
                CheckRows(panel);
                SetExpanded(expanded,false);
                InspectorViewport.Fit(window);
                window.UpdateLayout();
                CheckRows(panel);
                Check(scroll.ViewportHeight>100 && scroll.ViewportHeight+1>=scroll.ExtentHeight,
                    "Compact tablet does not fit the normal inspector viewport.");
                // The same mounted UI must shrink to a small work area
                // without losing the modifiers or bottom search actions.
                window.MaxHeight=220;
                InspectorViewport.Fit(window);
                window.UpdateLayout();
                Check(window.ActualHeight<=221 && scroll.ViewportHeight>0 && scroll.ScrollableHeight>0 && footer.ActualHeight>0,
                    "Clipped or non-scrollable small inspector.");
                CheckRows(panel);
                // Reopen on a larger monitor / after a shorter inspection.
                window.MaxHeight=900;
                InspectorViewport.Fit(window);
                window.UpdateLayout();
                Check(scroll.ViewportHeight>0 && window.ActualHeight>220,"Inspector did not grow again.");
                CheckRows(panel);
                Console.WriteLine("PASS WPF: no-rule tablet, compact/expanded rows, clipped viewport recovery.");

                string urn=File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"fixtures","enlivening-urn-relic.txt"));
                Check(window.TryInspect(urn,"UI smoke test"),"Relic inspection failed.");
                InspectorViewport.Fit(window);
                window.UpdateLayout();
                Check(title.Text=="Urn Relic","Relic base identity missing.");
                var relicDraft=((TradeFilterPanel)panel.Content).Draft();
                var relicStats=relicDraft.Choices.Where(c=>c.Row.Field==TradeField.ExactStat).ToArray();
                Check(relicStats.Length==2 && relicStats.All(c=>c.TradeId.StartsWith("sanctum.")),"Relic filters unresolved or help text leaked.");
                Check(relicDraft.Choices.Any(c=>c.Selected && c.Row.Field==TradeField.BaseType && c.Option=="Urn Relic"),"Relic exact base missing.");
                Console.WriteLine("PASS WPF: Relic exact base and selectable Sanctum stats.");

                string gloves=File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"fixtures","kraken-fingers-crafted-desecrated.txt"));
                Check(window.TryInspect(gloves,"UI smoke test"),"Equipment inspection failed.");
                InspectorViewport.Fit(window);
                window.UpdateLayout();
                Check(expanded.IsChecked==false,"Mods / Pseudo must default to compact on every item.");
                var editor=(TradeFilterPanel)panel.Content;
                var toolbar=(ContentControl)window.FindName("TradeToolbarHost");
                Check(!editor.BaseMode && !editor.Advanced,"Wrong initial equipment mode.");
                void Mode(string label)
                {
                    Descendants(toolbar).OfType<Button>().Single(b=>Equals(b.Content,label))
                        .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    InspectorViewport.Fit(window);
                    window.UpdateLayout();
                }
                CheckBox VisibleModifier(string text) => Descendants(panel).OfType<CheckBox>()
                    .Single(c=>c.IsVisible && System.Windows.Automation.AutomationProperties.GetName(c).Contains(text,StringComparison.OrdinalIgnoreCase));
                Mode("Base item");
                Check(editor.BaseMode && expanded.IsChecked==false,"Base draft must open independently.");
                Check(VisibleModifier("Level of all Melee Skills").IsChecked==true,"T1 ordinary base modifier not selected.");
                var desecrated=VisibleModifier("Lightning and Chaos Resistances");
                Check(desecrated.IsChecked==false,"Desecrated modifier should be opt-in.");
                var crafted=VisibleModifier("to Chaos Resistance");
                Check(crafted.IsChecked==false,"Crafted modifier should be opt-in.");
                desecrated.IsChecked=true;
                var baseDraft=editor.Draft();
                Check(baseDraft.Choices.Any(c=>c.Selected&&c.TradeId.StartsWith("desecrated.")),"Base draft lost original source ID.");
                var baseQuery=TradeFilters.Build(baseDraft).Json;
                SetExpanded(expanded,true);
                Mode("Mods / Pseudo");
                Check(!editor.BaseMode && expanded.IsChecked==false,"Base expansion leaked into Mods / Pseudo.");
                Mode("Base item");
                Check(expanded.IsChecked==true && desecrated.IsChecked==true && desecrated.IsVisible,
                    "Base draft lost its selection or presentation when switching.");
                Check(TradeFilters.Build(editor.Draft()).Json==baseQuery,"Base query changed after mode switch.");
                Console.WriteLine("PASS WPF: compact default, base original modifiers, independent drafts and expansion.");
            }
            finally
            {
                window.PrepareExit();
                window.Close();
                app.Shutdown();
            }
            return 0;
        }
        catch(Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
        finally
        {
            try { if(Directory.Exists(profile))Directory.Delete(profile,true); }
            catch(IOException) { }
            catch(UnauthorizedAccessException) { }
        }
    }

    private sealed class RecipeMarket : System.Net.Http.HttpMessageHandler
    {
        protected override Task<System.Net.Http.HttpResponseMessage> SendAsync(
            System.Net.Http.HttpRequestMessage request,CancellationToken token)
        {
            const string sample="""{"core":{"primary":"divine"},"items":[{"name":"Ancient Rib","id":"rib"}],"lines":[{"id":"rib","primaryValue":2}]}""";
            return Task.FromResult(new System.Net.Http.HttpResponseMessage {Content=new System.Net.Http.StringContent(sample)});
        }
    }

    private static void CheckCraftPreview()
    {
        using var client=new PoeNinjaReferenceClient(new RecipeMarket(),TimeProvider.System);
        Check(client.CraftPriceAsync("Ancient Rib","Standard").GetAwaiter().GetResult()?.UnitPrice==2m,"Recipe cache priming failed.");
        var card=new StackPanel();
        var example=new HighlightMatch("craft","Warlord Cuirass","",[])
        {
            Category="crafting-base",
            Reason="Armour || 1. Greater Essence of Insulation. | 2. Sinistral Necromancy + Ancient Rib. | 3. Abyssal Echoes. | 4. Greater Exaltation + Greater Exalted Orb or Perfect Exalted Orb. | 5. Incurable Hide. | 6. Armourer’s Scrap."
        };
        var host=new Window {Content=card,Width=640,Height=550,ShowActivated=false};
        try
        {
            host.Show();
            for(int i=0;i<2;i++)
            {
                card.Children.Clear();
                RuleCopy.Text(card,example,market:new(client,"Standard","Divine"),preview:true);
                host.UpdateLayout();
            }
            var frame=new System.Windows.Threading.DispatcherFrame();
            var timer=new System.Windows.Threading.DispatcherTimer {Interval=TimeSpan.FromMilliseconds(30)};
            bool quoted=false;
            var until=Environment.TickCount64+4000;
            timer.Tick+=(_,_)=>{
                quoted=Descendants(card).OfType<TextBlock>().Any(t=>t.Text.Contains("≈ 2 divine"));
                if(quoted || Environment.TickCount64>=until){timer.Stop();frame.Continue=false;}
            };
            timer.Start();
            System.Windows.Threading.Dispatcher.PushFrame(frame);
            Check(quoted,"Missing cached Ancient Rib price on Warlord preview.");
            Console.WriteLine("PASS WPF: Warlord preview redraw and automatic cached price.");
        }
        finally { host.Close(); }
    }

    private static void SetExpanded(CheckBox toggle,bool expanded)
    {
        toggle.IsChecked=expanded;
        toggle.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    }
    private static void CheckRows(DependencyObject panel)
    {
        var labels=Descendants(panel).OfType<TextBlock>()
            .Where(x=>x.IsVisible && x.ActualHeight>0)
            .Select(x=>x.Text).ToArray();
        foreach(string expected in new[]{"Uses remaining","Effectiveness","Experience gain","Azmeri Spirits","Unique Bosses"})
            Check(labels.Any(label=>label.Contains(expected,StringComparison.OrdinalIgnoreCase)),"Missing rendered row: "+expected);
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)
        {
            var child=VisualTreeHelper.GetChild(parent,i);
            yield return child;
            foreach(var descendant in Descendants(child))yield return descendant;
        }
    }
    private static void Check(bool success,string message)
    {
        if(!success)throw new InvalidOperationException(message);
    }
}
