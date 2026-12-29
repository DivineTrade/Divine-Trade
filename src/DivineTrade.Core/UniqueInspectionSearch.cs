// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;

namespace DivineTrade.Core;

// One opportunity per newly inspected item. The UI owns the delay and visibility;
// the gate has no network access, retry loop or scheduling of its own.
public sealed class UniqueInspectionSearch
{
    public static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(700);
    private bool _scheduled;
    private bool _pending;

    public static bool IsEligible(ParsedItem item) =>
        item.Rarity.Equals("Unique", StringComparison.OrdinalIgnoreCase) &&
        !string.IsNullOrWhiteSpace(item.Name) && !string.IsNullOrWhiteSpace(item.BaseType) &&
        !item.Name.Equals(item.BaseType, StringComparison.OrdinalIgnoreCase) &&
        !item.States.Contains("Unidentified", StringComparer.OrdinalIgnoreCase);

    private (string League,string Json)? expected;
    private static (string,string)? Snapshot(TradeDraft draft)
    {
        try
        {
            var link=TradeFilters.Build(draft);
            return link.Warnings.Count==0 ? (draft.League,link.Json) : null;
        }
        catch(Exception ex) when(ex is InvalidDataException or ArgumentException or InvalidOperationException) { return null; }
    }

    public bool TrySchedule(ParsedItem item, bool enabled, TradeDraft? initial=null)
    {
        if (_scheduled) return false;
        _scheduled = true;
        _pending = enabled && IsEligible(item);
        if(_pending && initial!=null)
        {
            expected=Snapshot(initial);
            _pending=expected!=null;
        }
        return _pending;
    }

    public void Cancel() => _pending = false;

    // Only the untouched initial query can be started without a Search
    // click. Invalid, broadened, modified or hidden drafts fail closed.
    public bool TryConsume(ParsedItem item, TradeDraft draft, bool canRun)
    {
        if (!_pending) return false;
        _pending = false; // consume even if blocked; never wait/retry automatically
        if (!canRun || !IsEligible(item)) return false;
        var selected = draft.Choices.Where(c => c.Selected).ToArray();
        return (expected!=null ? Snapshot(draft)==expected : selected.Length==3 && draft.Extra.Count==0) &&
            selected.All(c => c.ElementalScope == ElementalDpsScope.Any) &&
            selected.Count(c => c.Row.Field == TradeField.UniqueName && c.Option == item.Name) == 1 &&
            selected.Count(c => c.Row.Field == TradeField.BaseType && c.Option == item.BaseType) == 1 &&
            selected.Count(c => c.Row.Field == TradeField.Rarity && c.Option == "unique") == 1;
    }
}
