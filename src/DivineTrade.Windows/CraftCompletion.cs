// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using DivineTrade.Core;

namespace DivineTrade.Windows;

internal static class CraftCompletion
{
    internal static void Attach(TextBox box)
    {
        var list=new ListBox {Focusable=false,Width=320,MaxHeight=220,Background=ItemPresentation.Ink("PopupSurface"),
            Foreground=ItemPresentation.Ink("PopupText"),BorderBrush=ItemPresentation.Ink("Frame"),HorizontalContentAlignment=HorizontalAlignment.Stretch};
        var popup=new Popup {PlacementTarget=box,Child=list,Placement=PlacementMode.Bottom,StaysOpen=true,AllowsTransparency=true};
        int start=-1;
        void Close(){popup.IsOpen=false;start=-1;}
        void Update()
        {
            if(!box.IsKeyboardFocused || box.SelectionLength!=0){Close();return;}
            var left=box.Text[..Math.Min(box.Text.Length,box.CaretIndex)];
            int i=left.LastIndexOf('/');
            if(i<0 || i>0 && !char.IsWhiteSpace(left[i-1]) || left.Length-i>70 || left[(i+1)..].IndexOfAny(['\r','\n'])>=0){Close();return;}
            var options=CraftGlossary.Search(left[(i+1)..]).Take(32).ToArray();
            if(options.Length==0){Close();return;}
            start=i;
            list.Items.Clear();
            foreach(var t in options)list.Items.Add(CraftingItems.Suggestion(t));
            list.SelectedIndex=0;
            list.ScrollIntoView(list.Items[0]);
            popup.IsOpen=true;
        }
        void Insert(CraftTerm term)
        {
            int from=start,end=box.CaretIndex;
            Close();
            if(from<0 || end<=from || box.Text.Length-end+from+term.Name.Length>box.MaxLength)return;
            box.Select(from,end-from);
            box.SelectedText=term.Name;
            box.CaretIndex=from+term.Name.Length;
            Close();
        }
        box.SelectionChanged+=(_,_)=>Update();
        box.TextChanged+=(_,_)=>Update();
        box.GotKeyboardFocus+=(_,_)=>Update();
        box.LostKeyboardFocus+=(_,_)=>Close();
        box.Unloaded+=(_,_)=>Close();
        box.PreviewKeyDown+=(_,e)=>{
            if(!popup.IsOpen)return;
            if(e.Key==Key.Escape)Close();
            else if(e.Key is Key.Up or Key.Down){
                list.SelectedIndex=Math.Clamp(list.SelectedIndex+(e.Key==Key.Up?-1:1),0,list.Items.Count-1);
                list.ScrollIntoView(list.SelectedItem);
            }
            else if(e.Key is Key.Tab or Key.Enter && list.SelectedItem is ListBoxItem {Tag:CraftTerm term})Insert(term);
            else return;
            e.Handled=true;
        };
        list.PreviewMouseLeftButtonDown+=(_,e)=>{
            if(e.OriginalSource is DependencyObject d && ItemsControl.ContainerFromElement(list,d) is ListBoxItem {Tag:CraftTerm term})
            {e.Handled=true;Insert(term);}
        };
    }
}
