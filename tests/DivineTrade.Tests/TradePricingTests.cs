// SPDX-License-Identifier: GPL-3.0-only
using DivineTrade.Core;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

// No real credentials, DNS, HTTP or trade API requests from any of these tests.
internal static class TradePricingTests
{
    private static readonly TradeFilterRow Row = new("category", TradeField.Category, "Category", null, "weapon.twosword", "", true);
    private static TradeDraft Draft(string league = "Example League") => new(league, "available", "any", [new(Row, true, Option: "weapon.twosword")]);
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static PricingResult Search(TradePricingClient client, TradeDraft? draft = null) => client.SearchAsync(draft ?? Draft()).GetAwaiter().GetResult();
    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) => new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    private static string SearchFixture(int total = 12) => JsonSerializer.Serialize(new { id = "query_abcd", total, result = Enumerable.Range(1, total).Select(i => "listing" + i) });
    private static string FetchFixture() => """
      {"result":[null,{"id":"listing2","listing":{"indexed":"invalid","price":{"amount":1,"currency":"divine","type":"~price"},"account":{"name":"ExampleSeller"}},"item":{"name":"Second Blade","typeLine":"Tyrant Blade","ilvl":81,"explicitMods":["25% increased Attack Speed"]}},{"id":"listing1","listing":{"indexed":"2026-12-16T12:34:56Z","price":{"amount":30,"currency":"exalted","type":"~b/o"},"account":{"name":"ExampleSeller2"}},"item":{"name":"First Blade","typeLine":"Tyrant Blade","ilvl":80,"properties":[{"name":"Physical Damage","values":[["66-138",0]]}],"explicitMods":["Adds 98 to 140 Cold Damage","+2 to Level of all Melee Skills"]}},{"id":"listing3","listing":{},"item":{"name":"unpriced"}},{"id":"unexpected","listing":{"price":{"amount":1,"currency":"chaos"}},"item":{"name":"not requested"}}]}
      """;

    public static void Register(Action<string, Action> test)
    {
        test("market overview matches root items and rates, including non-divine primary", () =>
        {
            const string sample = """{"core":{"primary":"exalted","rates":{"divine":0.06024,"chaos":0.8333},"items":[{"id":"exalted","name":"Exalted Orb"}]},"items":[{"id":"alch","name":"Orb of Alchemy","detailsId":"orb-of-alchemy"},{"id":"exalted","name":"Exalted Orb"}],"lines":[{"id":"alch","primaryValue":0.2812,"listingCount":99,"volumePrimaryValue":1.5,"maxVolumeCurrency":"exalted","sparkline":{"totalChange":125,"data":[null,0,125]}}]}""";
            var target=new EconomyTarget("Currency",true,"Orb of Alchemy",Stack:100);
            var r=PoeNinjaReferenceClient.Match(sample,target,"exalted",DateTimeOffset.UtcNow)!;
            Check(r.Quote(r.UnitPrice,"Auto")==(.2812m,"exalted") && r.Quote(r.StackPrice!.Value,"Auto")== (28.12m*.06024m,"divine"),"Wrong rate direction");
            Check(r.Quote(1,"Chaos")==(.8333m,"chaos") && r.DetailsId=="orb-of-alchemy","Missing rates or slug");
            Check(r.Volume==1.5m && r.Change==125 && r.Pair=="exalted" && r.Listings==null && r.Samples is [null,0,125],"Missing trend or bad listings");
            var orb=PoeNinjaReferenceClient.Match(sample,target with {Name="Exalted Orb"},"exalted",DateTimeOffset.UtcNow)!;
            Check(orb.Quote(1,"Auto")==(.06024m,"divine"),"Self price or duplicate metadata");
        });
        test("craft prices use exact exchange category, league and shared snapshot", () =>
        {
            const string sample="""{"core":{"primary":"divine","rates":{"exalted":300}},"items":[{"name":"Incurable Hide","id":"hide"}],"lines":[{"id":"hide","primaryValue":0.04}]}""";
            var handler=new Fake(Json(sample));
            using var client=new PoeNinjaReferenceClient(handler,new Clock());
            Check(client.CachedPriceAsync("Incurable Hide","Standard").Result==null && handler.Count==0,"Hover made an HTTP request");
            var result=client.CraftPriceAsync("Incurable Hide","Standard").Result!;
            Check(handler.Calls.Single().Url.EndsWith("league=Standard&type=Forgemarks") &&
                result.Quote(result.UnitPrice,"Auto")== (12m,"exalted"),"Incorrect craft price");
            Check(client.CachedPriceAsync("Incurable Hide","Standard").Result?.UnitPrice==0.04m &&
                client.CachedPriceAsync("Incurable Hide","Other").Result==null && handler.Count==1,"Incorrect cache");
        });
        test("recipe items share a single category refresh and survive reopening", () =>
        {
            const string sample="""{"core":{"primary":"divine"},"items":[{"name":"Greater Exalted Orb","id":"greater"},{"name":"Perfect Exalted Orb","id":"perfect"}],"lines":[{"id":"greater","primaryValue":0.04},{"id":"perfect","primaryValue":0.12}]}""";
            var handler=new Fake(Json(sample));
            using var client=new PoeNinjaReferenceClient(handler,new Clock());
            var results=Task.WhenAll(new[]{"Greater Exalted Orb","Perfect Exalted Orb"}
                .Select(name=>client.CraftPriceAsync(name,"Standard"))).Result;
            Check(results[0]?.UnitPrice==0.04m && results[1]?.UnitPrice==0.12m,"Wrong recipe prices");
            Check(client.CachedPriceAsync("Perfect Exalted Orb","Standard").Result?.UnitPrice==0.12m
                && handler.Count==1,"Duplicate recipe request");
        });
        test("market snapshot survives restart and revalidates after expiry", () =>
        {
            const string sample = """{"core":{"primary":"divine","items":[{"id":"chance","name":"Orb of Chance"}]},"lines":[{"id":"chance","primaryValue":0.05}]}""";
            var clock=new Clock();
            var dir=Directory.CreateTempSubdirectory();
            var item=new ParsedItem("Stackable Currency","Currency","Orb of Chance","Orb of Chance",[],[],[],"");
            try
            {
                var response=Json(sample);
                response.Headers.ETag=new System.Net.Http.Headers.EntityTagHeaderValue("\"v1\"");
                using(var first=new PoeNinjaReferenceClient(new Fake(response),clock,dir.FullName))
                    Check(first.FindAsync(item,"Standard").Result?.UnitPrice==.05m,"No initial price");
                var handler=new Fake(Json("",HttpStatusCode.NotModified));
                using var second=new PoeNinjaReferenceClient(handler,clock,dir.FullName);
                Check(second.CachedPriceAsync("Orb of Chance","Standard").Result?.UnitPrice==.05m &&
                    second.CachedPriceAsync("Orb of Chance","Other").Result==null && handler.Count==0,"Hover must use only this league's cache");
                Check(second.FindAsync(item,"Standard").Result?.UnitPrice==.05m && handler.Count==0,"Restart missed cache");
                clock.Advance(6*60*60-1);
                Check(second.CraftPriceAsync("Orb of Chance","Standard").Result?.UnitPrice==.05m &&
                    handler.Count==0,"Craft price refreshed before six hours");
                clock.Advance(1);
                Check(second.CachedPriceAsync("Orb of Chance","Standard").Result==null && handler.Count==0,"Hover refreshed expired data");
                Check(second.FindAsync(item,"Standard").Result?.RetrievedAt==clock.GetUtcNow() && handler.Count==1,"Expired cache");
                clock.Advance(6*60*60-1);
                Check(second.FindAsync(item,"Standard").Result?.UnitPrice==.05m &&
                    handler.Count==1,"Revalidated snapshot expired early");
            }
            finally { dir.Delete(true); }
        });
        test("economy reference uses separate public GET, category cache, league isolation and 429 backoff", () =>
        {
            const string sample = """{"core":{"primary":"divine","items":[{"id":"chance","name":"Orb of Chance"}]},"lines":[{"id":"chance","primaryValue":0.05}]}""";
            var clock=new Clock();
            var denied=Json("{}", HttpStatusCode.TooManyRequests);
            denied.Headers.RetryAfter=new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(60));
            var handler=new Fake(Json(sample), denied);
            using var client=new PoeNinjaReferenceClient(handler,clock);
            var item=new ParsedItem("Stackable Currency","Currency","Orb of Chance","Orb of Chance",[],[],[],"");
            EconomyReference? Find(string league)=>client.FindAsync(item,league).GetAwaiter().GetResult();
            Check(Find("Example League")?.UnitPrice==0.05m, "Missing price");
            Check(Find("Example League")?.UnitPrice==0.05m && handler.Count==1, "Repeated overview request");
            Check(handler.Calls[0].Method=="GET" && handler.Calls[0].Cookie=="" &&
                handler.Calls[0].Url.StartsWith("https://poe.ninja/poe2/api/economy/exchange/current/overview?"), "Unexpected endpoint or session");
            clock.Advance(4);
            Check(Find("Other League") is null && handler.Count==2, "Cross-league cache leak");
            Check(Find("Other League") is null && handler.Count==2, "429 retry");
        });
        test("pricing: unique auto-search reuses the bounded client and never retries after cooldown", () =>
        {
            var clock = new Clock(); var handler = new Fake(Json(SearchFixture()), Json(FetchFixture()), Json(SearchFixture(0)));
            using var client = new TradePricingClient(handler, clock);
            var item = new ParsedItem("Rings", "Unique", "Evergrasping Ring", "Pearl Ring", [], [], [], "");
            TradeDraft Identity(ParsedItem unique) => new("Example League", "available", "any",
                TradeFilters.Rows(unique, new DpsResult(null, null, null, null, null, [], []), null, TradeMode.Category)
                    .Select(r => new TradeFilterChoice(r, r.DefaultSelected, Option: r.Option ?? "")).ToArray());
            var gate = new UniqueInspectionSearch(); var draft = Identity(item);
            Check(gate.TrySchedule(item, true) && handler.Count == 0, "Scheduling sent HTTP");
            Check(gate.TryConsume(item, draft, true), "Identity search denied");
            var result = Search(client, draft);
            Check(result.Status == PricingStatus.Success && result.Listings.Count == 2 && handler.Count == 2, "Expected one POST + one GET");
            Check(!gate.TryConsume(item, draft, true) && handler.Count == 2, "Repeated timer dispatched a request");
            var nextItem = item with { Name = "Other Ring" }; var nextDraft = Identity(nextItem); var nextGate = new UniqueInspectionSearch();
            Check(nextGate.TrySchedule(nextItem, true) && nextGate.TryConsume(nextItem, nextDraft, true), "New unique not eligible");
            Check(Search(client, nextDraft).Status == PricingStatus.Cooldown && handler.Count == 2, "Auto search bypassed budget");
            clock.Advance(10);
            Check(!nextGate.TryConsume(nextItem, nextDraft, true) && handler.Count == 2, "Auto retry after cooldown");
            Check(Search(client, nextDraft).Status == PricingStatus.NoResults && handler.Count == 3, "Manual retry should be available");
        });
        test("pricing: gem and currency details use the existing bounded response", () =>
        {
            var handler = new Fake(Json(SearchFixture(2)), Json("""
                {"result":[{"id":"listing1","listing":{"price":{"amount":1,"currency":"divine"}},"item":{"typeLine":"Herald of Thunder","properties":[{"name":"Level","values":[["12",0]]},{"name":"Quality","values":[["+20%",1]]}],"sockets":[{},{},{},{}]}},{"id":"listing2","listing":{"price":{"amount":2,"currency":"exalted"}},"item":{"typeLine":"Gemcutter's Prism","stackSize":15}}]}
                """));
            using var client = new TradePricingClient(handler,new Clock());
            var result=Search(client);
            Check(result.Listings.Count==2 && handler.Count==2,"Unexpected fetch or missing listings");
            Check(string.Join(",",InspectionLayout.ListingDetails(InspectionKind.Gem,result.Listings[0]))=="12,4,20%","Gem properties missing");
            Check(InspectionLayout.ListingDetails(InspectionKind.Currency,result.Listings[1]).Single()=="15","Currency stack missing");
        });
        test("pricing: indicators use returned notes and explicit seller status without extra fetch", () =>
        {
            var handler=new Fake(Json(SearchFixture(2)),Json("""
                {"result":[{"id":"listing1","listing":{"price":{"amount":2,"currency":"divine","type":"~price"},"stash":{"name":"~price 2 divine"},"account":{"online":{"status":"afk"}}},"item":{"typeLine":"Example"}},{"id":"listing2","listing":{"price":{"amount":3,"currency":"divine","type":"~price"},"account":{"online":{"status":"offline"}}},"item":{"typeLine":"Example","note":"~price 3 divine"}}]}
                """));
            using var client=new TradePricingClient(handler,new Clock());
            var result=Search(client);
            Check(handler.Count==2 && result.Listings.Count==2,"Unexpected request count");
            Check(result.Listings[0].PriceOrigin==ListingPriceOrigin.Stash && result.Listings[0].Availability==ListingAvailability.Afk,"Stash/AFK evidence lost");
            Check(result.Listings[1].PriceOrigin==ListingPriceOrigin.Individual && result.Listings[1].Availability==ListingAvailability.Offline,"Individual/offline evidence lost");
        });
        test("pricing: guest search works immediately; no cookie, session or browser required", () =>
        {
            var clock = new Clock(); var handler = new Fake(Json(SearchFixture()), Json(FetchFixture()));
            using var client = new TradePricingClient(handler, clock);
            Check(handler.Count == 0, "Guest initialization must do nothing");
            var result = Search(client);
            Check(result.Status == PricingStatus.Success && result.Listings.Count == 2 && handler.Count == 2, "Guest did not use existing pricing pipeline");
            Check(handler.Calls.All(c => c.Cookie.Length == 0), "A guest query must never include a cookie");
            Check(Search(client).Cached && handler.Count == 2, "Guest cache reset on every search");
        });
        test("guest search does not replay server cookies after cache expiry", () =>
        {
            var clock = new Clock(); var first = Json(SearchFixture(0));
            first.Headers.TryAddWithoutValidation("Set-Cookie","example=ignored; Path=/");
            var handler = new Fake(first,Json(SearchFixture(0)));
            using var client = new TradePricingClient(handler, clock);
            Check(Search(client).Status == PricingStatus.NoResults && handler.Count == 1, "Guest search failed");
            Check(Search(client).Cached && handler.Count==1,"Guest cache missed");
            clock.Advance(301);
            Check(Search(client).Status==PricingStatus.NoResults && handler.Count==2 && handler.Calls[1].Cookie.Length==0,"Guest retry failed");
        });
        test("pricing: typed cooldown deadline decreases without HTTP or automatic retry", () =>
        {
            var clock = new Clock(); var handler = new Fake(Json(SearchFixture(0)), Json(SearchFixture(0)));
            using var client = new TradePricingClient(handler, clock);
            Check(Search(client).Status == PricingStatus.NoResults, "First manual search failed");
            var blocked = Search(client, Draft("Other League"));
            var expected = clock.GetUtcNow().AddSeconds(5);
            Check(blocked.Status == PricingStatus.Cooldown && blocked.RetryNotBefore == expected && handler.Count == 1, "Missing local deadline");
            clock.Advance(3);
            var remaining = Search(client, Draft("Other League"));
            Check(remaining.RetryNotBefore == expected && remaining.RetryNotBefore - clock.GetUtcNow() == TimeSpan.FromSeconds(2) && handler.Count == 1, "Deadline moved or request sent during cooldown");
            clock.Advance(7);
            Check(handler.Count == 1, "Countdown itself must never send a request");
            var next = Search(client, Draft("Other League"));
            Check(next.Status == PricingStatus.NoResults && next.RetryNotBefore is null && handler.Count == 2, "New manual click should work after deadline");
        });
        test("pricing: individual boots rarity uses one AND group and the identical browser query", () =>
        {
            var rarity=new TradeFilterRow("mod:2:0",TradeField.ExactStat,"18% increased Rarity of Items found",18,null,"");
            var speed=new TradeFilterRow("mod:1:0",TradeField.ExactStat,"30% increased Movement Speed",30,null,"");
            var draft=new TradeDraft("Example League","available","any",[
                new(Row with {Option="armour.boots"},true,Option:"armour.boots"),
                new(new TradeFilterRow("rarity",TradeField.Rarity,"Rarity",null,"rare",""),true,Option:"rare"),
                new(rarity,true,"16",TradeId:"explicit.stat_3917489142"),
                new(speed,true,"27",TradeId:"explicit.stat_2250533757")
            ]) {Extra=[new SiteValue("es","114")]};
            var handler=new Fake(Json(SearchFixture(0)));
            using var client=new TradePricingClient(handler,new Clock());
            Check(Search(client,draft).Status==PricingStatus.NoResults && handler.Count==1,"Expected one POST, no fee/fetch/retry");
            using var request=JsonDocument.Parse(handler.Calls[0].Body);
            var query=request.RootElement.GetProperty("query");
            Check(query.GetRawText()==TradeFilters.Build(draft).Json,"Browser and POST query differ");
            var groups=query.GetProperty("stats");
            Check(groups.GetArrayLength()==1 && groups[0].GetProperty("type").GetString()=="and","Unexpected weighted or count group");
            Check(groups[0].GetProperty("filters").GetArrayLength()==2,"Wrong number of stat filters");
            Check(Search(client,draft).Cached && handler.Count==1,"Simplified query should reuse existing cache");
        });
        test("pricing: Maelström Charm keeps the supplied weighted query across guest rejection and manual retry", () =>
        {
            const string token="H4sIAAAAAAAACqWR3W6DMAyF38XXqBr9GTSvMlUoC6azFBIWO9sQyrtPoWiiKr3aVRzZ_s6xPQGLlsigJvCDkHeggNHEoN8tQirmPIN6m0DGAUHBN9L1Q6CAL20j5saeHKj9SyqgIysYbuXUggL8GSwZkl3GNIdzWR3rc3ncQwEtcdZoQXXaMq54i4IqUyoWDvX_41wyaRlAuxY2rA6MsfW729OIF20btNijy1FAJhbtDD5MXlXpwcWf8fsFnOrqeChfq9MDpKw3IJd0WRnNlWya1X8VGh9CHCT3ri45Y_IVewrBh2dZ1s4IdbSdT6mYV_dMWQtefRjvWrUxyOzDuNN9tChZJehAcl_mvIuOPuOsktIvMyG5IY4CAAA";
            using var compressed=new MemoryStream(Convert.FromBase64String(token.Replace('-','+').Replace('_','/').PadRight((token.Length+3)/4*4,'=')));
            using var raw=new System.IO.Compression.GZipStream(compressed,System.IO.Compression.CompressionMode.Decompress);
            var expected=System.Text.Json.Nodes.JsonNode.Parse(raw);
            var rarity=new TradeFilterRow("pseudo:item-rarity",TradeField.PseudoStat,"Item rarity sum",23,null,"")
                {AggregateTradeIds=["explicit.stat_3917489142","implicit.stat_3917489142"]};
            var draft=new TradeDraft("Conquerors of Wraeclast","securable","false",[
                new(Row with {Option="accessory.amulet"},true,Option:"accessory.amulet"),
                new(new TradeFilterRow("rarity",TradeField.Rarity,"Rarity",null,"rare",""),true,Option:"nonunique"),
                new(rarity,true,"20"),
                new(new TradeFilterRow("pseudo:ele-res-sum",TradeField.PseudoStat,"Ele Res",86,null,""),true,"77",TradeId:"pseudo.pseudo_total_elemental_resistance"),
                new(new TradeFilterRow("mod:5:0",TradeField.ExactStat,"21% increased Critical Hit Chance",21,null,""),true,"18",TradeId:"explicit.stat_587431675")
            ]) {Extra=[new SiteValue("mirrored",Option:"false"),new SiteValue("sanctified",Option:"false")]};
            var handler=new Fake(Json("""{"error":{"code":2,"message":"Query is too complex."}}""", HttpStatusCode.BadRequest),Json(SearchFixture(0)));
            var clock=new Clock();
            using var client=new TradePricingClient(handler,clock);
            Check(Search(client,draft).Status==PricingStatus.QueryTooComplex && handler.Count==1,"Expected guest rejection");
            clock.Advance(60);
            Check(Search(client,draft).Status==PricingStatus.NoResults && handler.Count==2,"Manual search after rejection");
            foreach(var call in handler.Calls)
                Check(System.Text.Json.Nodes.JsonNode.DeepEquals(expected,System.Text.Json.Nodes.JsonNode.Parse(call.Body)!["query"]),"Filters differ from the supplied URL");
        });
        test("pricing: guest complexity error preserves filters; never retries", () =>
        {
            var handler = new Fake(Json("""{"error":{"code":2,"message":"Query is too complex. Please reduce the amount of filters used. Logging in will increase this limit."}}""", HttpStatusCode.BadRequest));
            using var client = new TradePricingClient(handler, new Clock());
            Check(Search(client).Status == PricingStatus.QueryTooComplex && handler.Count == 1 && handler.Calls[0].Cookie.Length == 0, "Complexity case not recognized or retried");
            Check(Search(client).Status == PricingStatus.Cooldown && handler.Count == 1, "Complexity error didn't retain rate budget");
        });
        test("pricing: manual guest search; bounded two requests and site sort", () =>
        {
            var clock = new Clock(); var handler = new Fake(Json(SearchFixture()), Json(FetchFixture()));
            using var client = new TradePricingClient(handler, clock);
            Check(handler.Count == 0, "Construction made network requests");
            var result = Search(client);
            Check(result.Status == PricingStatus.Success && result.Total == 12 && handler.Count == 2, "Expected one POST + one GET");
            Check(result.Listings.Select(l => l.Id).SequenceEqual(new[] { "listing1", "listing2" }), "Server order or invalid rows");
            Check(result.Listings[0].ListedAt == new DateTimeOffset(2026, 12, 16, 12, 34, 56, TimeSpan.Zero) && result.Listings[1].ListedAt is null, "Listing timestamp must be optional and preserve server value");
            Check(result.Listings[0].Amount == 30 && result.Listings[0].Currency == "exalted" && result.Listings[0].Mods.Count == 2, "Actual listing fields incorrect");
            Check(result.BrowserUrl == "https://www.pathofexile.com/trade2/search/poe2/Example%20League/query_abcd", "Browser fallback wrong");
            Check(handler.Calls[0].Method == "POST" && handler.Calls[0].Url == "https://www.pathofexile.com/api/trade2/search/poe2/Example%20League", "Search route");
            using var body = JsonDocument.Parse(handler.Calls[0].Body);
            Check(body.RootElement.GetProperty("sort").GetProperty("price").GetString() == "asc", "Missing price sort");
            Check(body.RootElement.GetProperty("query").GetRawText() == TradeFilters.Build(Draft()).Json, "Different filters from browser");
            Check(handler.Calls[1].Url == "https://www.pathofexile.com/api/trade2/fetch/" + string.Join(",", Enumerable.Range(1, 10).Select(i => "listing" + i)) + "?query=query_abcd&realm=poe2", "Fetch budget or route");
            Check(Search(client).Cached && handler.Count == 2, "Identical search not cached");
            Check(Search(client, Draft("Other League")).Status == PricingStatus.Cooldown && handler.Count == 2, "Local gap missing");
        });
        test("pricing: empty results never fetch; EE2 five-minute cache expiry", () =>
        {
            var clock = new Clock(); var handler = new Fake(Json(SearchFixture(0)), Json(SearchFixture(0)));
            using var client = new TradePricingClient(handler, clock);
            Check(Search(client).Status == PricingStatus.NoResults && handler.Count == 1, "Empty search requested details");
            clock.Advance(46); Check(Search(client).Cached && handler.Count == 1, "Cache expired before five minutes");
            clock.Advance(253); Check(Search(client).Cached && handler.Count == 1, "Cache not available at 299s");
            clock.Advance(1); Check(!Search(client).Cached && handler.Count == 2, "Cache did not expire at 300s");
        });
        test("pricing: a server penalty blocks both endpoints without retry", () =>
        {
            var response=Json(SearchFixture());
            response.Headers.TryAddWithoutValidation("X-Rate-Limit-Rules","account");
            response.Headers.TryAddWithoutValidation("X-Rate-Limit-Account","5:60:60");
            response.Headers.TryAddWithoutValidation("X-Rate-Limit-Account-State","5:60:60");
            var handler=new Fake(response);
            using var client=new TradePricingClient(handler,new Clock());
            Check(Search(client).Status==PricingStatus.Partial && handler.Count==1,"Server penalty ignored");
            Check(Search(client).Status==PricingStatus.Cooldown && handler.Count==1,"Automatic retry");
        });
        test("pricing: budget learns all server windows below the limit and retains them across missing/lower headers", () =>
        {
            var clock = new Clock();
            var response = Json(SearchFixture());
            response.Headers.TryAddWithoutValidation("X-Rate-Limit-Policy", "trade-search-request-limit");
            response.Headers.TryAddWithoutValidation("X-Rate-Limit-Rules", "ip,account");
            response.Headers.TryAddWithoutValidation("X-Rate-Limit-Ip", "20:60:60");
            response.Headers.TryAddWithoutValidation("X-Rate-Limit-Ip-State", "1:60:0");
            response.Headers.TryAddWithoutValidation("X-Rate-Limit-Account", "4:60:60,10:300:120");
            response.Headers.TryAddWithoutValidation("X-Rate-Limit-Account-State", "4:60:0,2:300:0");
            var fetch = Json(FetchFixture());
            // A lower server count must not prematurely release local slots.
            // IP/300s header omissions must not discard those learned windows.
            fetch.Headers.TryAddWithoutValidation("X-Rate-Limit-Policy", "trade-search-request-limit");
            fetch.Headers.TryAddWithoutValidation("X-Rate-Limit-Rules", "account");
            fetch.Headers.TryAddWithoutValidation("X-Rate-Limit-Account", "4:60:60");
            fetch.Headers.TryAddWithoutValidation("X-Rate-Limit-Account-State", "1:60:0");
            var handler = new Fake(response, fetch, Json(SearchFixture(0)));
            using var client = new TradePricingClient(handler, clock);
            Check(Search(client).Status == PricingStatus.Success && handler.Count == 2, "Below-limit search/fetch should fit");
            clock.Advance(10);
            var blocked = Search(client, Draft("Other League"));
            Check(blocked.Status == PricingStatus.Cooldown && handler.Count == 2 &&
                blocked.RetryNotBefore == clock.GetUtcNow().AddSeconds(52), "Learned window failed to block third request");
            // Cached results must remain usable without borrowing a slot.
            Check(Search(client).Cached && handler.Count == 2, "Cache unavailable during rate limit");
            clock.Advance(52);
            Check(Search(client, Draft("Other League")).Status == PricingStatus.NoResults && handler.Count == 3, "Server window never released");
        });
        test("pricing: learned external quota count survives restart", () =>
        {
            var clock = new Clock();
            var path = Path.Combine(Path.GetTempPath(), "divine-window-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                var response = Json(SearchFixture());
                response.Headers.TryAddWithoutValidation("X-Rate-Limit-Policy", "trade-search-request-limit");
                response.Headers.TryAddWithoutValidation("X-Rate-Limit-Rules", "account");
                response.Headers.TryAddWithoutValidation("X-Rate-Limit-Account", "4:60:60");
                response.Headers.TryAddWithoutValidation("X-Rate-Limit-Account-State", "4:60:0");
                var original = new Fake(response, Json(FetchFixture()));
                using (var client = new TradePricingClient(original, clock, path))
                    Check(Search(client).Status == PricingStatus.Success && original.Count == 2, "Initial requests");
                clock.Advance(10);
                var next = new Fake(Json(SearchFixture(0)));
                using var restarted = new TradePricingClient(next, clock, path);
                Check(Search(restarted).Status == PricingStatus.Cooldown && next.Count == 0, "Restart released learned slots early");
                clock.Advance(52);
                Check(Search(restarted).Status == PricingStatus.NoResults && next.Count == 1, "Restarted learned budget did not release");
            }
            finally { File.Delete(path); File.Delete(path + ".tmp"); }
        });
        test("pricing: search and fetch learn independent windows and allow the last slot", () =>
        {
            var clock=new Clock();
            var response=Json(SearchFixture());
            response.Headers.TryAddWithoutValidation("X-Rate-Limit-Rules","account");
            response.Headers.TryAddWithoutValidation("X-Rate-Limit-Account","5:60:60");
            response.Headers.TryAddWithoutValidation("X-Rate-Limit-Account-State","4:60:0");
            var handler=new Fake(response,Json(FetchFixture()),Json(SearchFixture(0)));
            using var client=new TradePricingClient(handler,clock);
            Check(Search(client).Status==PricingStatus.Success && handler.Count==2,"Search quota incorrectly blocked fetch");
            clock.Advance(5);
            Check(Search(client,Draft("Other League")).Status==PricingStatus.NoResults,"Last slot unavailable");
            Check(Search(client,Draft("Third League")).Status==PricingStatus.Cooldown && handler.Count==3,"Exceeded server quota");
        });
        test("pricing: failed detail fetch has a five-second gap and resumes without POST", () =>
        {
            var clock = new Clock();
            var handler = new Fake(Json(SearchFixture()), Json("not valid json"), Json(FetchFixture()));
            using var client = new TradePricingClient(handler, clock);
            Check(Search(client).Status == PricingStatus.Partial && handler.Count == 2, "Invalid fetch must fail");
            Check(Search(client).Status == PricingStatus.Cooldown && handler.Count == 2, "Failed fetch bypassed gap");
            clock.Advance(5);
            Check(Search(client).Status == PricingStatus.Success && handler.Count == 3 && handler.Calls[2].Method == "GET", "Retry not limited to details");
        });
        test("pricing: rule editor and overlay share 429 cooldown in either direction",()=>{
            var catalog=TradeStatCatalog.Load(Path.Combine(AppContext.BaseDirectory,"data","trade-stats.en.json"));
            using var doc=JsonDocument.Parse("""{"uniqueName":["Widowhail"]}""");
            var editor=RuleTradeSearch.Create(doc.RootElement,catalog,"Example League","available").Single().Draft;
            foreach(bool editorFirst in new[]{true,false})
            {
                var response=Json("{}",HttpStatusCode.TooManyRequests);
                response.Headers.RetryAfter=new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(60));
                var handler=new Fake(response);
                using var client=new TradePricingClient(handler,new Clock());
                var first=Search(client,editorFirst?editor:Draft());
                var second=Search(client,editorFirst?Draft():editor);
                Check(first.Status==PricingStatus.Cooldown && second.Status==PricingStatus.Cooldown &&
                    first.RetryNotBefore==second.RetryNotBefore && handler.Count==1,"Editor and inspector used different budgets");
            }
        });
        test("pricing: 429 ignores repeated clicks and survives restart", () =>
        {
            var clock = new Clock(); var path = Path.Combine(Path.GetTempPath(), "divine-budget-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                var response = Json("{}", (HttpStatusCode)429); response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(180));
                var handler = new Fake(response);
                using (var client = new TradePricingClient(handler, clock, path))
                {
                     var blocked = Search(client); Check(blocked.Status == PricingStatus.Cooldown && blocked.RetryNotBefore == clock.GetUtcNow().AddSeconds(182), "429 not respected or wrong deadline");
                    Check(handler.Count == 1, "Unexpected retry");
                }
                var next = new Fake(Json(SearchFixture(0))); using var restarted = new TradePricingClient(next, clock, path);
                clock.Advance(150); var pending = Search(restarted); Check(pending.Status == PricingStatus.Cooldown && pending.RetryNotBefore - clock.GetUtcNow() == TimeSpan.FromSeconds(32) && next.Count == 0, "Retry-After deadline lost on restart");
                clock.Advance(33); Check(Search(restarted).Status == PricingStatus.NoResults && next.Count == 1, "Cooldown not released after expiry");
            }
            finally { File.Delete(path); File.Delete(path + ".tmp"); }
        });
        test("pricing: 403, 401 and redirects do not retry or change identity", () =>
        {
            foreach (var status in new[] { HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized, HttpStatusCode.Redirect })
            {
                var response = Json("{}", status); response.Headers.Location = new Uri("https://example.invalid/collect");
                var handler = new Fake(response); using var client = new TradePricingClient(handler, new Clock());
                Check(Search(client).Status == PricingStatus.Denied && handler.Count == 1, "Denied/redirect not fail-closed");
                Check(Search(client).Status == PricingStatus.Cooldown && handler.Count == 1, "Guest rejection must not reset rate budget");
            }
        });
        test("pricing: invalid reply, invalid IDs, fetch failure and pre-cancelled click", () =>
        {
            var clock = new Clock();
            var cases = new[] { Json("not JSON"), Json("{\"id\":\"https://example.invalid\",\"total\":1,\"result\":[\"id\"]}"), new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>Challenge</html>", Encoding.UTF8, "text/html") } };
            foreach (var response in cases)
            {
                var handler = new Fake(response); using var client = new TradePricingClient(handler, clock);
                Check(Search(client).Status == PricingStatus.Unavailable && handler.Count == 1, "Unsafe response accepted");
            }
            var fetchFailed = new Fake(Json(SearchFixture()), Json("{}", HttpStatusCode.ServiceUnavailable));
            using var partial = new TradePricingClient(fetchFailed, clock);
            var r = Search(partial); Check(r.BrowserUrl != null && r.Total == 12 && fetchFailed.Count == 2, "Lost browser fallback on fetch failure");
            var never = new Fake(); using var cancelled = new TradePricingClient(never, clock);
            using var cts = new CancellationTokenSource(); cts.Cancel();
            try { cancelled.SearchAsync(Draft(), cts.Token).GetAwaiter().GetResult(); throw new Exception("Cancelled request returned"); }
            catch (OperationCanceledException) { Check(never.Count == 0, "Cancelled request sent"); }
        });
    }
    private sealed class Clock : TimeProvider
    {
        private DateTimeOffset _time = DateTimeOffset.UnixEpoch.AddDays(10);
        public override DateTimeOffset GetUtcNow() => _time;
        public void Advance(int seconds) => _time = _time.AddSeconds(seconds);
    }
    private sealed class Fake : HttpMessageHandler
    {
        private readonly Queue<HttpResponseMessage> _responses;
        public Fake(params HttpResponseMessage[] responses) => _responses = new(responses);
        public readonly List<(string Method, string Url, string Cookie, string Body)> Calls = new();
        public int Count => Calls.Count;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Check(!request.Headers.Contains("Cookie") && request.Headers.Authorization is null, "Unexpected credentials");
            Calls.Add((request.Method.Method, request.RequestUri!.AbsoluteUri, request.Headers.TryGetValues("Cookie", out var cookies) ? string.Join(";", cookies) : "", request.Content == null ? "" : await request.Content.ReadAsStringAsync(cancellationToken)));
            if (_responses.Count == 0) throw new Exception("Unexpected HTTP request");
            return _responses.Dequeue();
        }
    }
}
