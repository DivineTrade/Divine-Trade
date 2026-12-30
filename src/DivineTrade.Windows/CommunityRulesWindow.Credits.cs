// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using DivineTrade.Core;

namespace DivineTrade.Windows;

internal sealed partial class CommunityRulesWindow
{
    private bool CreditDialog(string title,Panel form,string caption,Action submit)
    {
        var dialog=new Window {Owner=this,Title=title,Width=510,SizeToContent=SizeToContent.Height,
            MaxHeight=Math.Min(680,SystemParameters.WorkArea.Height*.9),ResizeMode=ResizeMode.NoResize};
        DialogLayout.Apply(dialog,owned:true);
        var root=new DockPanel {Margin=DialogLayout.Inset};
        var footer=new StackPanel {Margin=new Thickness(0,12,0,0)};
        var error=Label("",12,"Warning");
        error.Visibility=Visibility.Collapsed;
        footer.Children.Add(error);
        var actions=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        var cancel=DialogLayout.ActionButton("Cancel");
        cancel.IsCancel=true;actions.Children.Add(cancel);
        var save=DialogLayout.ActionButton(caption);
        save.SetResourceReference(FrameworkElement.StyleProperty,"RulePrimaryButton");
        save.IsDefault=true;
        save.Click+=(_,_)=>{
            try {submit();dialog.DialogResult=true;}
            catch(Exception ex) when(ex is IOException or InvalidDataException or ArgumentException or InvalidOperationException or JsonException)
            {
                error.Text=ex.Message;error.Visibility=Visibility.Visible;
            }
        };
        actions.Children.Add(save);
        footer.Children.Add(actions);
        DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
        root.Children.Add(new ScrollViewer{Content=form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        dialog.Content=root;
        return dialog.ShowDialog()==true;
    }

    private void CreatorField(JsonObject rule,Panel settings)
    {
        var creators=_draft.Creators.ToArray();
        string selected=String(rule["creatorId"]);
        void Edit(RuleCreator? previous)
        {
            var form=new StackPanel();
            var name=TextField(previous?.Name??"",50,_=>{});
            form.Children.Add(Labeled("Name",name));
            var credential=TextField(previous?.Credential??"",100,_=>{});
            form.Children.Add(Labeled("Credential (optional)",credential));
            var urls=new Dictionary<string,TextBox>();
            foreach(string platform in RuleCreator.Platforms)
            {
                var input=TextField(previous?.Links.GetValueOrDefault(platform)??"",200,_=>{});
                input.Tag="HTTPS profile URL";
                urls.Add(platform,input);
                form.Children.Add(Labeled(platform,input));
            }
            if(CreditDialog(previous==null?"New contributor":"Edit contributor",form,"Save profile",()=>{
                string id=_draft.SaveCreator(previous?.Id,name.Text,urls.Where(x=>x.Value.Text.Trim().Length>0)
                    .ToDictionary(x=>x.Key,x=>x.Value.Text.Trim()),credential.Text);
                rule["creatorId"]=id;
            }))Refresh();
        }
        var row=new DockPanel();
        var add=ActionButton("+ Profile",()=>Edit(null));
        var edit=ActionButton("Edit",()=>Edit(creators.Single(c=>c.Id==selected)));
        edit.ToolTip="Updates all rules using this profile.";
        void Update()=>edit.Visibility=selected.StartsWith("local-",StringComparison.Ordinal)?Visibility.Visible:Visibility.Collapsed;
        Update();
        foreach(var action in new[]{add,edit}){DockPanel.SetDock(action,Dock.Right);row.Children.Add(action);}
        var picker=ChoiceField(creators.Select(c=>new Choice(c.Id,c.DisplayName))
            .Prepend(new Choice("","Anonymous")).ToArray(),selected,id=>{
            selected=id;
            if(id.Length==0)rule.Remove("creatorId");else rule["creatorId"]=id;
            Update();Changed();
        });
        picker.Margin=new Thickness(0,0,6,4);
        picker.IsTextSearchEnabled=true;
        picker.ToolTip="Attribution only. Contributor identities are not authenticated.";
        System.Windows.Automation.AutomationProperties.SetName(picker,"Contributor");
        row.Children.Add(picker);
        settings.Children.Add(row);
    }

    private void GuideField(JsonObject rule,Panel details)
    {
        string id=RuleId(rule);
        var section=new StackPanel{Margin=new Thickness(0,18,0,0)};
        var heading=new DockPanel();
        var add=ActionButton("+ Link guide",()=>LinkGuide(id));
        DockPanel.SetDock(add,Dock.Right);heading.Children.Add(add);
        heading.Children.Add(DialogLayout.Heading("Guides (optional)"));
        section.Children.Add(heading);
        var rows=new StackPanel();section.Children.Add(rows);
        void Draw()
        {
            rows.Children.Clear();
            var guides=_draft.LinkedGuides(id);
            add.IsEnabled=guides.Length<16;
            if(guides.Length==0)rows.Children.Add(Label("No guides linked.",12,"PopupMuted"));
            foreach(var guide in guides)
            {
                var row=new DockPanel{Margin=new Thickness(0,3,0,0)};
                var remove=ActionButton("×",()=>{_draft.SetGuideLinked(id,guide.Id,false);Draw();Changed();});
                remove.ToolTip="Unlink guide from this rule";
                DockPanel.SetDock(remove,Dock.Right);row.Children.Add(remove);
                var title=Label("",13);
                title.Inlines.Add(BrowserLinks.Create(guide.Label+" ↗",new ExternalLink(LinkKind.Guide,guide.Url),Ink("Gold")));
                title.ToolTip=guide.Url;row.Children.Add(title);
                rows.Children.Add(new Border{Background=Ink("PopupSurface"),Padding=new Thickness(8,3,4,3),Child=row});
            }
        }
        Draw();details.Children.Add(section);
    }

    private void LinkGuide(string id)
    {
        var linked=_draft.LinkedGuides(id).Select(g=>g.Id).ToHashSet();
        var available=_draft.Guides.Where(g=>!linked.Contains(g.Id)).ToArray();
        var form=new StackPanel();
        var newGuide=new StackPanel();
        var title=TextField("",120,_=>{});
        var url=TextField("",500,_=>{});
        url.Tag="https://youtube.com/… or https://maxroll.gg/…";
        string author="";
        newGuide.Children.Add(Labeled("Title",title));
        newGuide.Children.Add(Labeled("URL",url));
        newGuide.Children.Add(Labeled("Guide author (optional)",ChoiceField(_draft.Creators
            .Select(c=>new Choice(c.Id,c.DisplayName)).Prepend(new Choice("","Unassigned")).ToArray(),"",s=>author=s)));
        string choice=available.Length==0?"new":"";
        newGuide.Visibility=choice=="new"?Visibility.Visible:Visibility.Collapsed;
        if(available.Length>0)
        {
            var picker=ChoiceField(available.Select(g=>new Choice(g.Id,g.Label))
                .Prepend(new Choice("","Choose an existing guide")).Append(new Choice("new","+ New guide")).ToArray(),choice,s=>{
                choice=s;newGuide.Visibility=s=="new"?Visibility.Visible:Visibility.Collapsed;
            });
            form.Children.Add(Labeled("Guide",picker));
        }
        form.Children.Add(newGuide);
        if(CreditDialog("Link guide",form,"Link",()=>{
            if(choice=="new")_draft.AddGuide(id,title.Text,url.Text,author);
            else if(choice.Length==0)throw new InvalidDataException("Choose a guide.");
            else _draft.SetGuideLinked(id,choice,true);
        }))Refresh();
    }
}
