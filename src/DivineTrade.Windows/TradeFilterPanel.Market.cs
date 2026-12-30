// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Media.Animation;
using DivineTrade.Core;

namespace DivineTrade.Windows;

internal sealed partial class TradeFilterPanel
{
    private void MountReference(Panel toolbar)
    {
        var host=new DockPanel();
        _referenceHost=new Border {Child=host,Background=Brushes.Transparent,
            Visibility=_preferences.ShowEconomyReferences?Visibility.Visible:Visibility.Collapsed};
        var refresh=Button("↻",()=>LoadReference(true),"Refresh reference price (cached by league and category).");
        refresh.Margin=new Thickness(6,0,0,0);
        refresh.VerticalAlignment=VerticalAlignment.Center;
        refresh.Padding=new Thickness(3,0,3,0);
        refresh.Background=Brushes.Transparent;
        refresh.BorderThickness=new Thickness(0);
        DockPanel.SetDock(refresh,Dock.Right);
        host.Children.Add(refresh);
        _reference.Foreground=Ink("Muted");
        _reference.FontSize=InspectorRowLayout.CaptionSize;
        _reference.Text="Market reference · poe.ninja";
        _reference.Visibility=Visibility.Visible;
        var market=new StackPanel();
        market.Children.Add(_reference);
        market.Children.Add(_marketDetails);
        host.Children.Add(market);
        if(PriceCaption==null)
        {
            _referenceHost.Margin=new Thickness(4,0,4,5);
            toolbar.Children.Add(_referenceHost);
        }
    }

    private void CancelReference()
    {
        _referenceRequest?.Cancel();
        _referenceRequest = null;
    }
    private void ResetReference()
    {
        CancelReference();
        _referenceLoaded = false;
        ShowStackChip(true);
        if (_referenceHost is not null)
            _referenceHost.Visibility = _preferences.ShowEconomyReferences ? Visibility.Visible : Visibility.Collapsed;
        LoadReference(false);
    }
    private async void LoadReference(bool manual)
    {
        if (_economy is null || !_preferences.ShowEconomyReferences || _marketTarget is null || !IsVisible ||
            _referenceRequest is not null || (_referenceLoaded && !manual)) return;
        var pending = new System.Threading.CancellationTokenSource();
        _referenceRequest = pending;
        ShowStackChip(true);
        _marketDetails.Children.Clear();
        _reference.Visibility = Visibility.Visible;
        _reference.Foreground = Ink("Muted");
        _reference.ToolTip = null;
        _reference.Text = "Market reference · loading…";
        try
        {
            var value = await _economy.FindAsync(_item, _preferences.League, pending.Token);
            if (!ReferenceEquals(_referenceRequest, pending) || pending.IsCancellationRequested || !IsVisible) return;
            _referenceLoaded = true;
            if (value is null)
            {
                _reference.Foreground = Ink("Muted");
                _reference.Text = "No matching market reference · use Trade search";
                _reference.ToolTip = "No exact reference or economy service unavailable. The selected Trade filters still work.";
                return;
            }
            _reference.Visibility = Visibility.Collapsed;
            ShowMarketDetails(value);
            ShowStackChip(value.StackPrice is null);
        }
        catch (OperationCanceledException) { }
        finally
        {
            if (ReferenceEquals(_referenceRequest,pending)) _referenceRequest = null;
            pending.Dispose();
        }
    }
    private void ShowStackChip(bool visible)
    {
        if (_kind == InspectionKind.Currency && _site != null)
            _site.PrimaryView.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
    }

    private static string CurrencyName(string id) => id switch
    {
        "divine"=>"Divine Orb", "exalted"=>"Exalted Orb", "chaos"=>"Chaos", "mirror"=>"Mirror", _=>id
    };

    private static Lazy<ImageSource> OrbImage(string file) => new(() =>
    {
        var bitmap=new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/DivineTrade;component/Assets/"+file));
        bitmap.Freeze();
        return bitmap;
    });
    private static readonly Lazy<ImageSource> DivineOrb=OrbImage("DivineOrb.png");
    private static readonly Lazy<ImageSource> ExaltedOrb=OrbImage("ExaltedOrb.png");

    private void ShowMarketDetails(EconomyReference value)
    {
        // Auto can select a different unit for the total, one item and volume.
        void AppendPrice(TextBlock field,decimal amount,string ink)
        {
            var (price,id)=value.Quote(amount,_preferences.MarketCurrency);
            string number=price is >0 and <0.0001m ? "<0.0001" :
                price.ToString(price<1?"#,0.####":"#,0.##",CultureInfo.InvariantCulture);
            var source=id switch { "divine"=>DivineOrb, "exalted"=>ExaltedOrb, _=>null };
            string name=CurrencyName(id);
            field.Inlines.Add(new Run(source==null?number+" "+name:number){Foreground=Ink(ink)});
            if(source==null)return;
            double size=Math.Ceiling(field.FontSize*1.35);
            var image=new Image { Source=source.Value,Width=size,Height=size,ToolTip=name,
                Margin=new Thickness(3,0,0,0),Stretch=Stretch.Uniform,SnapsToDevicePixels=true };
            RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
            System.Windows.Automation.AutomationProperties.SetName(image,name);
            field.Inlines.Add(new InlineUIContainer(image){BaselineAlignment=BaselineAlignment.Center});
        }
        var league = _preferences.League.ToLowerInvariant().Replace(" ","");
        if (league.StartsWith("hc",StringComparison.Ordinal)) league=league[2..]+"hc";
        var category = _marketTarget!.Category switch
        {
            "Ritual"=>"omens", "Breach"=>"breach-catalyst", "Delirium"=>"liquid-emotions",
            "Abyss"=>"abyssal-bones", "Forgemarks"=>"forgemarks-and-bloodmarks",
            "UncutGems"=>"uncut-gems", "LineageSupportGems"=>"lineage-support-gems",
            "SoulCores"=>"soul-cores", "UniqueTablets"=>"unique-tablets", "PrecursorTablets"=>"precursor-tablets",
            var other => other.ToLowerInvariant()
        };
        var url = "https://poe.ninja/poe2/economy/" + Uri.EscapeDataString(league) + "/" + category;
        if (value.DetailsId.Length is > 0 and < 180 && value.DetailsId.All(c=>char.IsAsciiLetterOrDigit(c)||c=='-'))
            url += "/" + value.DetailsId;
        var local = value.RetrievedAt.LocalDateTime;
        var footer = new TextBlock { FontSize=InspectorRowLayout.CaptionSize, Foreground=Ink("Muted"),
            ToolTip="Checked " + local.ToString("g") + " · " + _preferences.League };
        var link=BrowserLinks.Create("poe.ninja ↗",new ExternalLink(LinkKind.Economy,url),Ink("Text"));
        if(PriceCaption!=null)
        {
            footer.Inlines.Add("·  Base price ");
            AppendPrice(footer,value.UnitPrice,"Gold");
            footer.Inlines.Add("  ");
            footer.Inlines.Add(link);
            footer.ToolTip+=$"\nBase only, excluding modifiers. Listings {value.Listings:N0}";
            _marketDetails.Children.Add(footer);
            return;
        }
        var headline = new DockPanel();
        var trend = new StackPanel { Orientation=Orientation.Horizontal, VerticalAlignment=VerticalAlignment.Center,
            ToolTip="Price change over the last 7 days" };
        Brush accent = value.Change switch { <0 => Brushes.LightCoral, >0 => Brushes.MediumAquamarine, _ => Ink("Muted") };
        bool hasChart = value.Samples.Count(v=>v.HasValue) >= 2;
        if (hasChart)
        {
            var chart = MarketChart(value.Samples,accent);
            chart.VerticalAlignment = VerticalAlignment.Center;
            trend.Children.Add(chart);
        }
        if (hasChart || value.Change.HasValue)
        {
            var summary = new StackPanel { Margin=new Thickness(9,0,0,0), VerticalAlignment=VerticalAlignment.Center };
            if (value.Change is decimal change)
                summary.Children.Add(new TextBlock { Text=change.ToString("+0.##;-0.##;0",CultureInfo.InvariantCulture)+"%",
                    Foreground=accent, FontWeight=FontWeights.SemiBold, FontSize=13, TextAlignment=TextAlignment.Right });
            summary.Children.Add(new TextBlock { Text="Last 7 days", Foreground=Ink("Muted"), FontSize=10,
                TextAlignment=TextAlignment.Right });
            trend.Children.Add(summary);
        }
        DockPanel.SetDock(trend,Dock.Right);
        headline.Children.Add(trend);

        var prices = new StackPanel { Margin=new Thickness(0,0,8,0), ToolTip=
            $"{_preferences.League} · {value.UnitPrice:0.########} {CurrencyName(value.Currency)} per item" +
            (value.Exchange ? "" : "\nBase reference only. Use Trade search to compare modifiers.") };
        // Round only after computing the full stack and selecting its display currency.
        decimal total = value.StackPrice ?? value.UnitPrice;
        var mainPrice=new TextBlock { FontSize=20,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap };
        AppendPrice(mainPrice,total,"Gold");
        prices.Children.Add(mainPrice);
        if (value.StackPrice.HasValue)
        {
            var caption=new TextBlock { Foreground=Ink("Muted"),FontSize=InspectorRowLayout.CaptionSize };
            AppendPrice(caption,value.UnitPrice,"Muted");
            caption.Inlines.Add($" each  × {value.Stack}");
            prices.Children.Add(caption);
        }
        headline.Children.Add(prices);
        _marketDetails.Children.Add(headline);

        var meta = new DockPanel { Margin=new Thickness(0,4,0,0) };
        var facts = new WrapPanel();
        TextBlock Fact(string label)
        {
            var field=new TextBlock { Foreground=Ink("Muted"),FontSize=InspectorRowLayout.CaptionSize,Margin=new Thickness(0,0,13,0) };
            field.Inlines.Add(label+"  ");
            facts.Children.Add(field);
            return field;
        }
        if(value.Volume is decimal volume)AppendPrice(Fact("Volume"),volume,"Text");
        if(value.Listings is int listings)Fact("Listings").Inlines.Add(new Run(listings.ToString("N0")){Foreground=Ink("Text")});
        footer.Inlines.Add(local.ToString(local.Date == DateTime.Today ? "HH:mm" : "dd MMM HH:mm")+"   ·   ");
        footer.Inlines.Add(link);
        DockPanel.SetDock(footer,Dock.Right);
        meta.Children.Add(footer);
        meta.Children.Add(facts);
        _marketDetails.Children.Add(meta);
    }

    private static Canvas MarketChart(decimal?[] data, Brush accent)
    {
        const double width=96, height=28;
        var plot = new Canvas { Width=width, Height=height };
        var low = data.Min()!.Value;
        var range = data.Max()!.Value-low;
        var fill = new LinearGradientBrush(((SolidColorBrush)accent).Color,Colors.Transparent,90) { Opacity=0.25 };
        // Keep missing samples visible as gaps, including at the edges.
        for (int i=0; i<data.Length;)
        {
            if (!data[i].HasValue) { i++; continue; }
            var points = new PointCollection();
            while (i<data.Length && data[i] is decimal sample)
            {
                double x = 3+(width-6)*i/(data.Length-1);
                double y = range==0 ? height/2 : height-4-(height-8)*(double)((sample-low)/range);
                points.Add(new Point(x,y));
                i++;
            }
            var end=points[points.Count-1];
            if (points.Count>1)
            {
                var area = new PointCollection(points) { new Point(end.X,height), new Point(points[0].X,height) };
                plot.Children.Add(new System.Windows.Shapes.Polygon { Points=area, Fill=fill });
                plot.Children.Add(new System.Windows.Shapes.Polyline { Points=points, Stroke=accent,
                    StrokeThickness=1.6, StrokeLineJoin=PenLineJoin.Round, StrokeStartLineCap=PenLineCap.Round });
            }
            var dot = new System.Windows.Shapes.Ellipse { Width=4.5, Height=4.5, Fill=accent };
            Canvas.SetLeft(dot,end.X-2.25);
            Canvas.SetTop(dot,end.Y-2.25);
            plot.Children.Add(dot);
        }
        return plot;
    }
    public void CancelPendingAutoSearch()
    {
        _uniqueDelay.Stop();
        _uniqueSearch.Cancel();
        _communitySearch.Cancel();
        _endgameSearch.Cancel();
    }
}
