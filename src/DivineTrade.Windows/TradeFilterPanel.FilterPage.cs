// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using DivineTrade.Core;

namespace DivineTrade.Windows;

internal sealed partial class TradeFilterPanel
{
    // One instance per draft. Build controls once, then only change their presentation.
    private sealed class FilterPage(InspectionPageLayout layout)
    {
        public InspectionPageLayout Layout { get; }=layout;
        public StackPanel Anointments { get; }=new();
        public StackPanel Rows { get; }=new();
        public StackPanel Details { get; }=new();
        public List<RowEditor> Editors { get; }=new();
        public List<RowEditor> Stats { get; }=new();
        private FrameworkElement? _identity;
        public bool ShowRuleIdentity {get;set;}
        private readonly FrameworkElement _general=Heading("Properties & pseudo");
        private readonly FrameworkElement _original=Heading("Item mods");

        public void SetActive(bool active) =>
            Anointments.Visibility=Rows.Visibility=Details.Visibility=active?Visibility.Visible:Visibility.Collapsed;

        public void Reset()
        {
            Anointments.Children.Clear();
            Rows.Children.Clear();
            Details.Children.Clear();
            Editors.Clear();
            Stats.Clear();
            _identity=null;
        }

        private static FrameworkElement Heading(string title)
        {
            var line=new DockPanel {Margin=new Thickness(0,5,0,3)};
            line.Children.Add(new TextBlock {Text=title,FontSize=InspectorRowLayout.HeadingSize,Foreground=Ink("Muted"),Margin=new Thickness(0,0,8,0)});
            line.Children.Add(new Border {Height=1,VerticalAlignment=VerticalAlignment.Center,Background=Ink("Rule")});
            return line;
        }

        private static ComboBox Choice(string[] labels,int index,Action<int> changed)
        {
            var combo=new ComboBox { ItemsSource=labels,SelectedIndex=index,Style=(Style)Application.Current.FindResource("CompactCombo") };
            combo.SelectionChanged+=(_,_)=>{ if(combo.SelectedIndex>=0)changed(combo.SelectedIndex); };
            return combo;
        }

        public static int CorruptionIndex(string value) => value switch {"true"=>1,"false"=>2,_=>0};
        public ComboBox Corruption(string value,Action<string> changed) =>
            Choice(["Any","Yes","No"],CorruptionIndex(value),
                i=>changed(i switch {1=>"true",2=>"false",_=>"any"}));

        public void Availability(string value,Action<string> changed)
        {
            var statuses=PriceCheckSettings.ListingValues;
            var listing=Choice(PriceCheckSettings.ListingLabels,Array.IndexOf(statuses,value),i=>changed(statuses[i]));
            listing.Width=160;
            var fields=new WrapPanel { Margin=new Thickness(0,0,0,3) };
            AddField(fields,"Availability",listing);
            Details.Children.Add(InspectorRowLayout.Divider());
            Details.Children.Add(fields);
        }

        public void PlaceProperty(RowEditor editor)
        {
            var row=editor.Row;
            if(row.IsStat || row.Field is TradeField.Rarity or TradeField.ItemLevel)return;
            if(row.Field is TradeField.TotalDps or TradeField.PhysicalDps or TradeField.ElementalDps or TradeField.AttacksPerSecond ||
               (Layout.EndgameIdentity && row.Field is TradeField.BaseType or TradeField.Category))
                Rows.Children.Add(editor.View);
            else if(!InspectionLayout.IdentityOnly(Layout.Kind))Details.Children.Add(editor.View);
        }

        public void Compose(ParsedItem item,SiteFilterEditor site,FrameworkElement? rarity,
            ComboBox? corruption,FrameworkElement? level,FrameworkElement? note=null)
        {
            if(!Layout.ShowRarity)rarity=null;
            if(!Layout.ShowCorruption)corruption=null;
            if(rarity!=null || corruption!=null || level!=null || site.Fractured!=null)
            {
                _identity=IdentityFields(rarity,corruption,level,site.Fractured);
                Rows.Children.Insert(0,_identity);
            }
            Rows.Children.Insert(_identity==null?0:1,_general);
            Rows.Children.Add(site.PrimaryView);
            if(note!=null)Rows.Children.Add(note);
            Details.Children.Add(site.View);
            var byKey=Editors.Where(e=>e.Row.IsStat).ToDictionary(e=>e.Row.Key,StringComparer.Ordinal);
            var ordered=CompactFilterPresentation.OrderStats(byKey.Values.Select(e=>e.Row),item.Modifiers);
            Stats.AddRange(ordered.Select(r=>byKey[r.Key]).OrderBy(IsOriginal));
            foreach(var e in Stats.Where(e=>!IsOriginal(e)))Rows.Children.Add(e.View);
            Rows.Children.Add(_original);
            if(Layout.Tablet && item.Rarity is "Magic" or "Rare" &&
                !Stats.Any(e=>CommunitySearchSelection.IsTabletAffix(item,e.Row)))
                Rows.Children.Add(new TextBlock { Text="No rolled modifiers found. Copy the full item description (Ctrl+Alt+C).",
                    TextWrapping=TextWrapping.Wrap, Foreground=Ink("Warning"), Margin=new Thickness(0,4,0,4) });
            foreach(var e in Stats.Where(IsOriginal))
            {
                // Keep the live checkboxes with the item header, independent of
                // the scroller and the collapsed property/details section.
                if(BaseItemSearch.IsAnointment(e.Row,e.Group) && Anointments.Children.Count<3)
                    Anointments.Children.Add(e.View);
                else Rows.Children.Add(e.View);
            }
        }

        public int Render(ParsedItem item,SiteFilterEditor site,bool expanded)
        {
            if(_identity!=null)_identity.Visibility=expanded || Layout.BaseMode || ShowRuleIdentity ? Visibility.Visible:Visibility.Collapsed;
            var snapshot=Editors.Select(e=>
            {
                var choice=e.Choice();
                return new InspectionRow(e.Row,e.Group,choice.Selected,e.Highlights.Count>0,
                    !TradeFilters.NeedsTradeId(choice with {Selected=true}),choice.Option);
            }).ToArray();
            var hidden=Layout.Hidden(item,snapshot);
            site.ApplyLayout(expanded);
            foreach(var editor in Editors)
            {
                editor.View.Visibility=CompactFilterPresentation.ShowRow(expanded,hidden.Contains(editor.Row.Key))
                    ?Visibility.Visible:Visibility.Collapsed;
                editor.ApplyLayout(expanded);
            }
            bool general=site.PrimaryView.Children.Count>0 || Editors.Any(e=>e.View.Visibility==Visibility.Visible &&
                (e.Row.Field is TradeField.PhysicalDps or TradeField.TotalDps or TradeField.ElementalDps or
                    TradeField.AttacksPerSecond or TradeField.PseudoStat || e.Row.Key=="exclude-ammo"));
            bool originals=Stats.Any(e=>IsOriginal(e) && e.View.Parent==Rows && e.View.Visibility==Visibility.Visible);
            _general.Visibility=_original.Visibility=expanded && general && originals?Visibility.Visible:Visibility.Collapsed;
            var bands=CompactFilterPresentation.VisibleAffixBands(Stats.Select(e =>
                (e.Row,e.Group,e.View.Visibility==Visibility.Visible)).ToArray());
            var continuations=new HashSet<StackPanel>();
            bool first=true;
            for(int i=0;i<Stats.Count;i++)
            {
                var editor=Stats[i];
                var (grouped,continuation)=bands[i];
                bool boundary=first && editor.View.Parent==Rows && IsOriginal(editor) && editor.View.Visibility==Visibility.Visible;
                editor.ShowSectionSeparator(!expanded && general && boundary);
                if(boundary)first=false;
                editor.ShowAffixGroup(grouped,continuation);
                if(continuation)continuations.Add(editor.View);
            }
            int stripe=0;
            var views=Editors.Select(e=>e.View).ToHashSet();
            foreach(UIElement child in Rows.Children)
            {
                if(child.Visibility!=Visibility.Visible)continue;
                if(ReferenceEquals(child,site.PrimaryView))site.ApplyPrimaryStripes(ref stripe);
                else if(child is StackPanel row && views.Contains(row))
                    row.Background=InspectorStripe.BrushFor(continuations.Contains(row)?Math.Max(0,stripe-1):stripe++);
                else if(child is Border {Child:TextBlock} band)band.Background=InspectorStripe.BrushFor(stripe++);
            }
            return hidden.Count;
        }
    }
}
