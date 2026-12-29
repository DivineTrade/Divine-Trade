// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DivineTrade.Core;

// A local journal separate from editable and shareable rule packs.
public sealed class RuleActivity
{
    public sealed record Check(string League,string Listing,string Conditions,string Variant,
        DateTimeOffset Time,string Result,bool Cached,string[]? Offers=null);
    private sealed record Entry(string Rule,string? Item,Check? Search);
    private readonly string _path;
    private readonly Dictionary<string,HashSet<string>> _items=new();
    private readonly Dictionary<string,(int Count,Check Last)> _checks=new();
    private readonly Dictionary<string,List<Check>> _recent=new();
    public Check[] Recent(string id){lock(_gate)return _recent.GetValueOrDefault(id)?.ToArray()??[];}
    private readonly object _gate=new();
    private Task _writes=Task.CompletedTask;
    public volatile bool StorageError;
    public RuleActivity(string path)
    {
        _path=path;
        try
        {
            if(File.Exists(path))
                foreach(var line in File.ReadLines(path))
                    try
                    {
                        if(JsonSerializer.Deserialize<Entry>(line) is {Rule.Length:>0} e) Apply(e);
                    }
                    catch(JsonException){StorageError=true;}
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){StorageError=true;}
    }
    public static string Fingerprint(string text)=>Convert.ToHexString(SHA256.HashData(
        Encoding.UTF8.GetBytes(text.ReplaceLineEndings("\n").Trim())));
    public int Hits(string id){lock(_gate)return _items.GetValueOrDefault(id)?.Count??0;}
    public int Searches(string id){lock(_gate)return _checks.GetValueOrDefault(id).Count;}
    public Check? Latest(string id){lock(_gate)return _checks.GetValueOrDefault(id).Last;}
    public Task FlushAsync(){lock(_gate)return _writes;}
    public void Clear()
    {
        lock(_gate)
        {
            _writes.GetAwaiter().GetResult();
            File.Delete(_path);
            _items.Clear();
            _checks.Clear();
            _recent.Clear();
            StorageError=false;
        }
    }
    public void Observe(string raw,IEnumerable<string> rules)
    {
        var ids=rules.Distinct().ToArray();
        if(ids.Length==0 || string.IsNullOrWhiteSpace(raw))return;
        var item=Fingerprint(raw);
        foreach(var id in ids)Record(new(id,item,null));
    }
    public void Searched(string id,string conditions,TradeDraft draft,string variant,PricingResult result)
    {
        var first=result.Listings.FirstOrDefault(l=>l.Amount>0 && !string.IsNullOrWhiteSpace(l.Currency));
        var summary=result.Status switch
        {
            PricingStatus.NoResults=>"No listings",
            PricingStatus.Success or PricingStatus.Partial=>
                $"{result.Total} results"+(first==null?"":$" · First ask {first.Amount:0.####} {first.Currency}")+
                (result.Status==PricingStatus.Partial?" · Partial":""),
            _=>"Search failed · "+result.Status
        };
        Record(new(id,null,new(draft.League,draft.Status,Fingerprint(conditions),variant,
            result.ObservedAt??DateTimeOffset.UtcNow,summary,result.Cached,
            result.Listings.Take(10).Select(l=>
                $"{l.Amount:0.####} {l.Currency}   ·   {l.Name} {l.BaseType}".TrimEnd()+
                (l.ItemLevel is {} level?$"   ·   iLvl {level}":"")).ToArray())));
    }
    private bool Apply(Entry e)
    {
        if(e.Search is {} search)
        {
            _checks[e.Rule]=(_checks.GetValueOrDefault(e.Rule).Count+1,search);
            if(!_recent.TryGetValue(e.Rule,out var rows))_recent[e.Rule]=rows=new();
            rows.Insert(0,search);
            if(rows.Count>5)rows.RemoveAt(5);
            return true;
        }
        if(e.Item==null)return false;
        if(!_items.TryGetValue(e.Rule,out var seen))_items[e.Rule]=seen=new();
        return seen.Add(e.Item);
    }
    private void Record(Entry e)
    {
        lock(_gate)
        {
            if(!Apply(e))return;
            _writes=_writes.ContinueWith(_=>{
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
                    File.AppendAllText(_path,JsonSerializer.Serialize(e)+"\n");
                }
                catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){StorageError=true;}
            },TaskScheduler.Default);
        }
    }
}
