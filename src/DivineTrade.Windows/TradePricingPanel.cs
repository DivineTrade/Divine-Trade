// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using DivineTrade.Core;

namespace DivineTrade.Windows;

// Shared results and request lifecycle for the inspector and rule preview.
internal sealed class TradePricingPanel : StackPanel
{
    private readonly TradePricingClient _client;
    private readonly InspectionPageLayout _layout;
    private InspectionKind _kind=>_layout.Kind;
    private readonly Action _opened;
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
    private readonly StackPanel _list = new();
    private readonly Button _cancel = new() { Content = "Cancel", Visibility = Visibility.Collapsed };
    private CancellationTokenSource? _pending;
    private string? _browserUrl;
    private bool _clearing;
    private readonly DispatcherTimer _countdown = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private DateTimeOffset? _retryNotBefore;
    private int _lastSeconds;
    public event Action<int>? CountdownChanged;
    internal event Action<TradeDraft,PricingResult>? SearchFinished;
    public event Action? BusyChanged;
    public bool IsBusy => _pending is not null;

    public TradePricingPanel(TradePricingClient client, Action opened, InspectionPageLayout layout)
    {
        _layout = layout;
        _client = client; _opened = opened;
        _countdown.Tick += (_, _) => UpdateCountdown();
        Visibility = Visibility.Collapsed;
        Margin = new Thickness(0, 6, 0, 4);
        Children.Add(InspectorRowLayout.Divider());
        var title = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(_cancel, Dock.Right); title.Children.Add(_cancel);
        title.Children.Add(_status);
        Children.Add(title); Children.Add(_list);
        _cancel.Click += (_, _) => { Clear(); Visibility = Visibility.Visible; Status("Search cancelled. Click Search to try again."); };
        Unloaded += (_, _) => Clear();
        IsVisibleChanged += (_, _) => { if (!IsVisible && !_clearing) Clear(); };
    }

    public void Clear(bool preserveCooldown = false)
    {
        if (_clearing) return;
        _clearing = true;
        try
        {
            _pending?.Cancel(); _pending = null; BusyChanged?.Invoke();
            bool keepCooldown = preserveCooldown && IsVisible &&
                _retryNotBefore is { } deadline && deadline > DateTimeOffset.UtcNow;
            if (!keepCooldown) StopCountdown();
            _browserUrl = null; _list.Children.Clear(); _status.Text = ""; _status.ToolTip = null;
            _cancel.Visibility = Visibility.Collapsed;
            if (keepCooldown)
            {
                _lastSeconds = 0;
                UpdateCountdown();
                if (_retryNotBefore is not null) _countdown.Start();
            }
            else Visibility = Visibility.Collapsed;
        }
        finally { _clearing = false; }
    }
    public async void Start(TradeDraft draft,Action? completed=null)
    {
        if (IsBusy) return;
        Clear(); Visibility = Visibility.Visible;
        _cancel.Visibility = Visibility.Visible;
        var pending = new CancellationTokenSource(); _pending = pending; BusyChanged?.Invoke();
        Status("Searching selected filters…"); Reveal();
        try
        {
            var result = await _client.SearchAsync(draft, pending.Token);
            if (!ReferenceEquals(_pending, pending) || !IsVisible || pending.IsCancellationRequested) return;
            if(result.Status is PricingStatus.Success or PricingStatus.NoResults or PricingStatus.Partial)completed?.Invoke();
            SearchFinished?.Invoke(draft,result);
            Display(result, draft);
        }
        catch (OperationCanceledException) { }
        finally
        {
            if (ReferenceEquals(_pending, pending)) { _pending = null; _cancel.Visibility = Visibility.Collapsed; BusyChanged?.Invoke(); }
            pending.Dispose();
        }
    }
    public bool TryOpenResults()
    {
        if (_browserUrl is null) return false;
        if(BrowserLinks.Open(new ExternalLink(LinkKind.Trade,_browserUrl)))_opened();
        return true;
    }

    private void Display(PricingResult result, TradeDraft draft)
    {
        string listingStatus = draft.Status, league = draft.League;
        _list.Children.Clear(); _browserUrl = result.BrowserUrl;
        bool success = result.Status is PricingStatus.Success or PricingStatus.NoResults;
        bool hasSearch = success || result.Status == PricingStatus.Partial || result.BrowserUrl is not null;
        string count = hasSearch ? $"Matched: {result.Total:N0}" : "";
        string availability = PriceCheckSettings.ListingLabel(listingStatus);
        string shown=result.Listings.Count>0 ? $" · {result.Listings.Count} shown" : "";
        Status(success ? count + " · " + availability + (shown.Length==0?" · no priced listings":shown) + (result.Cached ? " · cached" : "")
            : (count.Length > 0 ? count + shown + " · " : "") + result.Message, !success);
        if(success && result.Listings.Count>0)
        {
            _status.TextWrapping=TextWrapping.NoWrap;
            _status.TextTrimming=TextTrimming.CharacterEllipsis;
            _status.FontSize=11;
        }
        if(success && result.Total==0 && result.Listings.Count==0)
            Status("No matches · Try lowering a minimum or deselecting a filter, then search again.");
        if (result.Status == PricingStatus.QueryTooComplex)
        {
            // Keep the user's exact query. The server does not identify a single offending stat.
            Status("Too complex for guest search. Reduce filters or use Trade ↗ with all filters.",true);
        }
        _status.ToolTip = _status.Text + "\n" + result.Message + "\nGuest search" +
            " · Experimental web API · " + (result.ObservedAt?.LocalDateTime.ToString("HH:mm:ss") ?? "—");
        if (result.RetryNotBefore is { } deadline)
        {
            _retryNotBefore = deadline;
            UpdateCountdown();
            if (_retryNotBefore is not null) _countdown.Start();
        }
        if (result.Listings.Count > 0)
        {
            _list.Children.Add(TableRow(_layout.Columns, true, false));
            int index = 0;
            var rates=CurrencyRateStore.Load(league);
            foreach (var listing in result.Listings)
            {
                string price = listing.Amount.ToString("0.############################", CultureInfo.InvariantCulture) + " " + Currency(listing.Currency);
                if(listing.PriceOrigin==ListingPriceOrigin.Stash)price+=" ?";
                decimal? converted=listing.Currency!="exalted"?rates?.ConvertToExalted(listing,league,DateTimeOffset.UtcNow):null;
                string equivalent=converted is decimal n?"≈ "+n.ToString(n<0.01m?"0.########":"0.##",CultureInfo.InvariantCulture)+" Ex":"";
                var values = new[] { price }.Concat(InspectionLayout.ListingDetails(_kind, listing))
                    .Append(ListedAge(listing.ListedAt, DateTimeOffset.UtcNow)).ToArray();
                var row = TableRow(values, false, index++ % 2 != 0,listing,equivalent);
                row.ToolTip = string.Join("\n", new[] {
                    string.Join(" · ", new[] { listing.Name, listing.BaseType }.Where(t => t.Length > 0).Distinct()),
                    listing.ListedAt?.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) ?? "Listing time unavailable",
                    listing.PriceOrigin==ListingPriceOrigin.Stash?"? Price matches stash tab pricing, not an individual item note.": "",
                    listing.Availability!=ListingAvailability.Unknown?"Seller: "+listing.Availability:"",
                    equivalent.Length>0?"Local comparison only: "+equivalent+" · "+rates!.Description:"",
                    _kind == InspectionKind.Currency ? "Price as listed (not a converted unit price)." : "",
                    string.Join(" · ", listing.Properties), string.Join("\n", listing.Mods)
                }.Where(t => t.Length > 0));
                _list.Children.Add(row);
            }
        }
        Reveal();
    }

    private void StopCountdown()
    {
        _countdown.Stop();
        _retryNotBefore = null;
        _lastSeconds = 0;
        CountdownChanged?.Invoke(0);
    }

    private void UpdateCountdown()
    {
        if (_retryNotBefore is not { } deadline) return;
        int seconds = (int)Math.Clamp(Math.Ceiling((deadline - DateTimeOffset.UtcNow).TotalSeconds), 0, int.MaxValue);
        if (seconds == 0)
        {
            StopCountdown();
            Status("Cooldown complete. Click Search to try again.");
            return;
        }
        if (seconds == _lastSeconds) return;
        _lastSeconds = seconds;
        Status($"Rate limit / cooldown: {seconds} s remaining. Manual retry only.", true);
        CountdownChanged?.Invoke(seconds);
    }

    private Border TableRow(System.Collections.Generic.IReadOnlyList<string> values, bool header, bool alternate,
        PricingListing? listing=null,string equivalent="")
    {
        var grid = new Grid();
        // Responsive widths: price gets the largest share. Gem columns
        // fit the same inspector width; unique rows don't waste an iLvl column.
        var widths=_layout.ColumnWidths;
        for(int i=0;i<values.Count;i++)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(widths[i],GridUnitType.Star) });
        for (int i = 0; i < values.Count; i++)
        {
            var cell = new TextBlock { Text = values[i], FontSize = header ? InspectorRowLayout.HeadingSize : InspectorRowLayout.LabelSize,
                FontWeight = header || i == 0 ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = Ink(header ? "Muted" : i == 0 ? "Gold" : "Text"),
                TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 1, 4, 1) };
            FrameworkElement content=cell;
            if(!header && i==0 && equivalent.Length>0)
            {
                var priceCell=new StackPanel();
                priceCell.Children.Add(cell);
                priceCell.Children.Add(new TextBlock{Text=equivalent,FontSize=10,Foreground=Ink("Muted"),Margin=new Thickness(4,0,4,0)});
                content=priceCell;
            }
            if(!header && i==values.Count-1 && listing is not null &&
                listing.Availability is ListingAvailability.Afk or ListingAvailability.Offline)
            {
                cell.Inlines.Clear();
                cell.Inlines.Add(new Run("● "){Foreground=Ink(listing.Availability==ListingAvailability.Afk?"Warning":"Corrupted")});
                cell.Inlines.Add(new Run(values[i]));
            }
            Grid.SetColumn(content, i); grid.Children.Add(content);
        }
        return new Border { Background = header ? Brushes.Transparent : InspectorStripe.BrushFor(alternate ? 1 : 0),
            BorderBrush = Ink("Rule"), BorderThickness = header ? new Thickness(0, 0, 0, 1) : new Thickness(0),
            Padding = new Thickness(3, 3, 3, 3), Child = grid };
    }

    private static string ListedAge(DateTimeOffset? listedAt, DateTimeOffset now)
    {
        if (listedAt is not { } at || at > now) return "—";
        var age = now - at;
        if (age.TotalMinutes < 1) return $"{(int)age.TotalSeconds}s ago";
        if (age.TotalHours < 1) return $"{(int)age.TotalMinutes}m ago";
        if (age.TotalDays < 1) return $"{(int)age.TotalHours}h ago";
        return $"{(int)age.TotalDays}d ago";
    }
    private static string Currency(string id) => id switch { "divine" => "Divine", "exalted" => "Exalted", "chaos" => "Chaos", "mirror" => "Mirror", _ => id };
    private void Status(string text, bool warning = false)
    {
        _status.TextWrapping=TextWrapping.Wrap;
        _status.TextTrimming=TextTrimming.None;
        _status.FontSize=12;
        _status.Text=text;
        _status.Foreground=Ink(warning?"Warning":"Muted");
    }
    private static Brush Ink(string key) => (Brush)Application.Current.FindResource(key);
    private void Reveal() => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
    {
        if (!IsVisible) return;
        _status.BringIntoView(new Rect(0, 0, 1, 1));
        if (Window.GetWindow(this) is { IsVisible: true } window) NativeMethods.ClampInspectorToWorkArea(window);
    }));
}
