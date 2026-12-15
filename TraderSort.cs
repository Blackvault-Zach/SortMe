using System.Collections;
using System.Numerics;
using System.Reflection;
using HarmonyLib;
using Meitou.Data.Fcs;
using Meitou.Data.Ui;
using Meitou.Modding;

namespace SortMe;

/// <summary>
/// Sorts the trader window's stock into sections with headers, and makes its scroll area as tall as the sections need. The game keeps the stock
/// where its own layout put it; this only moves what is drawn: <c>AddTraderContent</c>'s cells are moved to their new places afterwards (every
/// cell is still named by its item index, so hovering, buying and dragging work as before), and <c>BindTraderGeometry</c>'s scroll canvas is
/// made as tall as the new layout. Both are patched by reflection; a game whose code has changed gets no patch and a line in the log.
/// </summary>
static class TraderSort
{
    /// <summary>
    /// The patched methods.
    /// </summary>
    const string Content = "Meitou.Game.Ui.TradeWindows:AddTraderContent", Geometry = "Meitou.Game.Ui.TradeWindows:BindTraderGeometry";

    /// <summary>
    /// The scroll view's name in the trader layout.
    /// </summary>
    const string ScrollView = "scrollview_backpack_content";

    /// <summary>
    /// What a stock item is, in section order.
    /// </summary>
    enum Kind { Weapon, Crossbow, Ammo, Armour, Limb, Backpack, Research, Blueprint, Production, Food, Medical, Other }

    /// <summary>
    /// The kind of each record, by string id; a record not here is <see cref="Kind.Other"/>.
    /// </summary>
    static readonly Dictionary<string, Kind> s_kinds = [];

    /// <summary>
    /// Where a record sorts inside its kind, before its name and grade: a weapon's class (katanas, sabres, ...), an armour piece's slot (head,
    /// chest, legs, belt, boots, ...), a robotic limb's slot (arms before legs); a record not here sorts last.
    /// </summary>
    static readonly Dictionary<string, int> s_group = [];

    /// <summary>
    /// An armour piece's class as a sort key: heavy (0), medium, light, cloth (3).
    /// </summary>
    static readonly Dictionary<string, int> s_armourClass = [];

    /// <summary>
    /// The armour slots in the order they are shown (<c>AttachSlot</c> numbers): head, chest, legs, belt, boots, gloves, neck, shirt, back.
    /// </summary>
    static readonly int[] s_slotOrder = [3, 5, 6, 14, 9, 10, 11, 8, 1];

    /// <summary>
    /// A computed layout of one stock.
    /// </summary>
    sealed class Plan
    {
        public object Trade = null!;
        public int Stamp;
        public string Query = "";
        public int Columns, OriginalRows, Rows;
        public readonly Dictionary<int, (int X, int Y)> Places = [];
        public readonly List<Head> Headers = [];
        public readonly Dictionary<int, int> Counts = [];
        public int State;
        public readonly List<int> SectionIds = [];
        public bool Strip;
        public float CellPx;
        public int Active = -1, TabRows, BandRows;
        public readonly List<TabSpot> Tabs = [];
    }

    /// <summary>
    /// A header: its row, text, level (0 section, 1 class, 2 model) and section (-1: not a section). A model header with <see cref="Cols"/> above 0 sits
    /// at the left of its items' rows (as many columns wide, <see cref="Rows"/> tall) instead of having a row of its own.
    /// </summary>
    sealed class Head(int row, string text, int level, int section)
    {
        public int Row = row, Level = level, Section = section, Cols, Rows = 1;
        public string Text = text;
    }

    /// <summary>
    /// One tab of the tab strip: its section, its text, the tab row it is on, and its first column and width in stock columns.
    /// </summary>
    internal sealed record TabSpot(int Section, string Title, int Row, int Col, int Span, string Tip);

    /// <summary>
    /// The plan made for the stock last asked about.
    /// </summary>
    static readonly string[] s_research = ["book", "research", "ai core", "science", "engineering"];

    static Plan? s_plan;

    /// <summary>
    /// What a save keeps: the sections' order and which are collapsed. Changed by the section buttons; <see cref="s_state"/> counts the changes.
    /// </summary>
    static readonly object s_lock = new();
    static List<int> s_order = [.. Enumerable.Range(0, SectionCount)];
    static readonly HashSet<int> s_collapsed = [];
    static int s_state;

    /// <summary>
    /// The section whose tab is open (-1: the first one shown).
    /// </summary>
    static int s_active = -1;

    /// <summary>
    /// How many sections there can be.
    /// </summary>
    internal const int SectionCount = 11;

    /// <summary>
    /// The sections' order and collapse state back to the defaults (a new world).
    /// </summary>
    internal static void ResetState()
    {
        lock (s_lock)
        {
            s_order = [.. Enumerable.Range(0, SectionCount)];
            s_collapsed.Clear();
            s_active = -1;
            s_state++;
        }
    }

    /// <summary>
    /// A section's place in the order.
    /// </summary>
    static int OrderIndex(int section)
    {
        lock (s_lock)
        {
            int i = s_order.IndexOf(section);
            return i >= 0 ? i : 100 + section;
        }
    }

    /// <summary>
    /// Opens a section's tab.
    /// </summary>
    internal static void SelectTab(int section)
    {
        lock (s_lock)
        {
            if (s_active == section) return;

            s_active = section;
            s_state++;
        }
    }

    /// <summary>
    /// Moves a section's tab next to another's: after it (<paramref name="after"/>) or before it.
    /// </summary>
    internal static void MoveTab(int section, int target, bool after)
    {
        if (section == target) return;

        lock (s_lock)
        {
            if (!s_order.Remove(section)) return;

            int at = s_order.IndexOf(target);
            if (at < 0)
            {
                s_order.Add(section);
            }
            else
            {
                s_order.Insert(after ? at + 1 : at, section);
            }

            s_state++;
        }
    }

    /// <summary>
    /// Writes the state for the save.
    /// </summary>
    internal static void WriteState(Stream stream)
    {
        using var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        lock (s_lock)
        {
            w.Write(1);
            w.Write(s_order.Count);
            foreach (int i in s_order) w.Write(i);
            w.Write(s_collapsed.Count);
            foreach (int i in s_collapsed) w.Write(i);
        }
    }

    /// <summary>
    /// Reads the state back from a save.
    /// </summary>
    internal static void ReadState(Stream stream)
    {
        using var r = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        if (r.ReadInt32() != 1) return;

        var order = new List<int>();
        for (int n = r.ReadInt32(); n > 0; n--) order.Add(r.ReadInt32());
        for (int i = 0; i < SectionCount; i++)
        {
            if (!order.Contains(i)) order.Add(i);
        }

        lock (s_lock)
        {
            s_order = [.. order.Where(i => i is >= 0 and < SectionCount).Distinct()];
            s_collapsed.Clear();
            for (int n = r.ReadInt32(); n > 0; n--) s_collapsed.Add(r.ReadInt32());
            s_state++;
        }
    }

    /// <summary>
    /// Where the tab strip is on screen this frame, for the tabs the UI puts over it: the stock area, a stock row's height, the visible clip, the
    /// stock's columns, how many stock rows the strip takes, how many rows of tabs it holds, the open section and the tabs.
    /// </summary>
    internal sealed record Overlay(UiRect Area, float CellHeight, UiRect Clip, int Columns, int BandRows, int TabRows, int Active, List<TabSpot> Tabs);

    internal static Overlay? CurrentOverlay { get; private set; }

    /// <summary>
    /// The search box's text: only the stock whose names hold every word of it shows.
    /// </summary>
    public static string Query { get; private set; } = "";

    /// <summary>
    /// Sets the search text (the box's action).
    /// </summary>
    public static void SetQuery(string text) => Query = text ?? "";

    /// <summary>
    /// Whether <paramref name="name"/> holds every word of the search text.
    /// </summary>
    static bool Matches(string query, string name) =>
        query.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => name.Contains(w, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The plan whose canvas height <c>BindTraderGeometry</c> has set this frame (null: none, so the cells keep the game's scale).
    /// </summary>
    static Plan? s_applied;

    /// <summary>
    /// A cell's height over its width (the game's own canvas ratio), and the correction that makes the scroll area exactly as tall as the layout.
    /// </summary>
    static float s_ratio = 1f;

    /// <summary>
    /// A stock column's width in pixels, as the last canvas showed (a guess until the first one); the tabs and model labels are sized by it.
    /// </summary>
    static float s_cellPx = 33f;

    /// <summary>
    /// Members read by reflection, found once.
    /// </summary>
    static FieldInfo? s_player;
    static PropertyInfo? s_stock, s_stockWidth, s_stockHeight;
    static PropertyInfo? s_price, s_index, s_record, s_name, s_level, s_x, s_y, s_w, s_h;

    /// <summary>
    /// The log, and what has been logged already (a failure each frame is reported once).
    /// </summary>
    static ModContext? s_context;

    /// <summary>
    /// The failures reported.
    /// </summary>
    static readonly HashSet<string> s_reported = [];

    /// <summary>
    /// Reports a failure once.
    /// </summary>
    static void Fail(string where, Exception e)
    {
        if (s_reported.Add(where)) s_context?.LogError($"trader sort: {where} failed: {e}");
    }

    /// <summary>
    /// Reads which records are what, and applies the patches.
    /// </summary>
    public static void Apply(ModContext context)
    {
        s_context = context;
        foreach (var (type, kind) in new[]
        {
            (FcsRecordType.Weapon, Kind.Weapon), (FcsRecordType.Crossbow, Kind.Crossbow), (FcsRecordType.Armour, Kind.Armour),
            (FcsRecordType.LimbReplacement, Kind.Limb), (FcsRecordType.Container, Kind.Backpack),
        })
        {
            foreach (var r in context.Data.OfType(type)) s_kinds[r.StringId] = kind;
        }

        foreach (var r in context.Data.OfType(FcsRecordType.Item))
        {
            s_kinds[r.StringId] = r.GetInt("item function") switch
            {
                16 => Kind.Ammo,
                11 => Kind.Blueprint,
                13 => Kind.Research,
                3 or 15 => Kind.Food,
                1 or 2 or 8 or 12 => Kind.Medical,
                0 or 7 or 9 or 10 => Kind.Production,
                _ => Kind.Other,
            };

            if (s_kinds[r.StringId] is not Kind.Ammo && r.Name.Contains("blueprint", StringComparison.OrdinalIgnoreCase)) s_kinds[r.StringId] = Kind.Blueprint;

            // Books, research, AI cores and the like are what the tech tree is paid with, whatever the item function says.
            if (s_kinds[r.StringId] is Kind.Other or Kind.Production && s_research.Any(w => r.Name.Contains(w, StringComparison.OrdinalIgnoreCase)))
                s_kinds[r.StringId] = Kind.Research;

            // A damaged book is junk.
            if (r.Name.Contains("damaged book", StringComparison.OrdinalIgnoreCase)) s_kinds[r.StringId] = Kind.Other;
        }

        foreach (var r in context.Data.OfType(FcsRecordType.Weapon)) s_group[r.StringId] = r.GetInt("skill category");

        foreach (var r in context.Data.OfType(FcsRecordType.Armour))
        {
            int at = Array.IndexOf(s_slotOrder, r.GetInt("slot", 5));
            s_group[r.StringId] = at < 0 ? s_slotOrder.Length : at;
            s_armourClass[r.StringId] = 3 - Math.Clamp(r.GetInt("class"), 0, 3);
        }

        foreach (var r in context.Data.OfType(FcsRecordType.LimbReplacement)) s_group[r.StringId] = Math.Clamp(r.GetInt("slot") - 50, 0, 3);

        try
        {
            var content = AccessTools.Method(Content);
            var geometry = AccessTools.Method(Geometry);
            if (content is null || geometry is null)
            {
                context.LogError("trader sort: the trader window code was not found; no sorting");
                return;
            }

            context.Harmony.Patch(content, postfix: new HarmonyMethod(typeof(TraderSort), nameof(AfterContent)));
            context.Harmony.Patch(geometry, postfix: new HarmonyMethod(typeof(TraderSort), nameof(AfterGeometry)));
            context.Log("trader sort patched in");
        }
        catch (Exception e)
        {
            context.LogError("trader sort not patched: " + e);
        }
    }

    /// <summary>
    /// After <c>BindTraderGeometry(b)</c>: the scroll canvas as tall as the sorted layout.
    /// </summary>
    static void AfterGeometry(object __instance, UiBindings b)
    {
        s_applied = null;
        try
        {
            if (PlanFor(__instance) is not { } plan) return;

            if (Member(b, "Canvas") is not IDictionary canvas || !canvas.Contains(ScrollView) || canvas[ScrollView] is not { } size) return;

            var type = size.GetType();
            var w = type.GetField("Item1")!;
            var h = type.GetField("Item2")!;
            float width = Convert.ToSingle(w.GetValue(size)), original = Convert.ToSingle(h.GetValue(size));
            if (width > 0 && original > 0) s_ratio = original / plan.OriginalRows / (width / plan.Columns);
            if (width > 0 && Math.Abs(width / plan.Columns - s_cellPx) > 0.5f)
            {
                // Now the real column width is known: plan again with it.
                s_cellPx = width / plan.Columns;
                if (PlanFor(__instance) is not { } again) return;

                plan = again;
            }
            float height = original / plan.OriginalRows * plan.Rows;
            canvas[ScrollView] = Activator.CreateInstance(type, Convert.ChangeType(w.GetValue(size), w.FieldType),
                Convert.ChangeType(height, h.FieldType));
            s_applied = plan;
        }
        catch (Exception e)
        {
            Fail("canvas", e);
        }
    }

    /// <summary>
    /// After <c>AddTraderContent(controls)</c>: the stock's cells moved to their sorted places, and a header over each section.
    /// </summary>
    static void AfterContent(object __instance, List<UiControl> controls)
    {
        CurrentOverlay = null;
        try
        {
            if (PlanFor(__instance) is not { } plan)
            {
                if (s_reported.Add("no plan")) s_context?.Log("trader sort: no plan for the cells");
                return;
            }

            string? grid = controls.FirstOrDefault(c => c.Name == "backpack_content")?.Name ?? controls.FirstOrDefault(c => c.Name == "main")?.Name
                ?? controls.Where(c => c.Skin.Contains("InventorySlot", StringComparison.Ordinal))
                    .OrderByDescending(c => c.Bounds.Width * c.Bounds.Height).FirstOrDefault()?.Name;
            int slotAt = controls.FindIndex(c => c.Name == grid);
            if (slotAt < 0)
            {
                if (s_reported.Add("no grid")) s_context?.Log("trader sort: no stock grid among " + controls.Count + " controls");
                return;
            }

            if (s_reported.Add("skins"))
                s_context?.Log("trader sort: skins " + string.Join("; ", controls.Where(c => !c.Name.StartsWith("trade-item", StringComparison.Ordinal) && c.Skin.Length > 0)
                    .Take(40).Select(c => c.Name + "=" + c.Skin)));

            var slot = controls[slotAt];
            var area = slot.Bounds;
            float cellW = area.Width / plan.Columns, oldH = area.Height / plan.OriginalRows;
            float cellH = ReferenceEquals(s_applied, plan) ? cellW * s_ratio : oldH;

            foreach (var item in Items(plan.Trade))
            {
                int index = Read<int>(s_index, item);
                if (!plan.Places.TryGetValue(index, out var to))
                {
                    // Not in the plan: the search left it out.
                    string hidden = "trade-item-" + index;
                    controls.RemoveAll(c => c.Name == hidden || c.Name.StartsWith(hidden + "-", StringComparison.Ordinal));
                    continue;
                }

                int w = Read<int>(s_w, item), h = Read<int>(s_h, item);
                var from = new UiRect(area.X + Read<int>(s_x, item) * cellW, area.Y + Read<int>(s_y, item) * oldH, w * cellW, h * oldH);
                var into = new UiRect(area.X + to.X * cellW, area.Y + to.Y * cellH, w * cellW, h * cellH);
                string name = "trade-item-" + index;
                for (int i = 0; i < controls.Count; i++)
                {
                    var c = controls[i];
                    if (c.Name != name && !c.Name.StartsWith(name + "-", StringComparison.Ordinal)) continue;

                    var r = c.Bounds;
                    controls[i] = c with
                    {
                        Bounds = new(into.X + (r.X - from.X) * into.Width / from.Width, into.Y + (r.Y - from.Y) * into.Height / from.Height,
                            r.Width * into.Width / from.Width, r.Height * into.Height / from.Height),
                    };
                }

                // A stack of identical items shows once, with how many there are at its top right.
                if (plan.Counts.TryGetValue(index, out int count) && count > 1)
                {
                    var badge = new UiRect(into.X + into.Width - 36, into.Y + 3, 32, 19);
                    var badgeFont = new Dictionary<string, string>
                    {
                        ["FontName"] = "Kenshi_StandardFont_Medium",
                        ["TextAlign"] = "Center VCenter",
                        ["TextColour"] = "1 0.9 0.55",
                    };
                    controls.Add(new($"rr-sort-count-{index}", "Widget", badge, "", "", "", true, new Dictionary<string, string>(), new Vector4(0, 0, 0, 0.8f),
                        Pickable: false, Clip: slot.Clip));
                    controls.Add(new($"rr-sort-counttext-{index}", "TextBox", badge, "x" + count.ToString(System.Globalization.CultureInfo.InvariantCulture), "", "", true,
                        badgeFont, Vector4.Zero, TextColour: new Vector4(1f, 0.9f, 0.55f, 1), Pickable: false, TextScale: 1.1f, Clip: slot.Clip));
                }
            }

            if (plan.Strip) CurrentOverlay = new Overlay(area, cellH, slot.Clip ?? area, plan.Columns, plan.BandRows, plan.TabRows, plan.Active, plan.Tabs);
            for (int i = 0; i < plan.Headers.Count; i++)
            {
                var head = plan.Headers[i];
                int row = head.Row, level = head.Level;
                bool inline = head.Cols > 0;
                var bar = inline
                    ? new UiRect(area.X, area.Y + row * cellH, head.Cols * cellW, head.Rows * cellH)
                    : new UiRect(area.X, area.Y + row * cellH, area.Width, cellH);
                var none = new Dictionary<string, string>();
                var cream = new Vector4(1f, 0.97f, 0.88f, 1);

                // Sections and classes are framed capitals like the tabs; a model is small plain lettering on an unframed plate, so the two read as different kinds of heading.
                bool model = inline || level == 2;
                controls.Add(new($"rr-sort-bar-{i}", "Widget", bar, "", "", "", true, none, new Vector4(0.09f, 0.075f, 0.06f, model ? 0.80f : 0.96f), Pickable: false, Clip: slot.Clip));
                if (!model)
                {
                    var rim = new Vector4(0.62f, 0.56f, 0.47f, 1f);
                    const float edge = 2f;
                    controls.Add(new($"rr-sort-rt-{i}", "Widget", new(bar.X, bar.Y, bar.Width, edge), "", "", "", true, none, rim, Pickable: false, Clip: slot.Clip));
                    controls.Add(new($"rr-sort-rb-{i}", "Widget", new(bar.X, bar.Y + bar.Height - edge, bar.Width, edge), "", "", "", true, none, rim, Pickable: false, Clip: slot.Clip));
                    controls.Add(new($"rr-sort-rl-{i}", "Widget", new(bar.X, bar.Y, edge, bar.Height), "", "", "", true, none, rim, Pickable: false, Clip: slot.Clip));
                    controls.Add(new($"rr-sort-rr-{i}", "Widget", new(bar.X + bar.Width - edge, bar.Y, edge, bar.Height), "", "", "", true, none, rim, Pickable: false, Clip: slot.Clip));
                }

                if (inline)
                {
                    // Where a model starts: a tan rule across the whole row and a divider between its name and its items.
                    var rule = new Vector4(0.62f, 0.56f, 0.47f, 0.8f);
                    controls.Add(new($"rr-sort-mrule-{i}", "Widget", new(area.X, bar.Y, area.Width, 2f), "", "", "", true, none, rule, Pickable: false, Clip: slot.Clip));
                    controls.Add(new($"rr-sort-mdiv-{i}", "Widget", new(bar.X + bar.Width - 3f, bar.Y, 3f, bar.Height), "", "", "", true, none, rule, Pickable: false, Clip: slot.Clip));
                }

                var ink = model ? new Vector4(0.92f, 0.88f, 0.78f, 1) : cream;
                var font = new Dictionary<string, string>
                {
                    ["FontName"] = "Kenshi_StandardFont_Medium",
                    ["TextAlign"] = level == 0 ? "Center VCenter" : "Left VCenter",
                    ["TextColour"] = FormattableString.Invariant($"{ink.X} {ink.Y} {ink.Z}"),
                };
                float indent = level == 0 ? 10 : inline ? 8 : level == 1 ? 16 : 30;
                controls.Add(new($"rr-sort-head-{i}", "TextBox", new(bar.X + indent, bar.Y, bar.Width - indent - 6, bar.Height), model ? head.Text : head.Text.ToUpperInvariant(), "", "", true, font,
                    Vector4.Zero, TextColour: ink, Pickable: false, TextScale: level == 0 ? 1.2f : level == 1 ? 1.0f : 0.85f, Clip: slot.Clip));
            }
        }
        catch (Exception e)
        {
            Fail("cells", e);
        }
    }

    /// <summary>
    /// The plan for the trade now on screen (made again when the stock or a setting changed); null: sorting is off or there is no trade.
    /// </summary>
    static Plan? PlanFor(object windows)
    {
        var settings = SortSettings.Current;
        if (s_reported.Add("seen")) s_context?.Log("trader sort: the trader window ran the patch");

        s_player ??= windows.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
            .FirstOrDefault(f => f.Name is "player" or "<player>P" || f.FieldType.Name == "PlayerInterface");
        if (s_player is null && s_reported.Add("no player field")) s_context?.LogError("trader sort: no player field on " + windows.GetType());
        object? player = s_player?.GetValue(windows);
        if (player is null) return null;

        object? session = Member(player, "Session");
        object? snapshot = Member(session, "CurrentSnapshot");
        object? trade = Member(snapshot, "Trade");
        if (trade is null)
        {
            if (s_reported.Add("no trade")) s_context?.Log("trader sort: no trade found on the snapshot");
            return null;
        }

        if (s_plan is { } p && ReferenceEquals(p.Trade, trade) && p.Stamp == settings.Stamp && p.Query == Query && p.State == s_state && Math.Abs(p.CellPx - s_cellPx) < 0.01f) return p;

        s_plan = Build(trade, settings);
        if (s_reported.Add("plan"))
            s_context?.Log($"trader sort: planned {s_plan.Places.Count} items in {s_plan.Headers.Count} sections, {s_plan.Columns} columns, {s_plan.OriginalRows} -> {s_plan.Rows} rows");

        return s_plan;
    }

    /// <summary>
    /// The value of the field or property <paramref name="name"/> of <paramref name="o"/> (any visibility); null when there is none.
    /// </summary>
    static object? Member(object? o, string name)
    {
        if (o is null) return null;

        const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var type = o.GetType();
        return type.GetProperty(name, all)?.GetValue(o) ?? type.GetField(name, all)?.GetValue(o);
    }

    /// <summary>
    /// The stock items of a trade.
    /// </summary>
    static List<object> Items(object trade)
    {
        s_stock ??= trade.GetType().GetProperty("Stock");
        var list = new List<object>();
        if (s_stock?.GetValue(trade) is IEnumerable e)
        {
            foreach (object? o in e)
            {
                if (o is not null) list.Add(o);
            }
        }

        if (list.Count > 0 && s_index is null)
        {
            var t = list[0].GetType();
            s_index = t.GetProperty("Index");
            s_record = t.GetProperty("Record");
            s_name = t.GetProperty("Name");
            s_level = t.GetProperty("Level");
            s_price = t.GetProperty("UnitPrice");
            s_x = t.GetProperty("X");
            s_y = t.GetProperty("Y");
            s_w = t.GetProperty("Width");
            s_h = t.GetProperty("Height");
        }

        return list;
    }

    /// <summary>
    /// A property's value as <typeparamref name="T"/> (default when missing).
    /// </summary>
    static T Read<T>(PropertyInfo? p, object o) => p?.GetValue(o) is { } v ? (T)Convert.ChangeType(v, typeof(T)) : default!;

    /// <summary>
    /// The stock after the grade filters: with "only the highest grade" each model keeps its best (all
    /// copies of it, or one).
    /// </summary>
    static List<object> Filtered(List<object> items, SortSettings settings)
    {
        bool Gear(object item) => s_kinds.GetValueOrDefault(s_record?.GetValue(item) as string ?? "", Kind.Other) is Kind.Weapon or Kind.Crossbow or Kind.Armour or Kind.Limb;
        var kept = items;
        if (!settings.OnlyBest) return kept;

        var best = kept.Where(Gear).GroupBy(i => s_name?.GetValue(i) as string ?? "", StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Max(i => Read<int>(s_level, i)), StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return kept.Where(i =>
        {
            if (!Gear(i)) return true;

            string name = s_name?.GetValue(i) as string ?? "";
            if (Read<int>(s_level, i) != best[name]) return false;

            return settings.ShowAllBest || seen.Add(name);
        }).ToList();
    }

    /// <summary>
    /// Sorts the stock into sections and packs each into rows below its header.
    /// </summary>
    static Plan Build(object trade, SortSettings settings)
    {
        s_stockWidth ??= trade.GetType().GetProperty("StockWidth");
        s_stockHeight ??= trade.GetType().GetProperty("StockHeight");
        var plan = new Plan
        {
            Trade = trade,
            Stamp = settings.Stamp,
            Query = Query,
            State = s_state,
            CellPx = s_cellPx,
            Columns = Math.Max(1, Read<int>(s_stockWidth, trade)),
            OriginalRows = Math.Max(1, Read<int>(s_stockHeight, trade)),
        };

        var items = Filtered(Items(trade), settings);
        var groups = new SortedDictionary<int, List<(object Item, Kind Kind)>>();
        foreach (var item in items)
        {
            string record = s_record?.GetValue(item) as string ?? "";
            if (Query.Length > 0 && !Matches(Query, s_name?.GetValue(item) as string ?? "")) continue;

            var kind = s_kinds.GetValueOrDefault(record, Kind.Other);
            int section = settings.Sort ? Section(kind, settings) : 0;
            if (!groups.TryGetValue(section, out var list)) groups[section] = list = [];

            list.Add((item, kind));
        }

        bool sort = settings.Sort, strip = sort && settings.Tabs && Query.Length == 0;
        var sections = groups.OrderBy(g => OrderIndex(g.Key)).ToList();
        int next = 0;
        plan.Strip = strip && sections.Count > 0;
        if (plan.Strip)
        {
            // The tab strip takes the first rows: each tab is as many stock columns wide as its text needs, and the tabs wrap onto more rows.
            plan.Active = sections.Any(g => g.Key == s_active) ? s_active : sections[0].Key;
            int col = 0, tabRow = 0, first = 0;
            foreach (var (section, list) in sections)
            {
                string title = $"{TabName(section)} {list.Count}";
                int span = Math.Clamp((int)Math.Ceiling((title.Length * 12f + 44f) / s_cellPx), 2, plan.Columns);
                if (col + span > plan.Columns)
                {
                    Justify(plan, first, plan.Tabs.Count);
                    first = plan.Tabs.Count;
                    tabRow++;
                    col = 0;
                }

                plan.Tabs.Add(new TabSpot(section, title, tabRow, col, span, SectionName(section)));
                col += span;
            }

            Justify(plan, first, plan.Tabs.Count);
            plan.TabRows = tabRow + 1;
            plan.BandRows = Math.Max(1, (int)Math.Ceiling(plan.TabRows * 30f / Math.Max(1f, s_cellPx * s_ratio)));
            next = plan.BandRows;
        }

        var rows = new List<bool[]>();
        foreach (var (section, list) in sections)
        {
            plan.SectionIds.Add(section);
            if (plan.Strip && section != plan.Active) continue;

            // Within a section: kinds in order (weapons, then crossbows, then bolts), then by grade, then by name.
            var ordered = (sort
                ? list.OrderBy(e => e.Kind)
                    .ThenBy(e => s_group.GetValueOrDefault(s_record?.GetValue(e.Item) as string ?? "", 999))
                    .ThenBy(e => s_armourClass.GetValueOrDefault(s_record?.GetValue(e.Item) as string ?? "", 0))
                    .ThenBy(e => settings.ByValue ? -Read<long>(s_price, e.Item) : 0L)
                    .ThenBy(e => s_name?.GetValue(e.Item) as string ?? "", StringComparer.OrdinalIgnoreCase)
                : list.OrderBy(e => settings.ByValue ? -Read<long>(s_price, e.Item) : 0L)
                    .ThenBy(e => settings.ByValue ? s_name?.GetValue(e.Item) as string ?? "" : "", StringComparer.OrdinalIgnoreCase))
                .ThenBy(e => (settings.BestFirst ? -1 : 1) * Read<int>(s_level, e.Item))
                .ToList();

            // Identical items (same model and grade) are one cell with a count.
            if (settings.StackDuplicates)
            {
                var first = new Dictionary<(string, int, string), int>();
                var kept = new List<(object Item, Kind Kind)>();
                foreach (var e in ordered)
                {
                    if (e.Kind is Kind.Weapon or Kind.Crossbow or Kind.Armour or Kind.Limb or Kind.Backpack)
                    {
                        var stackKey = ((s_name?.GetValue(e.Item) as string ?? "").ToUpperInvariant(), Read<int>(s_level, e.Item), s_record?.GetValue(e.Item) as string ?? "");
                        if (first.TryGetValue(stackKey, out int at))
                        {
                            plan.Counts[at]++;
                            continue;
                        }

                        first[stackKey] = Read<int>(s_index, e.Item);
                        plan.Counts[first[stackKey]] = 1;
                    }

                    kept.Add(e);
                }

                ordered = kept;
            }

            // A model's name goes at the left of its items' rows when they leave room for it (else it has a row of its own).
            int labelCols = 0;
            if (sort && settings.ModelHeaders && ordered.Count > 0)
            {
                var named = ordered.Where(e => e.Kind is Kind.Weapon or Kind.Crossbow or Kind.Armour).ToList();
                if (named.Count > 0)
                {
                    int longest = named.Max(e => (s_name?.GetValue(e.Item) as string ?? "").Length), widest = named.Max(e => Math.Max(1, Read<int>(s_w, e.Item)));
                    int want = Math.Clamp((int)Math.Ceiling((longest * 11f + 16f) / s_cellPx), 2, 10);
                    if (plan.Columns - want >= widest) labelCols = want;
                }
            }

            // With the tab strip the tab names the section; without it a section header does (sorting on).
            bool head = sort && !plan.Strip;
            if (head) plan.Headers.Add(new Head(next, $"{SectionName(section)} ({list.Count})", 0, section));
            int end = head ? next + 1 : next;

            string? last = null;
            (Kind, int) lastKey = default;
            int groupStart = end, sectionStart = end, minX = 0;
            Head? current = null;
            foreach (var (item, kind) in ordered)
            {
                // A small header for each class (katanas, sabres; head, chest; arms, legs) and each model; every name starts on a fresh row.
                string itemName = s_name?.GetValue(item) as string ?? "";
                var key = (kind, s_group.GetValueOrDefault(s_record?.GetValue(item) as string ?? "", 999));
                bool newClass = last is null || key != lastKey, newModel = newClass || !string.Equals(itemName, last, StringComparison.OrdinalIgnoreCase);
                if (!sort)
                {
                    // Sorting off: the stock flows in grade order with no headers.
                }
                else if (kind is Kind.Limb)
                {
                    // Limbs flow in order under left arm, right arm, left leg, right leg.
                    if (newClass)
                    {
                        if (settings.ClassHeaders && GroupName(kind, key.Item2) is { } limbName) plan.Headers.Add(new Head(end++, limbName, 1, -1));
                        groupStart = end;
                        current = null;
                        minX = 0;
                    }
                }
                else if (newModel)
                {
                    if (newClass && settings.ClassHeaders && GroupName(kind, key.Item2) is { } groupName) plan.Headers.Add(new Head(end++, groupName, 1, -1));
                    current = null;
                    bool modelHead = settings.ModelHeaders && kind is Kind.Weapon or Kind.Crossbow or Kind.Armour;
                    if (modelHead && labelCols > 0)
                    {
                        current = new Head(end, itemName, 2, -1) { Cols = labelCols };
                        plan.Headers.Add(current);
                    }
                    else if (modelHead)
                    {
                        plan.Headers.Add(new Head(end++, itemName, 2, -1));
                    }

                    groupStart = kind is Kind.Production or Kind.Research ? sectionStart : end;
                    minX = current is null ? 0 : labelCols;
                }

                last = itemName;
                lastKey = key;
                int w = Math.Max(1, Read<int>(s_w, item)), h = Math.Max(1, Read<int>(s_h, item));
                var spot = Place(rows, plan.Columns, groupStart, w, h, minX);
                plan.Places[Read<int>(s_index, item)] = spot;
                end = Math.Max(end, spot.Y + h);
                if (current is not null) current.Rows = Math.Max(current.Rows, spot.Y + h - current.Row);
            }

            next = end;
        }

        plan.Rows = Math.Max(next, 1);
        return plan;
    }

    /// <summary>
    /// Stretches the tabs <paramref name="from"/> to <paramref name="to"/> (one row of them) to fill the row's width.
    /// </summary>
    static void Justify(Plan plan, int from, int to)
    {
        int count = to - from;
        if (count <= 0) return;

        int extra = plan.Columns - plan.Tabs.Skip(from).Take(count).Sum(t => t.Span), col = 0;
        for (int i = 0; i < count; i++)
        {
            var t = plan.Tabs[from + i];
            int span = t.Span + extra / count + (i < extra % count ? 1 : 0);
            plan.Tabs[from + i] = t with { Col = col, Span = span };
            col += span;
        }
    }

    /// <summary>
    /// A section's short name for its tab.
    /// </summary>
    static string TabName(int section) => section switch
    {
        1 => "Crossbows", 3 => "Limbs", _ => SectionName(section),
    };

    /// <summary>
    /// Finds the first free place at or below row <paramref name="start"/> for a <paramref name="w"/> by <paramref name="h"/> item, and fills it.
    /// </summary>
    static (int X, int Y) Place(List<bool[]> rows, int columns, int start, int w, int h, int minX = 0)
    {
        w = Math.Min(w, columns);
        if (minX + w > columns) minX = 0;
        for (int y = start; ; y++)
        {
            for (int x = minX; x + w <= columns; x++)
            {
                if (!Free(rows, columns, x, y, w, h)) continue;

                for (int yy = y; yy < y + h; yy++)
                {
                    while (rows.Count <= yy) rows.Add(new bool[columns]);

                    for (int xx = x; xx < x + w; xx++) rows[yy][xx] = true;
                }

                return (x, y);
            }
        }
    }

    /// <summary>
    /// Whether the cells are all free.
    /// </summary>
    static bool Free(List<bool[]> rows, int columns, int x, int y, int w, int h)
    {
        for (int yy = y; yy < y + h; yy++)
        {
            if (yy >= rows.Count) continue;

            for (int xx = x; xx < x + w; xx++)
            {
                if (rows[yy][xx]) return false;
            }
        }

        return true;
    }

    /// <summary>
    /// The section a kind is shown in (sections are in this order).
    /// </summary>
    static int Section(Kind kind, SortSettings s) => kind switch
    {
        Kind.Weapon => 0,
        Kind.Crossbow or Kind.Ammo => s.CrossbowsWithWeapons ? 0 : 1,
        Kind.Armour => 2,
        Kind.Limb => 3,
        Kind.Backpack => s.BackpacksSeparate ? 4 : 10,
        Kind.Research => 5,
        Kind.Blueprint => 6,
        Kind.Production => 7,
        Kind.Food => 8,
        Kind.Medical => 9,
        _ => 10,
    };

    /// <summary>
    /// A class's small header text (null: none for this kind).
    /// </summary>
    static string? GroupName(Kind kind, int group) => kind switch
    {
        Kind.Crossbow => "Crossbows",
        Kind.Ammo => "Ammo",
        Kind.Weapon => group switch
        {
            0 => "Katanas", 1 => "Sabres", 2 => "Blunt", 3 => "Heavy weapons", 4 => "Hackers", 5 => "Unarmed", 6 => "Bows", 7 => "Turrets",
            8 => "Polearms", _ => "Other weapons",
        },
        Kind.Armour => group < s_slotOrder.Length ? s_slotOrder[group] switch
        {
            3 => "Head", 5 => "Chest", 6 => "Legs", 14 => "Belt", 9 => "Boots", 10 => "Gloves", 11 => "Neck", 8 => "Shirts", _ => "Back",
        } : "Other armour",
        Kind.Limb => group switch { 0 => "Left arm", 1 => "Right arm", 2 => "Left leg", _ => "Right leg" },
        _ => null,
    };

    /// <summary>
    /// The name of a section.
    /// </summary>
    static string SectionName(int section) => section switch
    {
        0 => "Weapons", 1 => "Crossbows and bolts", 2 => "Armour", 3 => "Robotic limbs", 4 => "Backpacks", 5 => "Research", 6 => "Blueprints", 7 => "Production", 8 => "Food", 9 => "Medical", _ => "Other",
    };
}
