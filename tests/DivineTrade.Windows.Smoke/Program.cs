// SPDX-License-Identifier: GPL-3.0-only
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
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
            var app=new App();
            app.InitializeComponent();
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
