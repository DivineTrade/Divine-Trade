// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DivineTrade.Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace DivineTrade.Windows;

// Offline glossary. Rule text can only select bundled artwork and descriptions.
internal static class CraftingItems
{
    private const string Essence="M8,0 L15,6 12,13 8,16 3,13 1,6 Z M8,3 L5,8 8,13 11,8 Z";
    private const string Omen="M8,0 L11,5 16,8 11,11 8,16 5,11 0,8 5,5 Z M8,4 L12,8 8,12 4,8 Z";
    private const string Orb="M8,1 A7,7 0 1 1 7.99,1 Z M4,5 L7,7 5,9 Z M12,5 L9,7 11,9 Z M6,12 L8,10 10,12 Z";
    private const string Catalyst="M6,1 L10,1 10,6 15,12 13,15 3,15 1,12 6,6 Z M5,10 L11,10 8,7 Z";
    private sealed record Entry(string Name,string Effect,string Shape,string Color);
    private static readonly Entry[] Items=[
        new("Greater Essence of Insulation","Upgrades magic armour to rare and adds 31–35% Fire Resistance.",Essence,"#FF9865"),
        new("Greater Essence of Opulence","Upgrades a magic ring to rare and adds 15–18% increased item rarity.",Essence,"#FAD471"),
        new("Omen of Sinistral Necromancy","Restricts the next desecration to prefixes. Activate before using the rib.",Omen,"#93D1A8"),
        new("Ancient Rib","Adds an unrevealed desecrated modifier to rare armour. Requires an open modifier slot.","M1,3 Q15,-2 15,8 Q14,14 4,16 Q16,7 3,7 Z","#ECD7AC"),
        new("Omen of Abyssal Echoes","Lets you reroll the choices once when revealing a desecrated modifier.",Omen,"#91C8EE"),
        new("Omen of Greater Exaltation","The next Exalted Orb adds two modifiers. Leave two slots open.",Omen,"#FFCC76"),
        new("Greater Exalted Orb","Adds a random modifier to a rare item. Minimum modifier level 35.",Orb,"#E5B579"),
        new("Perfect Exalted Orb","Adds a random modifier to a rare item with a higher minimum modifier level than Greater.",Orb,"#FFEB9B"),
        new("Incurable Hide","Replaces a chosen modifier on armour or a belt with a Greater Forgemark.","M1,1 L8,4 15,1 13,8 15,15 8,12 1,15 3,8 Z","#CD966A"),
        new("Armourer's Scrap","Raises armour quality to improve its defences.","M0,4 L6,1 8,6 14,3 16,11 10,15 2,12 Z","#C4CCD8"),
        new("Iron Rune","Socket into armour to increase its local defences.","M8,0 L15,4 15,12 8,16 1,12 1,4 Z M7,3 H9 V13 H7 Z","#CBCECE"),
        new("Flesh Catalyst","Adds quality that enhances Life modifiers on jewellery.",Catalyst,"#F18285"),
        new("Xoph's Catalyst","Adds quality that enhances Fire modifiers on jewellery.",Catalyst,"#FFAD55"),
        new("Omen of Catalysing Exaltation","Consumes catalyst quality on the next exalt to favour matching modifiers. The result is random.",Omen,"#CAA1F4"),
        new("Omen of Sinistral Exaltation","Restricts the next exalt to prefixes.",Omen,"#83D9CE")
    ];
    internal sealed record Market(PoeNinjaReferenceClient Client,string League,string Currency);
    private static Entry Describe(CraftTerm t)
    {
        var known=Items.FirstOrDefault(e=>e.Name==t.Name);
        if(known!=null)return t.Name=="Iron Rune"?known with {Effect=t.Effect}:known;
        var (shape,color)=t.Group switch {
            "Essence"=>(Essence,"#F7BE73"), "Omen"=>(Omen,"#9BDFDD"),
            "Abyss"=>(Items[3].Shape,"#C5DA89"), "Catalyst"=>(Catalyst,"#ED9FC9"),
            "Rune"=>(Items[10].Shape,"#ACCEF4"), "Unique"=>(Essence,"#DE9358"),
            "SoulCore"=>(Omen,"#FCBF6B"), "Base"=>(Essence,"#CDC9B7"),
            _=>(Orb,"#E7CB90")};
        return new(t.Name,t.Effect,shape,color);
    }

    private static FrameworkElement Icon(CraftTerm term,Entry item,int size)
    {
        if(term.Icon is {} asset)
        {
            var uri=new Uri("pack://application:,,,/DivineTrade;component/Assets/Crafting/"+asset+".png");
            return new Image {Source=new System.Windows.Media.Imaging.BitmapImage(uri),
                Width=size,Height=size,Margin=new Thickness(0,0,4,0)};
        }
        if(item.Name is "Divine Orb" or "Exalted Orb" or "Orb of Chance")
        {
            var file=item.Name=="Orb of Chance"?"OrbOfChance":item.Name.Replace(" ","");
            return new Image {Source=new System.Windows.Media.Imaging.BitmapImage(new Uri(
                "pack://application:,,,/DivineTrade;component/Assets/"+file+".png")),Width=size,Height=size,Margin=new Thickness(0,0,4,0)};
        }
        var color=(Color)ColorConverter.ConvertFromString(item.Color);
        return new System.Windows.Shapes.Path {Data=Geometry.Parse(item.Shape),Width=size,Height=size,Stretch=Stretch.Uniform,
            Fill=new LinearGradientBrush(Colors.White,color,65),Margin=new Thickness(0,0,4,0)};
    }

    private static ToolTip Tip(CraftTerm term,Entry item,Market? market)
    {
        var ink=new SolidColorBrush((Color)ColorConverter.ConvertFromString(item.Color));
        var body=new StackPanel {MaxWidth=290};
        var top=new DockPanel();
        top.Children.Add(Icon(term,item,36));
        top.Children.Add(new TextBlock {Text=item.Name,TextWrapping=TextWrapping.Wrap,Foreground=ink,FontSize=15,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center});
        body.Children.Add(top);
        body.Children.Add(new TextBlock {Text=term.Group=="SoulCore"?"Soul Core":term.Group,Foreground=Brushes.Silver,Margin=new Thickness(0,4,0,4)});
        if(item.Effect.Length>0)body.Children.Add(new TextBlock {Text=item.Effect.Replace(@"\n","\n"),TextWrapping=TextWrapping.Wrap,Foreground=Brushes.GhostWhite,LineHeight=19});
        var tip=new ToolTip {Content=body,Background=new SolidColorBrush(Color.FromRgb(22,21,19)),BorderBrush=ink,Padding=new Thickness(12)};
        if(market!=null && term.MarketCategory!=null)
        {
            var price=new TextBlock {Foreground=Brushes.Wheat,TextWrapping=TextWrapping.Wrap};
            body.Children.Add(price);
            tip.Tag=price;
        }
        else if(market!=null && term.Icon!=null)
            body.Children.Add(new TextBlock {Text="\nNo poe.ninja listing",Foreground=Brushes.Silver});
        return tip;
    }
    internal static ListBoxItem Suggestion(CraftTerm term)
    {
        var entry=Describe(term);
        var row=new DockPanel();
        row.Children.Add(Icon(term,entry,20));
        var category=new TextBlock {Text=term.Group,Opacity=.7,Margin=new Thickness(6,0,0,0)};
        DockPanel.SetDock(category,Dock.Right);
        row.Children.Add(category);
        row.Children.Add(new TextBlock {Text=term.Name,TextTrimming=TextTrimming.CharacterEllipsis});
        return new ListBoxItem {Content=row,Tag=term,Focusable=false,HorizontalContentAlignment=HorizontalAlignment.Stretch,
            Foreground=ItemPresentation.Ink("PopupText"),ToolTip=Tip(term,entry,null)};
    }
    private static readonly SolidColorBrush HoverInk=new(Color.FromRgb(0xF5,0xDF,0xB6));
    private static readonly TextDecorationCollection HoverDots=new()
    {
        new TextDecoration(TextDecorationLocation.Underline,
            new Pen(HoverInk,1.2) {DashStyle=DashStyles.Dot,DashCap=PenLineCap.Round},
            1.5,TextDecorationUnit.Pixel,TextDecorationUnit.Pixel)
    };

    // Inline images follow both the recipe expander and the selected editor step.
    private static void BindPrice(FrameworkElement icon,Run quote,TextBlock detail,CraftTerm term,Market market)
    {
        CancellationTokenSource? visible=null;
        icon.Loaded+=(_,_)=>Update();
        icon.IsVisibleChanged+=(_,_)=>Update();
        icon.Unloaded+=(_,_)=>Stop();

        void Stop()
        {
            var pending=visible;
            visible=null;
            pending?.Cancel();
            pending?.Dispose();
        }

        async void Update()
        {
            if(!icon.IsLoaded || !icon.IsVisible){Stop();return;}
            if(visible!=null)return;
            visible=new CancellationTokenSource();
            var token=visible.Token;
            try
            {
                // IsVisibleChanged can run inside WPF text layout. Do not edit
                // the Run until that layout pass has returned to the dispatcher.
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
                if(token.IsCancellationRequested || !icon.IsLoaded || !icon.IsVisible)return;
                quote.Text="";
                detail.Text="\nChecking poe.ninja · "+market.League;
                var result=await market.Client.CachedPriceAsync(term.Name,market.League);
                if(result==null)
                {
                    // Ignore short-lived previews while editing. The client serializes
                    // category refreshes and rechecks the cache after acquiring its gate.
                    await Task.Delay(450,token);
                    result=await market.Client.CraftPriceAsync(term.Name,market.League,token);
                }
                if(token.IsCancellationRequested)return;
                if(result==null)
                {
                    detail.Text="\nPrice unavailable · "+market.League;
                    return;
                }
                var (amount,id)=result.Quote(result.UnitPrice,market.Currency);
                quote.Text=$" (≈ {amount:G4} {id})";
                detail.Text=$"\n≈ {amount:G4} {id} each · poe.ninja\n{market.League} · {result.RetrievedAt.ToLocalTime():g}";
            }
            catch(OperationCanceledException) when(token.IsCancellationRequested) { }
            catch(ObjectDisposedException) { }
            catch(Exception ex) when(ex is not OutOfMemoryException)
            {
                // An optional quote must not take down the editor or inspector.
                System.Diagnostics.Trace.TraceWarning("Craft price unavailable: "+ex.GetType().Name);
                if(!token.IsCancellationRequested && detail.Dispatcher.CheckAccess())
                    detail.Text="\nPrice unavailable";
            }
        }
    }

    internal static void Append(TextBlock block,string text,Market? market=null)
    {
        int start=0;
        foreach(var (i,length,term) in CraftGlossary.Recognize(text))
        {
            if(i>start)block.Inlines.Add(new Run(text[start..i]));
            var item=Describe(term);
            var label=new Span {Foreground=HoverInk,ToolTip=Tip(term,item,market)};
            ToolTipService.SetInitialShowDelay(label,180);
            var icon=Icon(term,item,18);
            icon.ToolTip=label.ToolTip;
            ToolTipService.SetInitialShowDelay(icon,180);
            label.Inlines.Add(new InlineUIContainer(icon){BaselineAlignment=BaselineAlignment.Center});
            label.Inlines.Add(new Run(text.Substring(i,length)){TextDecorations=HoverDots});
            block.Inlines.Add(label);
            if(market!=null && term.MarketCategory!=null)
            {
                var quote=new Run {Foreground=Brushes.Wheat};
                block.Inlines.Add(quote);
                BindPrice(icon,quote,(TextBlock)((ToolTip)label.ToolTip).Tag,term,market);
            }
            start=i+length;
        }
        if(start<text.Length)block.Inlines.Add(new Run(text[start..]));
    }
}
