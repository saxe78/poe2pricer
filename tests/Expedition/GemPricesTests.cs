// Run from the repository root with dotnet run --project tests/Expedition -c Release
// The trade server is simulated. No game, account or screenshots are required.
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;
using System.Text.Json.Nodes;

var errors = 0;
void Check(string name, bool pass)
{
    Console.WriteLine($"{(pass ? "PASS" : "FAIL")} {name}");
    if (!pass)
        errors++;
}

var book = new PriceBook("Test League");
book.UseCurrencyRate(JsonNode.Parse("""{"core":{"primary":"divine","rates":{"exalted":200,"chaos":20}}}""")!);
book.AddExchange(JsonNode.Parse("""{"core":{"primary":"divine","rates":{"exalted":200}},"items":[{"id":"exalted","name":"Exalted Orb"}],"lines":[{"id":"exalted","primaryValue":0.005}]}""")!, "Currency");
var list = new RemnantWindow(UiMode.KeyboardMouse, new Box(0, 0, 700, 900), 800, 1);
RemnantRow[] rows = [new(1, "Skill Level 20: Voltaic Barrier", 100), new(1, "Support: Runic Infusion", 170), new(1, "Skill: Voltaic Barrier", 240)];
var clock = new TestClock();
var site = new TradeSite();
using var trade = new TradeClient(() => book, handler: site, clock: clock);
var directory = Directory.CreateTempSubdirectory("gem-prices-");
var cache = Path.Combine(directory.FullName, "quotes.json");
var names = new[] { "Rain of Blades", "Wardbound Minions", "Voltaic Barrier", "Hollow Shell", "Explosive Transmutation", "Animus Splinters" };
Check("#18 §1 All six explicit levels are parsed", names.All(n => GemReward.Read("Skill Level 20: " + n) == new GemReward(n, 20)));
Check("#18 §1 Supports accept a level and OCR case differences", GemReward.Read("Support Level 12: Fist of Kalguur") == new GemReward("Fist Of Kalguur", 12));
Check("#18 §1 A bare known name survives a missing OCR prefix", GemReward.Read("Explosive Transmutation") == new GemReward("Explosive Transmutation", null));
Check("#18 §1 Unknown text and broken levels are never sent", new[] { "Skill Level 2O: Rain of Blades", "Skill Level 0: Rain of Blades", "Skill: Private text", "Verisium Pile", "Uncut Skill Gem (Level 20)" }.All(t => GemReward.Read(t) is null));
try
{
    using var prices = new GemPrices(trade, cache, clock: clock, spacing: TimeSpan.Zero);
    var disabled = prices.Read(book, rows, null, false);
    Check("#18 §2 Disabled or diagnostic reads have no lookups", disabled.Values.Count == 0 && site.Searches.Count == 0);
    var opening = prices.Read(book, rows, null, true);
    for (int i = 0; i < 12; i++)
        prices.Read(book, rows, null, true);
    Check("#18 §3 Opening returns pending labels before HTTP completes", Labels.ForRows(rows, list, book, 0, gems: opening.Values).All(l => l.Mark == "…"));
    site.Ready.SetResult();
    await prices.Completion.WaitAsync(TimeSpan.FromSeconds(6));
    var page = prices.Read(book, rows, null, true);
    Check("#18 §3 Completion invalidates the opening labels", opening.Revision != prices.Revision && page.Revision == prices.Revision);
    Check("#18 §4 Repeated frames issue three distinct searches", site.Searches.Count == 3);
    var query = site.Searches[0]["query"]!;
    var filters = query["filters"]!;
    var level = filters["misc_filters"]!["filters"]!["gem_level"]!;
    Check("#18 §2 Trade looks up the exact level and clean gem", level["min"]!.ToString() == "20" && level["max"]!.ToString() == "20"
        && filters["misc_filters"]!["filters"]!["corrupted"]!["option"]!.ToString() == "false"
        && filters["type_filters"]!["filters"]!["quality"]!["max"]!.ToString() == "0" && query["type"]!.ToString() == "Voltaic Barrier");
    Check("#18 §2 No level filter is fabricated", site.Searches.Skip(1).All(q => q["query"]!["filters"]!["misc_filters"]!["filters"]!["gem_level"] is null));
    Check("#18 §2 Searches use the selected league", site.Paths.All(p => p == "/api/trade2/search/poe2/Test%20League"));
    var labels = Labels.ForRows(rows, list, book, 0, gems: page.Values);
    Check("#18 §1 A level 20 skill gets its own offer", labels[0].Text == "8 ex");
    Check("#18 §1 An unlevelled support gets a marked estimate", labels[1].Text == "≈3 ex");
    Check("#18 §1 An unlevelled skill gets a separate estimate", labels[2].Text == "≈1 ex");
    Check("#18 §3 The best price wins and uses the selected unit", labels[0].MostValuable && Labels.ForRows(rows, list, book, 0, unit: "chaos", gems: page.Values)[0].Text == "0.8 chaos");
    Check("#18 §3 The floor hides low offers", Labels.ForRows(rows, list, book, .03m, gems: page.Values).Length == 1);
    var offscreen = RemnantList.Of(rows) with { First = 1, Shown = 2 };
    Check("#18 §3 The best hidden gem has an arrow", Labels.ForRows(rows[1..], list, book, 0, whole: offscreen, gems: page.Values).Any(l => l.Arrow == "▲" && l.Text == "8 ex"));
    Check("#18 §3 A normal reward keeps its existing price", Labels.ForRows([new(2, "Exalted Orb", 100)], list, book, 0, gems: page.Values).Single().Text == "2 ex");
    using var reopened = new GemPrices(trade, cache, clock: clock, spacing: TimeSpan.Zero);
    clock.Advance(TimeSpan.FromMinutes(359));
    var hit = reopened.Read(book, rows, null, true);
    Check("#18 §4 The persisted cache survives reopening", Labels.ForRows(rows, list, book, 0, gems: hit.Values)[0].Text == "8 ex" && site.Searches.Count == 3);
    clock.Advance(TimeSpan.FromMinutes(1));
    reopened.Read(book, rows[..1], null, true);
    await reopened.Completion.WaitAsync(TimeSpan.FromSeconds(6));
    Check("#18 §4 Six hours permits a refresh", site.Searches.Count == 4);
    trade.InPerson = () => true;
    reopened.Read(book, rows[..1], null, true);
    await reopened.Completion.WaitAsync(TimeSpan.FromSeconds(6));
    Check("#18 §4 Seller modes are separate", site.Searches.Count == 5 && site.Searches[^1]["query"]!["status"]!["option"]!.ToString() == "available");
    var other = new PriceBook("Other");
    var newLeague = reopened.Read(other, rows[..1], null, true);
    Check("#18 §4 A different league cannot borrow a quote", newLeague.Values.Values.All(q => q.Price is null));
    await reopened.Completion.WaitAsync(TimeSpan.FromSeconds(6));
    RemnantRow[] missing = [new(1, "Skill Level 19: Voltaic Barrier", 100)];
    site.Status = 0;
    reopened.Read(book, missing, null, true);
    await reopened.Completion.WaitAsync(TimeSpan.FromSeconds(6));
    var empty = reopened.Read(book, missing, null, true);
    Check("#18 §3 An absent offer never falls back to level 20", Labels.ForRows(missing, list, book, 0, gems: empty.Values).Single().Mark == "–");
    site.Status = 429;
    var blocked = rows[1..2];
    reopened.Read(book, blocked, null, true);
    await reopened.Completion.WaitAsync(TimeSpan.FromSeconds(6));
    var count = site.Searches.Count;
    clock.Advance(TimeSpan.FromMinutes(12));
    var pause = reopened.Read(book, blocked, null, true);
    Check("#18 §4 Retry-After wins over the error pause", Labels.ForRows(blocked, list, book, 0, gems: pause.Values).Single().Mark == "⏳" && site.Searches.Count == count);
}
finally
{
    directory.Delete(true);
}
return errors;

// A controllable clock for cache and retry boundaries.
sealed class TestClock : TimeProvider
{
    private DateTimeOffset now = DateTimeOffset.UtcNow;
    public override DateTimeOffset GetUtcNow() => now;
    public void Advance(TimeSpan span) => now += span;
}

// A deterministic trade site with irrelevant offers before the valid one.
sealed class TradeSite : HttpMessageHandler
{
    public TaskCompletionSource Ready { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public List<JsonNode> Searches { get; } = [];
    public List<string> Paths { get; } = [];
    public int Status { get; set; } = 200;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        await Ready.Task.WaitAsync(token);
        var reply = new HttpResponseMessage();
        reply.Headers.Add("X-Rate-Limit-Ip", "100:10:60");
        string body;
        if (request.Method == HttpMethod.Post)
        {
            Paths.Add(request.RequestUri!.AbsolutePath);
            Searches.Add(JsonNode.Parse(await request.Content!.ReadAsStringAsync(token))!);
            if (Status == 429)
            {
                reply.StatusCode = System.Net.HttpStatusCode.TooManyRequests;
                reply.Headers.RetryAfter = new(TimeSpan.FromMinutes(20));
            }
            body = Status == 0 ? """{"total":0,"result":[]}""" : """{"id":"test","total":10,"result":["id"]}""";
        }
        else if (request.RequestUri!.AbsolutePath.EndsWith("/static"))
            body = """{"result":[]}""";
        else
        {
            var query = Searches[^1]["query"]!;
            string name = query["type"]!.ToString();
            bool exact = query["filters"]!["misc_filters"]!["filters"]!["gem_level"] is not null;
            int price = exact ? 8 : name == "Runic Infusion" ? 3 : 1;
            object Offer(string type, int level, decimal amount) => new
            {
                item = new { baseType = type, properties = new[] { new { name = "Level", values = new object[][] { [level + " (Max)", 0] } } } },
                listing = new { price = new { amount, currency = "exalted" } }
            };
            var offers = new List<object> { Offer("Other", 20, .1m), Offer(name, 20, price) };
            if (exact)
                offers.Add(Offer(name, 19, .2m));
            body = System.Text.Json.JsonSerializer.Serialize(new { result = offers });
        }
        reply.Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        return reply;
    }
}
