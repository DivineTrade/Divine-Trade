// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using DivineTrade.Core;

namespace DivineTrade.Windows;

internal sealed partial class CommunityRulesWindow : Window
{
    private void TestClipboard()
    {
        string raw;
        try { raw=Clipboard.GetText(); }
        catch(System.Runtime.InteropServices.COMException){ Notice("Clipboard busy. Try again.",true); return; }
        if(!_gameCatalogs.Parser.TryParse(raw,out var item) || item==null)
        {
            Notice("Copy an English item description using Ctrl+Alt+C, then test again.",true);
            return;
        }
        var analysis=_gameCatalogs.Analyze(item,_tradeMappings);
        var snapshot=_draft.ValidatedText();
        if(Selected() is {} selected)
        {
            // Preview even disabled drafts without changing the saved or editable state.
            var pack=JsonNode.Parse(snapshot)!.AsObject();
            var candidate=pack["rules"]!.AsArray().Single(r=>(string?)r!["id"]==RuleId(selected))!.AsObject();
            candidate["enabled"]=true;
            candidate["reviewStatus"]="personal";
            var found=HighlightRules.Parse(pack.ToJsonString()).Evaluate(analysis,_league).Matches.Any(m=>m.Id==RuleId(selected));
            string outcome=found?"Matches this item.":"No match. Check the base, rolls, item state and active period.";
            MessageBox.Show(this,InspectionLayout.Title(item)+"\n"+String(selected["title"])+"\n\n"+outcome+
                "\n\nPreview only. The enabled setting and local counters are unchanged.","Test selected rule",MessageBoxButton.OK,MessageBoxImage.Information);
            return;
        }
        var matches=HighlightRules.Parse(snapshot).Evaluate(analysis,_league).Matches;
        var lines=matches.Take(8).Select(m=>m.Label+" · "+m.RowKeys.Count+" matching lines");
        var message=InspectionLayout.Title(item)+"\n"+matches.Count+" active rule matches\n\n"+string.Join("\n",lines);
        if(matches.Count>8)message+="\n+"+(matches.Count-8)+" more";
        if(matches.Count==0)message+="Check the base type, rarity, rolls and enabled rules.";
        MessageBox.Show(this,message,"Local draft test",MessageBoxButton.OK,MessageBoxImage.Information);
    }

    private void AddShared()
    {
        var file=new Microsoft.Win32.OpenFileDialog { Filter="Shared DivineTrade rule (*.json)|*.json" };
        if(file.ShowDialog(this)!=true)return;
        _selected=_draft.AddSharedRule(HighlightRuleStore.ReadBounded(file.FileName));
        OpenRule(_selected);
        Notice("Added as a disabled draft. Review the rule and enable it before saving.");
    }

    private void Share()
    {
        if(Selected() is not {} rule){Notice("Select a rule first.",true);return;}
        string json=_draft.ShareRule(RuleId(rule));
        var window=new Window {Owner=this,Title="Share one rule",Width=600,Height=510};
        DialogLayout.Apply(window,owned:true);
        var host=new DockPanel {Margin=DialogLayout.Inset};
        window.Content=host;
        var proposal=RuleProposal.Create(json);
        var author=_draft.Creators.FirstOrDefault(c=>c.Id==String(rule["creatorId"]))?.Name;
        var intro=Label(String(rule["title"])+" · "+(string.IsNullOrEmpty(author)?"Anonymous":author)+"\n\n"+
            String(rule["reason"])+"\n\n"+(proposal==null
            ? "This rule is too large for a browser link. Save the file and attach it in Discord."
            : "GitHub opens a public issue draft with this rule, its sources and linked profiles. Review it and click Create. No GitHub account? Save the file and attach it in Discord."),14);
        intro.TextWrapping=TextWrapping.Wrap;
        intro.Margin=new Thickness(0,0,0,10);DockPanel.SetDock(intro,Dock.Top);host.Children.Add(intro);
        var bar=new WrapPanel {Margin=new Thickness(0,10,0,0)};
        if(proposal!=null)bar.Children.Add(ActionButton("Suggest on GitHub ↗",()=>BrowserLinks.Open(proposal,owner:window)));
        bar.Children.Add(ActionButton("Save rule…",()=>{
            var file=new Microsoft.Win32.SaveFileDialog { Filter="Shared rule (*.json)|*.json",FileName="DivineTrade-rule.json" };
            if(file.ShowDialog(window)!=true)return;
            var full=Path.GetFullPath(file.FileName);
            if(full.StartsWith(Path.GetFullPath(_store.LocalPath),StringComparison.OrdinalIgnoreCase) ||
                full.Equals(Path.GetFullPath(_store.DefaultPath),StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Choose a file outside the active rule configuration.");
            File.WriteAllText(full,json);window.Close();Notice("One rule exported.");
        }));
        DockPanel.SetDock(bar,Dock.Bottom);host.Children.Add(bar);
        host.Children.Add(new Expander {Header="Review all shared data",Content=new TextBox {Text=json,IsReadOnly=true,FontFamily=new FontFamily("Consolas"),FontSize=12,
            Background=Ink("Panel"),Foreground=Ink("PopupText"),TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
        window.ShowDialog();
    }

    private void Import()
    {
        var dialog=new Microsoft.Win32.OpenFileDialog { Filter="Community filter (*.json)|*.json",CheckFileExists=true,Multiselect=false };
        if(dialog.ShowDialog(this)!=true)return;
        var text=HighlightRuleStore.ReadBounded(dialog.FileName);
        var parsed=_store.ValidateCompatible(text);
        if(!Confirm($"Load '{parsed.PackTitle}' ({parsed.EnabledCount}/{parsed.Count} enabled) into the editor? Unsaved edits will be replaced. Save to activate."))return;
        _draft.Import(text);Overview();
    }
    private void Export()
    {
        var text=_draft.ExportText();
        var dialog=new Microsoft.Win32.SaveFileDialog { Filter="Community filter (*.json)|*.json",FileName="community-rules.json",DefaultExt=".json",AddExtension=true,OverwritePrompt=true };
        if(dialog.ShowDialog(this)!=true)return;
        // Don't allow exporting into the active config: that would bypass Save.
        var destination=Path.GetFullPath(dialog.FileName);
        if(new[]{_store.DefaultPath,_store.LocalPath,_store.LocalPath+".last-good.json",_store.LocalPath+".previous.json"}
            .Any(p=>string.Equals(destination,Path.GetFullPath(p),StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Choose another file. Use Save to activate the pack.");
        File.WriteAllText(dialog.FileName,text);Notice("Validated draft exported.");
    }
    private void ResetAll()
    {
        if(!Confirm("Restore the bundled starter pack? Current rules and unsaved edits will be replaced in the editor. Save to apply."))return;
        _resetRequested=true;_draft.ResetAll();Overview();
    }
    private void Save()
    {
        if(_draft.EditorError() is {} error)throw new InvalidDataException(error);
        string text=_draft.ValidatedText();
        string? active=null;
        try {active=_store.EditorText();} catch(InvalidDataException){}
        if(active!=_initialText&&!Confirm("The active pack changed while the editor was open. Replace it with this validated draft?"))return;
        if(_loadWarning is not null && !_resetRequested && !Confirm("Replace the incompatible personal config? A backup will be kept."))return;
        var load=_store.Activate(text);
        SavedMessage=load.Warning??(load.IsPersonal?"Personal config saved.":"Default config restored.");
        // Saving starts a fresh comparison against the effective on-disk pack.
        // Rebind the controls to the new nodes without leaving the selected rule.
        var saved=_store.EditorText();
        var draft=new CommunityRuleEditorDraft(saved,_store.DefaultText());
        var offset=_detailScroll.VerticalOffset;
        _initialText=saved;
        draft.ContributorKey=_draft.ContributorKey;
        draft.DefaultContributor=_draft.DefaultContributor;
        _draft=draft;
        _loadedPersonal=load.IsPersonal;
        _loadWarning=load.Warning;
        _resetRequested=false;
        if(_selected is {} id)OpenRule(id);
        else if(_category!=null || _creating || _back.Visibility==Visibility.Visible)
            ChooseCategory(_category,_creating);
        else Overview();
        _detailScroll.ScrollToVerticalOffset(offset);
        Notice(SavedMessage,load.Warning!=null);
    }
    private void OnClosing(object? sender,CancelEventArgs e)
    {
        if((_draft.IsDirty||_resetRequested)&&!Confirm("Discard unsaved rule changes?"))e.Cancel=true;
    }
}
