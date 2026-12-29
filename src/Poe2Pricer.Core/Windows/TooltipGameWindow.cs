using OpenCvSharp;
using Poe2Pricer.Core.Market;
using Poe2Pricer.Core.Tablets;
using Poe2Pricer.Core.Waystones;
using Tune = Poe2Pricer.Core.Tuning.Waystones;

namespace Poe2Pricer.Core;

// The tooltip of a waystone or a tablet, wherever it opens (the map stash tab, the inventory):
// found by the title bar of a magic or rare item, told by its title ("Waystone (Tier 15)",
// "Overseer Tablet"), read by OCR (WaystoneTooltip, TabletTooltip) and priced on the trade
// site (ITradePrices) in the vocabulary of a profile (WaystoneProfile.Choose,
// TabletSettings.For), or as itself without one. The price stands at the right end of the
// title bar.
// The stash window comes before this one in GameWindows.Standard and, while it is open, reads
// the tooltips through this window itself (LookAsync hosted, ITooltipHost): the tooltip of a
// waystone in the inventory beside an open stash tab is content of the stash window, not a
// second window — the engine shows one window at a time, and with the stash open the scan
// never looked for a tooltip (diagnosis 08.11.2026 14:45). The inventory is open whenever the
// stash is (the author, 08.11.2026), so the hosted look does not ask for the panel.
public sealed class TooltipGameWindow(Pipeline pipeline, ITradePrices? prices = null) : IGameWindow
{
    internal Pipeline Pipeline { get; } = pipeline;
    internal ITradePrices? Prices { get; } = prices;

    // Tooltips whose title was read and was neither a waystone's nor a tablet's, by the place
    // and the look of their title row: hovering a ring in the inventory would otherwise cost
    // an OCR at every automatic scan (review 20.10.). A tooltip elsewhere or with another
    // title is new.
    private readonly Dictionary<(int X, int Y, int Width), double> rejected = [];
    private readonly Lock rejecting = new();

    public WindowProfile Profile { get; } = new("Waystone", AutoSwitch.Stash);

    // Only whether a tooltip title bar stands on the frame: whether it is a waystone's or a
    // tablet's takes the OCR, which a look does and a check does not.
    public bool IsThere(GameCapture.Frame frame) => Pipeline.WaystoneTooltips(frame.Image, frame.Popup).Length > 0;

    // When a tooltip without the inventory panel was last said in the log, and how many came
    // since unsaid: at most one line a minute. Running past loot in a map brought a tooltip
    // at a new place every second (log 08.11.2026 15:38: twenty lines in twenty seconds), so
    // one line per place was no limit; the line is kept for the case the panel is not
    // recognised in some window, and one a minute with the count tells that as well.
    private DateTimeOffset noPanelAt = DateTimeOffset.MinValue;
    private int noPanelUnsaid;
    private static readonly TimeSpan NoPanelEvery = TimeSpan.FromMinutes(1);

    // The inventory panel as last looked for, kept PanelKept: the scan looks every half second
    // while a tooltip stands, the search costs tens of milliseconds, and the panel does not
    // come and go within a second.
    private (DateTimeOffset At, InventoryWindow? Panel) panel = (DateTimeOffset.MinValue, null);
    private static readonly TimeSpan PanelKept = TimeSpan.FromSeconds(1);

    internal InventoryWindow? Panel(Mat bgr, LookContext context)
    {
        lock (rejecting)
            if (context.Now - panel.At < PanelKept)
                return panel.Panel;
        var found = Pipeline.Inventory.Locate(bgr);
        lock (rejecting)
            panel = (context.Now, found);
        return found;
    }

    public Task<IOpenWindow?> LookAsync(GameCapture.Frame frame, LookContext context) => LookAsync(frame, context, hosted: false);

    // hosted: looked for by another window that holds the tooltip as its content (the stash);
    // the inventory panel is on screen with it, so it is not looked for, and the tooltip's
    // going does not hide anything.
    internal async Task<IOpenWindow?> LookAsync(GameCapture.Frame frame, LookContext context, bool hosted)
    {
        // Title bars not yet put aside as no waystone's or tablet's (Rejected: a ring in the
        // inventory costs one OCR, then nothing per scan).
        var boxes = Pipeline.WaystoneTooltips(frame.Image, frame.Popup).Where(b => !Rejected(frame.Image, b, frame.Popup)).ToArray();
        if (boxes.Length == 0)
            return null;
        // Only with the inventory panel on screen (inventory, stash, vendor, map device): the
        // tooltip of loot on the ground, which the controller's selection shows while the player
        // passes, is no item to price (OFFEN U23, 08.11.2026). Looked for before the OCR, the
        // cheaper of the two. A diagnosis (Observe) reads on and records the verdict.
        var inventory = hosted ? null : Panel(frame.Image, context);
        if (!hosted && inventory is null && !context.Observe)
        {
            string? line = null;
            lock (rejecting)
            {
                if (context.Now - noPanelAt >= NoPanelEvery)
                {
                    line = $"Tooltip at {boxes[0].X},{boxes[0].Y} without the inventory panel on screen (loot on the ground?): not shown" + (noPanelUnsaid > 0 ? $" ({noPanelUnsaid} more such since the last line, not listed)" : "");
                    noPanelAt = context.Now;
                    noPanelUnsaid = 0;
                }
                else
                    noPanelUnsaid++;
            }
            if (line is not null)
                context.Log(line);
            return null;
        }
        foreach (var box in boxes)
        {
            var reading = await ReadAsync(frame.Image, box, frame.Popup, frame.Language);
            if (reading is null)
                continue;
            context.Log($"{reading.What} tooltip at {box.X},{box.Y}: {reading.Title}, {reading.ModCount} mods" + (reading.Unidentified ? ", unidentified" : "") + (reading.UnreadCount > 0 ? $", {reading.UnreadCount} lines unread" : "") + (hosted ? ", with the stash" : inventory is null ? ", no inventory panel" : ""));
            return new Open(this, box, reading, frame.Popup, null, Look: TitleLook(frame.Image, box, frame.Popup), Inventory: inventory, Hosted: hosted);
        }
        return null;
    }

    // What a tooltip said: one of the two.
    internal sealed record Reading(WaystoneReading? Waystone, TabletReading? Tablet)
    {
        public string What => Waystone is not null ? "Waystone" : "Tablet";
        public string Title => Waystone is not null ? $"{Waystone.Name}, tier {Waystone.Tier}" : $"{Tablet!.Name} ({Tablet.Kind.Name})";
        public int ModCount => Waystone?.Mods.Count ?? Tablet!.Mods.Count;
        public int UnreadCount => Waystone?.Unread.Count ?? Tablet!.Unread.Count;
        public bool Understood => Waystone?.Understood ?? Tablet!.Understood;
        public bool Unidentified => Waystone?.Unidentified ?? Tablet!.Unidentified;

        // The same item as before (name and kind): a later reading adds to this one.
        // The name as the OCR reads it may differ by a letter from one picture to the next (a
        // magic item's whole title line): near enough counts, else every such picture dropped
        // what was read and asked the trade site anew (review before 1.2.0).
        public bool SameItem(Reading other) =>
            Waystone is not null ? other.Waystone is { } w && SameName(w.Name, Waystone.Name) && w.Tier == Waystone.Tier
                : other.Tablet is { } t && SameName(t.Name, Tablet!.Name) && t.Kind == Tablet.Kind;

        private static bool SameName(string a, string b)
        {
            string ka = WaystoneMods.KeyOf(a), kb = WaystoneMods.KeyOf(b);
            return ka == kb || TitleReader.Distance(ka, kb) <= WaystoneMods.Tolerance(Math.Max(ka.Length, kb.Length));
        }

        public bool SameValues(Reading other) => Waystone is not null ? Waystone.SameValues(other.Waystone!) : Tablet!.SameValues(other.Tablet!);

        public Reading Merge(Reading later) => Waystone is not null ? new(Waystone.Merge(later.Waystone!), null) : new(null, Tablet!.Merge(later.Tablet!));
    }

    // The title first (two lines of text, cheap): only a waystone's or a tablet's tooltip is
    // read further. The body is read three times: binarised, because the tooltip is half
    // transparent over the stash and without a threshold the OCR reads the tab list and the
    // map behind it into the lines; plain, because the threshold now and then swallows a
    // number or a word the plain reading keeps; and undimmed (TextPrep), because the stash's
    // tier marks and stack numbers show through the tooltip dimmed, pass the threshold beside a
    // line and garble it, and the plain reading reads them too (the author's diagnoses
    // 21.10.2026). The binarised reading leads, each later one fills the gaps of the ones
    // before (Merge); on its own, the undimmed one loses lines in a few pictures (measured
    // 22.10.2026 on 30: 8 better, 4 worse — as the third, 12 better, none worse).
    // Whether this title bar was read before and found to be no waystone's or tablet's (the
    // same place and the same look of its title row, see ReadAsync).
    private bool Rejected(Mat bgr, Box box, double popup)
    {
        int width = Math.Min(box.Width, Px(Tune.MaxWidth, popup));
        var titleArea = new Rect(box.X, box.Y, width, Px(Tuning.Titles.TwoLines, popup)).Intersect(new Rect(0, 0, bgr.Width, bgr.Height));
        if (titleArea.Width <= 0 || titleArea.Height <= 0)
            return true;
        using var row = new Mat(bgr, titleArea);
        var mean = Cv2.Mean(row);
        double look = mean.Val0 + mean.Val1 * 1000 + mean.Val2 * 1000000;
        lock (rejecting)
            return rejected.TryGetValue((box.X, box.Y, width), out double seen) && seen == look;
    }

    internal async Task<Reading?> ReadAsync(Mat bgr, Box box, double popup, string language = GameLanguage.English)
    {
        int width = Math.Min(box.Width, Px(Tune.MaxWidth, popup));
        var titleArea = new Rect(box.X, box.Y, width, Px(Tuning.Titles.TwoLines, popup)).Intersect(new Rect(0, 0, bgr.Width, bgr.Height));
        if (titleArea.Width <= 0 || titleArea.Height <= 0)
            return null;
        double look;
        using (var row = new Mat(bgr, titleArea))
        {
            var mean = Cv2.Mean(row);
            look = mean.Val0 + mean.Val1 * 1000 + mean.Val2 * 1000000;
        }
        var key = (box.X, box.Y, width);
        lock (rejecting)
            if (rejected.TryGetValue(key, out double seen) && seen == look)
                return null;
        var title = await Pipeline.Titles.ReadLinesAsync(bgr, titleArea, language: language);
        // The title's pieces in reading order, also read together: a magic item's one title line
        // comes in two pieces now and then (WaystoneTooltip.Parse).
        string whole = string.Join(" ", Lines(title));
        bool waystone = title.Any(l => WaystoneTooltip.IsTitle(l.Text)) || WaystoneTooltip.IsTitle(whole),
            tablet = !waystone && (title.Any(l => TabletTooltip.IsTitle(l.Text)) || TabletTooltip.IsTitle(whole));
        if (!waystone && !tablet && language == GameLanguage.Russian)
        {
            title = await Pipeline.Titles.ReadLinesAsync(bgr, titleArea, prep: TextPrep.Undimmed, language: language);
            whole = string.Join(" ", Lines(title));
            waystone = title.Any(l => WaystoneTooltip.IsTitle(l.Text)) || WaystoneTooltip.IsTitle(whole);
            tablet = !waystone && (title.Any(l => TabletTooltip.IsTitle(l.Text)) || TabletTooltip.IsTitle(whole));
        }
        if (!waystone && !tablet)
        {
            lock (rejecting)
            {
                if (rejected.Count >= Tune.RejectedKept)
                    rejected.Clear();
                rejected[key] = look;
            }
            return null;
        }
        var body = new Rect(box.X, box.Y, width, Px(Tune.BodyHeight, popup));
        var readings = new List<OcrLine[]>();
        foreach (var prep in new[] { TextPrep.Binarised, TextPrep.Plain, TextPrep.Undimmed })
            readings.Add(await Pipeline.Titles.ReadLinesAsync(bgr, body, prep: prep, language: language));
        var texts = readings.Select(Lines).ToArray();
        if (waystone)
        {
            WaystoneReading? reading = null;
            foreach (var parsed in texts.Select(WaystoneTooltip.Parse))
                if (parsed is not null)
                    reading = reading is null ? parsed : parsed.Tier == reading.Tier ? reading.Merge(parsed) : reading;
            if (reading is null)
                return null;
            if (reading.Mods.Any(m => m.Mod.HasValue && m.Value is null))
            {
                var mods = reading.Mods.ToList();
                for (int i = 0; i < mods.Count; i++)
                    if (mods[i].Mod.HasValue && mods[i].Value is null && GlyphValue(bgr, popup, readings, mods[i].Mod.Text, (language == GameLanguage.Russian ? mods[i].Mod.Ru : mods[i].Mod.De), mods[i].Mod.Max, line => WaystoneMods.Match(line) is { } f && f.Mod.Text == mods[i].Mod.Text) is { } filled)
                        mods[i] = mods[i] with { Value = filled.Value, Line = mods[i].Line + " [" + filled.Glyphs + "]" };
                reading = reading with { Mods = mods };
            }
            return new(reading, null);
        }
        else
        {
            TabletReading? reading = null;
            foreach (var parsed in texts.Select(TabletTooltip.Parse))
                if (parsed is not null)
                    reading = reading is null ? parsed : parsed.Kind == reading.Kind ? reading.Merge(parsed) : reading;
            if (reading is null)
                return null;
            if (reading.Mods.Any(m => m.Mod.HasValue && m.Value is null))
            {
                var mods = reading.Mods.ToList();
                for (int i = 0; i < mods.Count; i++)
                    if (mods[i].Mod.HasValue && mods[i].Value is null && GlyphValue(bgr, popup, readings, mods[i].Mod.Text, (language == GameLanguage.Russian ? mods[i].Mod.Ru : mods[i].Mod.De), mods[i].Mod.Max, line => TabletMods.Match(line, reading.Kind) is { } f && f.Mod.Text == mods[i].Mod.Text) is { } filled)
                        mods[i] = mods[i] with { Value = filled.Value, Line = mods[i].Line + " [" + filled.Glyphs + "]" };
                reading = reading with { Mods = mods };
            }
            return new(null, reading);
        }
    }

    // The value of a mod whose line the OCR read without its number, from the game's glyphs
    // in the gap the number must lie in (NumberGlyphs): the first line of any reading that
    // names the mod gives the word boxes; the mod's text in the line's language says where
    // the number stands. A value the glyphs cannot vouch for (shape, roll, size) stays unread.
    private (int Value, string Glyphs)? GlyphValue(Mat bgr, double popup, IEnumerable<OcrLine[]> readings, string text, string? de, int? max, Func<string, bool> names)
    {
        var line = readings.SelectMany(r => r).FirstOrDefault(l => names(l.Text));
        if (line is null)
            return null;
        string key = WaystoneMods.KeyOf(line.Text);
        string template = de is not null && TitleReader.Distance(key, WaystoneMods.KeyOf(de)) < TitleReader.Distance(key, WaystoneMods.KeyOf(text)) ? de : text;
        if (NumberGlyphs.Gap(template, line.Words, popup, bgr.Width, bgr.Height) is not { } gap || Pipeline.Glyphs.Read(bgr, gap, popup) is not { } glyphs)
            return null;
        int? value = WaystoneMods.ValueOf(glyphs);
        if (value is { } v && text.Contains("-#"))
            value = Math.Abs(v);
        return WaystoneMods.Plausible(value, max, glyphs) is { } plausible ? (plausible, glyphs) : null;
    }

    // Top to bottom; pieces of one row (the OCR splits a line now and then) left to right.
    private static string[] Lines(OcrLine[] lines) => lines.OrderBy(l => l.CenterY).ThenBy(l => l.Left).Select(l => l.Text).ToArray();

    private static int Px(double reference, double popup) => (int)Math.Round(reference * popup);

    // The title row of a tooltip (the bar with name and "Waystone (Tier n)") as a small
    // grey picture, zero mean and unit norm: what a glance compares with.
    internal static Rect TitleArea(Box box, double popup, int width, int height) =>
        new Rect(box.X, box.Y, Math.Min(box.Width, Px(Tune.MaxWidth, popup)), Px(Tuning.Titles.TwoLines, popup)).Intersect(new Rect(0, 0, width, height));

    internal static float[] TitleLook(Mat bgr, Box box, double popup)
    {
        var area = TitleArea(box, popup, bgr.Width, bgr.Height);
        if (area.Width < Tune.GlanceShrink || area.Height < Tune.GlanceShrink)
            return [];
        using var crop = new Mat(bgr, area);
        using var gray = new Mat();
        Cv2.CvtColor(crop, gray, ColorConversionCodes.BGR2GRAY);
        using var small = new Mat();
        Cv2.Resize(gray, small, new Size(area.Width / Tune.GlanceShrink, area.Height / Tune.GlanceShrink), 0, 0, InterpolationFlags.Area);
        small.GetArray(out byte[] bytes);
        var values = bytes.Select(b => (float)b).ToArray();
        float mean = values.Average();
        double norm = 0;
        for (int i = 0; i < values.Length; i++)
        {
            values[i] -= mean;
            norm += values[i] * values[i];
        }
        float n = (float)Math.Sqrt(norm) + 1e-6f;
        for (int i = 0; i < values.Length; i++)
            values[i] /= n;
        return values;
    }

    internal static double Same(float[] a, float[] b)
    {
        if (a.Length == 0 || a.Length != b.Length)
            return 0;
        double dot = 0;
        for (int i = 0; i < a.Length; i++)
            dot += a[i] * b[i];
        return dot;
    }

    // The price asked for in the background: the trade site may take seconds, and a label
    // must not hold the control that long (hotkey, follow and scan wait for it; review
    // 20.10.). The glance picks the answer up and has the window labelled anew.
    internal sealed class PriceFetch
    {
        public readonly CancellationTokenSource Cancel = new();
        public Task<TradeAnswer> Task = System.Threading.Tasks.Task.FromResult(TradeAnswer.NoListing);
        public bool Taken;
    }

    // Glances in a row that did not find the title bar; shared by the window's instances.
    private sealed class Misses
    {
        public int Count;
    }

    // Priced: the trade site was asked for this reading (with or without an answer); asked
    // again when the reading's values change, or AskAgainAfter without an answer.
    // The exact-price key on a shown tooltip: asked anew, as the item is (Exact), until another
    // item's tooltip comes. null: the window is not a tooltip's.
    // A window that holds a tooltip as its content (the stash): the key reaches the tooltip.
    public static IOpenWindow? Exact(IOpenWindow open)
    {
        if (open is ITooltipHost host)
            return host.Tooltip is Open held ? host.WithTooltip(Exact(held)) : null;
        if (open is not Open shown)
            return null;
        shown.Fetch?.Cancel.Cancel();
        return shown with { Exact = true, Answer = null, Fetch = null, Priced = false };
    }

    private static Open Exact(Open shown)
    {
        shown.Fetch?.Cancel.Cancel();
        return shown with { Exact = true, Answer = null, Fetch = null, Priced = false };
    }

    // Answer: what the trade site said for this reading (null: not yet). Hosted: held by
    // another window (LookAsync hosted).
    internal sealed record Open(TooltipGameWindow Kind, Box Tooltip, Reading Reading, double Popup, TradeAnswer? Answer, PriceFetch? Fetch = null, bool Priced = false, DateTimeOffset AskedAt = default, float[]? Look = null, bool Exact = false, InventoryWindow? Inventory = null, bool Hosted = false) : IOpenWindow
    {
        // The window that held this tooltip closes: the question to the trade site goes with it.
        internal void Drop() => Fetch?.Cancel.Cancel();

        private readonly Misses misses = new();

        // Glances in a row that did not find the title row (the host logs the first Gone only:
        // its glance may be dropped while a follow runs, and the next one says Gone again).
        internal int Misses => misses.Count;

        public IGameWindow Window => Kind;

        private TradePrice? Price => Answer?.Price;

        // The title row: the glance asks only whether it still looks as it did (a tooltip of
        // another item, or none, looks different).
        public Box? GlanceArea
        {
            get
            {
                var area = TitleArea(Tooltip, Popup, int.MaxValue, int.MaxValue);
                return new(area.X, area.Y, area.Width, area.Height);
            }
        }

        public Glance Glance(Mat frame, PriceBook? ready, LookContext context)
        {
            double same = Look is null ? 1 : Same(Look, TitleLook(frame, Tooltip, Popup));
            if (same < Tune.GlanceMatch)
            {
                if (++misses.Count < Tune.GoneAfterMisses)
                    return Core.Glance.Unchanged;
                Fetch?.Cancel.Cancel();
                return new Glance.Gone($"{Reading.What.ToLowerInvariant()} tooltip gone ({misses.Count} glances, title row {same:0.00})");
            }
            misses.Count = 0;
            if (Fetch is { Taken: false } fetch && Answered(fetch))
            {
                fetch.Taken = true;
                return new Glance.Relabel(this with { Answer = fetch.Task.Result, Fetch = null, Priced = true, AskedAt = DateTimeOffset.UtcNow });
            }
            return Core.Glance.Unchanged;
        }

        // Read again: a number the OCR lost in one picture it may find in the next; what was
        // read before is kept where the new reading has nothing. A price belongs to the values
        // it was asked with: when they change, it goes and is asked anew.
        public async Task<IOpenWindow?> FollowAsync(GameCapture.Frame frame, LookContext context)
        {
            var boxes = Kind.Pipeline.WaystoneTooltips(frame.Image, frame.Popup);
            var box = boxes.FirstOrDefault(b => Math.Abs(b.X - Tooltip.X) <= Tune.GlanceSlack && Math.Abs(b.Y - Tooltip.Y) <= Tune.GlanceSlack);
            string hidden = Hosted ? "" : "hidden: ";
            if (box is null)
            {
                Fetch?.Cancel.Cancel();
                context.Log($"{hidden}{Reading.What.ToLowerInvariant()} tooltip gone");
                return null;
            }
            var reading = await Kind.ReadAsync(frame.Image, box, frame.Popup, frame.Language);
            if (reading is null)
            {
                Fetch?.Cancel.Cancel();
                context.Log($"{hidden}{Reading.What.ToLowerInvariant()} tooltip no longer read");
                return null;
            }
            bool same = Reading.SameItem(reading);
            // Another item at the same place: the inventory panel is asked for as at the first
            // look — the loot tooltip can take the place of an item's tooltip just closed
            // (review 08.11.2026). Not when hosted: the panel is open with the host.
            if (!same && !Hosted && Kind.Panel(frame.Image, context) is null && !context.Observe)
            {
                Fetch?.Cancel.Cancel();
                context.Log($"hidden: another {reading.What.ToLowerInvariant()} tooltip at the place, without the inventory panel on screen");
                return null;
            }
            var merged = same ? Reading.Merge(reading) : reading;
            bool sameValues = same && merged.SameValues(Reading);
            if (!sameValues)
                Fetch?.Cancel.Cancel();
            return this with { Tooltip = box, Reading = merged, Popup = frame.Popup, Answer = sameValues ? Answer : null, Fetch = sameValues ? Fetch : null, Priced = sameValues && Priced, Look = TitleLook(frame.Image, box, frame.Popup), Exact = same && Exact };
        }

        // A question finished and not cancelled: its answer stands. (A cancelled one returns
        // "no listing", which is no answer: the item was left or its values changed.)
        private static bool Answered(PriceFetch fetch) => fetch.Task.IsCompleted && !fetch.Cancel.IsCancellationRequested;

        public async Task<Picture> LabelAsync(GameCapture.Frame frame, Task<PriceBook> prices, LookContext context)
        {
            // An answer that is in is taken here too, not only by the glance: the engine drops a
            // glance whose window a follow replaced meanwhile, and the glance has marked the
            // answer taken by then; "…" stood for good (review before 1.2.0).
            if (Fetch is { } done && Answered(done))
                return await (this with { Answer = done.Task.Result, Fetch = null, Priced = true, AskedAt = DateTimeOffset.UtcNow }).LabelAsync(frame, prices, context);
            var book = await prices;
            // The profile the question is asked in: waystone, of the saved profiles the one the
            // item has most in common with (WaystoneProfile.Choose); tablet, the kind's profile.
            // None: the item itself. Matches: whether the item meets every condition of it.
            string profileName;
            bool matches;
            // Asked by itself with the live switch (Settings.LiveTradePrice); the exact-price key
            // asks even while it is off: the user asked for this one item (21.10.2026).
            // Nothing of the tooltip understood (a client language the program does not read):
            // no question, it would price any item of the tier or kind. Unidentified: no
            // question either, the base's price is not the item's.

            // Do not require UnreadCount == 0 or non-null mod values here: Windows OCR on the Russian
            // client can pick up stray Alt-tier lines or drop a percentage number while TradeQuery
            // already handles missing values (falling back to the profile minimum or an unbounded stat filter).
            // FollowAsync will still merge any delayed mod lines or numbers on subsequent frames.
            bool completeRussian = frame.Language != GameLanguage.Russian
                || Reading.Waystone is { Ended: true }
                || Reading.Tablet is { Ended: true, Uses: not null };
            bool tooltipPrice = (context.Settings.LiveTradePrice || Exact) && Reading.Understood && !Reading.Unidentified && completeRussian;
            int tolerance;
            Func<ITradePrices, string, CancellationToken, Task<TradeAnswer>> ask;
            if (Reading.Waystone is { } waystone)
            {
                var settings = context.Settings.Waystones;
                var profile = Exact ? null : WaystoneProfile.Choose(settings, waystone);
                (profileName, tolerance, matches) = (profile?.Name ?? "", settings.Tolerance, profile?.Matches(waystone, settings.Tolerance) ?? true);
                ask = (source, league, token) => source.ForAsync(waystone, profile, tolerance, league, token);
            }
            else
            {
                var tablet = Reading.Tablet!;
                var settings = context.Settings.Tablets;
                var profile = Exact ? null : settings.For(tablet.Kind);
                (profileName, tolerance, matches) = (profile?.Kind ?? "", settings.Tolerance, profile?.Matches(tablet, settings.Tolerance) ?? true);
                ask = (source, league, token) => source.ForAsync(tablet, profile, tolerance, league, token);
            }
            string asIn = profileName.Length > 0 ? profileName : Texts.Get("TooltipExact");
            var fetch = Fetch;
            var now = DateTimeOffset.UtcNow;
            // No listing: asked again after AskAgainAfter; not asked (the site's limit, its
            // refusal, no rates yet): once the site is free again, at the soonest TradeRetry.
            bool askAgain = Priced && Price is null && Answer is { } said
                && now - AskedAt > (said.Asked ? Tune.AskAgainAfter : Max(said.RetryIn, Tune.TradeRetry));
            if (Price is null && (!Priced || askAgain) && fetch is null && tooltipPrice && Kind.Prices is { } source && !context.Observe)
            {
                string what = Reading.What;
                context.Log(askAgain ? $"{what} price: asking again" : $"{what} price: asking for {Reading.Title}{(Reading.Waystone is { } w ? ", " + Summary(w) : "")}, as {asIn}");
                var started = new PriceFetch();
                var log = context.Log;
                string league = book.League;
                var question = ask;
                started.Task = Task.Run(async () =>
                {
                    try
                    {
                        var answer = await question(source, league, started.Cancel.Token);
                        log(answer.Price is { } price ? $"{what} price: {price.Divine:0.###} div from {price.Listings} listings ({price.Query})"
                            : answer.Asked ? $"{what} price: none" : $"{what} price: not asked ({answer.Why}, again in {answer.RetryIn.TotalSeconds:0} s)");
                        return answer;
                    }
                    catch (OperationCanceledException)
                    {
                        log($"{what} price: asking cancelled");
                        return TradeAnswer.NoListing;
                    }
                    catch (Exception e) when (TradeClient.IsFault(e))
                    {
                        // The network or the site failed: tried again like a refusal.
                        log($"{what} price: " + e.Message);
                        return new TradeAnswer(null, NotAsked.Refused, Tune.TradeRetry);
                    }
                });
                fetch = started;
            }
            var labels = new List<Label>();
            if (Price is { } priced && completeRussian)
            {
                var quote = new Price(priced.Divine, book.ExaltedPerDivine, priced.Listings, Reading.What) { ChaosPerDivine = book.ChaosPerDivine };
                string unit = context.Settings.PriceUnit;
                labels.Add(new(TitleBar(), quote.TextIn(unit), null, quote.UnitIn(unit), Labels.TierOf(quote.Divine), false, Row: true, AlignRight: true));
            }
            else if (tooltipPrice)
            {
                // No price yet at the title bar, a grey mark where it will stand: asking "…",
                // no listing "–", the site busy "⏳" (21.10.2026: in the game the three
                // looked alike, nothing at all).
                string mark = fetch is not null ? "…" : Answer is { Asked: false } ? "⏳" : Priced ? "–" : "…";
                labels.Add(new(TitleBar(), null, mark, "ex", Tier.Low, false, Row: true, AlignRight: true));
            }
            string priceText = Price is not null && completeRussian ? labels[0].Text!
                : !Reading.Understood || !completeRussian ? Texts.Get("TooltipNotRead")
                : Reading.Unidentified ? Texts.Get("TooltipUnidentified")
                : !tooltipPrice ? Texts.Get("WaystonePriceOff")
                : fetch is not null ? Texts.Get("WaystonePriceAsking")
                : Answer is { Asked: false } busy ? busy.Reason()
                : Texts.Get("WaystoneNoPrice");
            return new Picture(
                this with { Fetch = fetch, AskedAt = fetch is not null && fetch != Fetch ? now : AskedAt, Priced = Priced && !(fetch is not null && fetch != Fetch) },
                labels.ToArray(),
                null,
                Reading.Waystone is { } ws ? Texts.Get("WaystoneStatus", ws.Tier, priceText) : Texts.Get("TabletStatus", Reading.Tablet!.Kind.Name, priceText),
                $"{Reading.Title}, {Reading.ModCount} mods, as {asIn}{(matches ? "" : " (not every condition)")}, {priceText}",
                Reading.Waystone is { } wr
                    ? new { Window = "waystone", Tooltip, Reading = wr, Profile = profileName, Matches = matches, Price, NotAsked = Answer?.Why, Inventory, Labels = labels }
                    : new { Window = "tablet", Tooltip, Reading = Reading.Tablet, Profile = profileName, Matches = matches, Price, NotAsked = Answer?.Why, Inventory, Labels = labels }
            );
        }

        private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;

        // The right end of the title bar, where the price stands.
        private Box TitleBar() => new(Tooltip.X, Tooltip.Y, Math.Min(Tooltip.Width, Px(Tune.MaxWidth, Popup)) - Px(Tune.PriceInset, Popup), Px(Tuning.Titles.TwoLines, Popup));

        private static string Summary(WaystoneReading r) =>
            string.Join(", ", new[] { ("IIR", r.ItemRarity), ("pack", r.PackSize), ("rarity", r.MonsterRarity), ("eff", r.Effectiveness), ("drop", r.DropChance) }
                .Where(p => p.Item2 is { } v && v > 0).Select(p => $"{p.Item1} {p.Item2}"));
    }
}

// A window that holds a waystone's or tablet's tooltip as part of its content (the stash
// with the inventory beside it): the exact-price key reaches the tooltip through it.
internal interface ITooltipHost
{
    IOpenWindow? Tooltip { get; }
    IOpenWindow WithTooltip(IOpenWindow tooltip);
}
