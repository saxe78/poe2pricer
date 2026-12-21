using System.Text.Json;

namespace Poe2Pricer.Core.Market;

public sealed record GemQuote(Price? Price, string? Mark, bool Approximate);
public sealed record GemPage(int Revision, DateTimeOffset Due, IReadOnlyDictionary<string, GemQuote> Values);

// The overlay only reads snapshots. Each visible gem schedules at most one background
// search. Completed quotes also apply to previously seen rows when the list scrolls.
public sealed class GemPrices : IDisposable
{
    private sealed record Entry(DateTimeOffset At, decimal? Divine, string? Mark, DateTimeOffset Due);

    private readonly TradeClient trade;
    private readonly TimeProvider clock;
    private readonly string file;
    private readonly Action<string> log;
    private readonly Func<bool> enabled;
    private readonly TimeSpan spacing;
    private readonly CancellationTokenSource stop = new();
    private readonly Lock gate = new();
    private readonly HashSet<string> pending = [];
    private readonly Dictionary<string, Entry> cache = [];
    private Task tail = Task.CompletedTask;
    private DateTimeOffset next;
    private int revision;

    public GemPrices(TradeClient trade, string file, Action<string>? log = null, Func<bool>? enabled = null, TimeProvider? clock = null, TimeSpan? spacing = null)
    {
        this.trade = trade;
        this.file = file;
        this.log = log ?? (_ => { });
        this.enabled = enabled ?? (() => true);
        this.clock = clock ?? TimeProvider.System;
        this.spacing = spacing ?? TimeSpan.FromSeconds(4);
        try
        {
            if (File.Exists(file) && JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(file)) is { } saved)
            {
                var now = this.clock.GetUtcNow();
                foreach (var (key, entry) in saved)
                    if (entry is not null && entry.At <= now && now < entry.Due && entry.Due <= entry.At.AddHours(6))
                        cache[key] = entry;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            this.log("Gem prices: cache unreadable, " + e.Message);
        }
    }

    public int Revision => Volatile.Read(ref revision);
    public Task Completion { get { lock (gate) return tail; } }

    public GemPage Read(PriceBook book, RemnantRow[] rows, RemnantList? whole, bool live)
    {
        var values = new Dictionary<string, GemQuote>();
        var due = DateTimeOffset.MaxValue;
        lock (gate)
        {
            if (!live || !enabled() || string.IsNullOrWhiteSpace(book.League) || stop.IsCancellationRequested)
                return new(revision, due, values);

            var now = clock.GetUtcNow();
            bool sellers = trade.InPerson();
            foreach (var row in rows)
                Add(row.Text, true);
            if (whole is not null)
                foreach (var row in whole.Rows)
                    Add(row.Text, false);
            return new(revision, due, values);

            void Add(string text, bool visible)
            {
                if (values.ContainsKey(text) || GemReward.Read(text) is not { } gem)
                    return;
                string key = $"{book.League}|{sellers}|{gem.Name}|{gem.Level}";
                if (cache.TryGetValue(key, out var entry) && now < entry.Due)
                {
                    if (visible && entry.Due < due)
                        due = entry.Due;
                    Price? price = entry.Divine is { } value
                        ? new Price(value, book.ExaltedPerDivine, null, "ExpeditionGem") { ChaosPerDivine = book.ChaosPerDivine }
                        : null;
                    values[text] = new(price, entry.Mark, gem.Level is null);
                    return;
                }
                if (!visible)
                    return;
                values[text] = new(null, "…", false);
                if (!pending.Add(key))
                    return;
                var previous = tail;
                var token = stop.Token;
                tail = Task.Run(() => CollectAsync(previous, key, gem, book.League, sellers, token));
            }
        }
    }

    private async Task CollectAsync(Task previous, string key, GemReward gem, string league, bool sellers, CancellationToken token)
    {
        try
        {
            await previous;
            if (next - clock.GetUtcNow() is { } delay && delay > TimeSpan.Zero)
                await Task.Delay(delay, clock, token);
            if (!enabled() || trade.InPerson() != sellers || token.IsCancellationRequested)
                return;
            var answer = await trade.GemAsync(gem, league, token);
            var now = clock.GetUtcNow();
            next = now + spacing;
            var wait = answer.Asked ? TimeSpan.FromHours(6) : TimeSpan.FromMinutes(10);
            if (answer.RetryIn > wait)
                wait = answer.RetryIn;
            string? mark = answer.Price is not null ? null : answer.Asked ? "–" : "⏳";
            lock (gate)
                cache[key] = new(now, answer.Price?.Divine, mark, now + wait);
            log($"Gem prices: {gem.Name} level {gem.Level?.ToString() ?? "any"} in {league}: {answer.Price?.Divine.ToString() ?? mark}");
            Save(now);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception e) when (TradeClient.IsFault(e) || e is UnauthorizedAccessException or ArgumentException)
        {
            log("Gem prices: " + e.Message);
            var now = clock.GetUtcNow();
            lock (gate)
                cache.TryAdd(key, new(now, null, "⏳", now.AddMinutes(10)));
        }
        finally
        {
            lock (gate)
            {
                pending.Remove(key);
                Interlocked.Increment(ref revision);
            }
        }
    }

    private void Save(DateTimeOffset now)
    {
        Dictionary<string, Entry> saved;
        lock (gate)
        {
            foreach (var key in cache.Where(pair => pair.Value.Due <= now).Select(pair => pair.Key).ToArray())
                cache.Remove(key);
            saved = new(cache);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(saved));
        File.Move(file + ".tmp", file, true);
    }

    public void Dispose()
    {
        stop.Cancel();
        stop.Dispose();
    }
}
