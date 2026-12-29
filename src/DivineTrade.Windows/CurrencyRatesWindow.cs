// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DivineTrade.Core;

namespace DivineTrade.Windows;

// Optional local comparison input; no request to a market data provider.
internal sealed class CurrencyRatesWindow : Window
{
    public CurrencyRatesWindow(string league)
    {
        Title="DivineTrade · Currency comparison"; Width=430; SizeToContent=SizeToContent.Height;
        DialogLayout.Apply(this);
        ResizeMode=ResizeMode.NoResize;
        Topmost=true; ShowActivated=true;
        var panel=new StackPanel {Margin=DialogLayout.Inset};
        Content=panel;
        panel.Children.Add(DialogLayout.Heading(league));
        panel.Children.Add(new TextBlock{Text="Optional: enter current Exalted Orbs per currency, or import a timestamped league snapshot. Prices remain the original listing prices. Rates expire after 24 hours.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,10)});
        var existing=CurrencyRateStore.Load(league);
        var fields=new Dictionary<string,TextBox>();
        foreach(var (id,name) in new[]{("divine","Divine"),("chaos","Chaos"),("regal","Regal"),("transmute","Transmutation"),("augmentation","Augmentation")})
        {
            var line=new DockPanel{Margin=new Thickness(0,3,0,3)};
            var input=new TextBox{Width=112,Style=(Style)Application.Current.FindResource("CompactField"),MaxLength=24,
                Text=existing is not null && existing.ExaltedPerCurrency.TryGetValue(id,out var rate)?rate.ToString(CultureInfo.InvariantCulture):""};
            DockPanel.SetDock(input,Dock.Right); line.Children.Add(input);
            line.Children.Add(new TextBlock{Text="1 "+name+" = Exalted",VerticalAlignment=VerticalAlignment.Center});
            fields[id]=input; panel.Children.Add(line);
        }
        var error=new TextBlock{TextWrapping=TextWrapping.Wrap,Foreground=(Brush)Application.Current.FindResource("Warning"),Margin=new Thickness(0,7,0,7)};
        panel.Children.Add(error);
        var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
        panel.Children.Add(actions);
        void ActionButton(string caption,Action action)
        {
            var button=DialogLayout.ActionButton(caption);
            button.Click+=(_,_)=>{try{action();}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or ArgumentException){error.Text=ex.Message;}};
            actions.Children.Add(button);
        }
        ActionButton("Clear",()=>{CurrencyRateStore.Clear(league);DialogResult=true;});
        ActionButton("Import JSON…",()=>{
            var dialog=new Microsoft.Win32.OpenFileDialog{Title="Import rates for "+league,Filter="JSON snapshot (*.json)|*.json",CheckFileExists=true};
            if(dialog.ShowDialog(this)!=true)return;
            CurrencyRateStore.Save(league,CurrencyRateStore.Read(dialog.FileName)); DialogResult=true;
        });
        ActionButton("Save rates",()=>{
            var rates=new Dictionary<string,decimal>();
            foreach(var pair in fields)
            {
                string raw=pair.Value.Text.Trim();
                if(raw.Length==0)continue;
                if(!decimal.TryParse(raw.Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var number)||number<=0)
                    throw new InvalidDataException("Invalid "+pair.Key+" rate.");
                rates.Add(pair.Key,number);
            }
            string json=JsonSerializer.Serialize(new{league,observedAtUtc=DateTimeOffset.UtcNow,source="User-entered rates",exaltedPerCurrency=rates});
            CurrencyRateStore.Save(league,json);DialogResult=true;
        });
    }
}
