using System.Globalization;
using System.Numerics;
using Meitou.Data.Ui;
using Meitou.Game.Ui;
using Meitou.Modding;

namespace SortMe;

/// <summary>
/// The controls the mod adds to the trader window: the search box (only the stock whose names hold every word typed shows), a CONFIG button that
/// opens a small window with the options, and the tab strip (a tab per section: click to open it, drag to put it somewhere else).
/// </summary>
/// <remarks>
/// The game draws a button node in its own forged look and text on a dark panel in dark ink, so the controls here are panels with a fill, an
/// action and drawn glyphs, with dark text on light fills.
/// </remarks>
public sealed class SearchUi(ModContext context) : IUiExtension
{
    /// <summary>
    /// Whether the config window is open, and whether the first box was logged.
    /// </summary>
    bool _open, _logged;

    /// <summary>
    /// Whether the interface is drawn in the Meitou look (the options' rows take the Meitou toggle look) or the Faithful one, as of the last frame.
    /// </summary>
    bool _meitou;

    /// <summary>
    /// Registered styles.
    /// </summary>
    string _faceRim = "", _faceFill = "", _frame = "", _fill = "", _field = "", _ink = "", _hint = "", _bar = "", _title = "", _button = "", _on = "", _off = "", _dead = "", _wash = "", _rim = "", _count = "", _countFrame = "", _rowRaised = "", _rowLit = "", _ver = "", _no = "", _rowOnHover = "", _rowLitHover = "", _rowDeadHover = "", _hiOn = "", _hiOff = "", _dotDark = "", _rowDead = "", _noBox = "", _noBar = "",
        _left = "", _right = "", _rowOn = "", _rowOff = "", _drop = "", _bead = "", _dotRim = "", _dotRimDead = "", _dotOn = "";

    /// <summary>
    /// The tab being dragged (-1: none), the tab it would go next to (-1: none) and on which side, whether the pointer has moved far enough to be
    /// a drag, where the pointer is (screen space), what to add to an event's position to get that, the pointer at the press, and when the last
    /// event came.
    /// </summary>
    int _drag = -1, _target = -1, _seen, _hover = -1;
    bool _after, _moved;
    Vector2 _pointer, _grab, _origin;
    long _last;

    /// <summary>
    /// The version shown in the trader window (keep it the same as meitou.json).
    /// </summary>
    const string Version = "0.0.3";

    /// <inheritdoc />
    public string Id => "sortme";

    /// <summary>
    /// The options the config window toggles: label, read, write.
    /// </summary>
    static readonly (string Label, Func<SortSettings, bool> Get, Action<SortSettings, bool> Set, Func<SortSettings, bool> Active)[] s_options =
    [
        ("Enable sort", s => s.Sort, (s, v) => s.Sort = v, _ => true),
        ("Enable tabs", s => s.Tabs, (s, v) => s.Tabs = v, s => s.Sort),
        ("Sort by value", s => s.ByValue, (s, v) => s.ByValue = v, _ => true),
        ("Best grade first", s => s.BestFirst, (s, v) => s.BestFirst = v, _ => true),
        ("Crossbows with weapons", s => s.CrossbowsWithWeapons, (s, v) => s.CrossbowsWithWeapons = v, s => s.Sort),
        ("Backpacks separate", s => s.BackpacksSeparate, (s, v) => s.BackpacksSeparate = v, s => s.Sort),
        ("Stack duplicates", s => s.StackDuplicates, (s, v) => s.StackDuplicates = v, _ => true),
        ("Only show highest grade", s => s.OnlyBest, (s, v) => s.OnlyBest = v, _ => true),
        ("If several highest, show all", s => s.ShowAllBest, (s, v) => s.ShowAllBest = v, s => s.OnlyBest),
    ];

    /// <summary>
    /// The headers shown, as the class and model settings together: 0 none, 1 class, 2 model, 3 both.
    /// </summary>
    static readonly string[] s_levels = ["None", "Class", "Model", "Both"];

    /// <summary>
    /// The option an unavailable option needs.
    /// </summary>
    static string Needs(int option) => option == s_options.Length - 1 ? s_options[option - 1].Label : s_options[0].Label;

    static int Levels(SortSettings s) => (s.ClassHeaders ? 1 : 0) | (s.ModelHeaders ? 2 : 0);

    /// <inheritdoc />
    public void Register(UiRegistration registration)
    {
        _faceRim = registration.RegisterStyle("cfg-face-rim", new UiStyle { Background = new Vector4(0.30f, 0.25f, 0.20f, 1f) });
        _faceFill = registration.RegisterStyle("cfg-face-fill", new UiStyle { Background = new Vector4(0.135f, 0.11f, 0.09f, 1f) });
        _frame = registration.RegisterStyle("cfg-frame", new UiStyle { Background = new Vector4(0.27f, 0.215f, 0.165f, 1) });
        _fill = registration.RegisterStyle("cfg-fill", new UiStyle { Background = new Vector4(0.085f, 0.07f, 0.06f, 0.98f) });
        _field = registration.RegisterStyle("cfg-field", new UiStyle { Background = new Vector4(0.12f, 0.10f, 0.085f, 1) });
        _ink = registration.RegisterStyle("search-ink", new UiStyle { Text = new Vector4(0.93f, 0.90f, 0.84f, 1), TextScale = 1.1f });
        _hint = registration.RegisterStyle("search-hint", new UiStyle { Text = new Vector4(0.70f, 0.67f, 0.62f, 0.9f), TextScale = 1.1f });
        _bar = registration.RegisterStyle("cfg-bar", new UiStyle { Background = new Vector4(0.62f, 0.56f, 0.47f, 1) });
        _title = registration.RegisterStyle("cfg-title", new UiStyle { TextScale = 1.2f, TextAlign = "Center VCenter" });
        _button = registration.RegisterStyle("cfg-button", new UiStyle { Text = new Vector4(0.90f, 0.87f, 0.80f, 1f), TextAlign = "Center VCenter", TextScale = 1f });
        _on = registration.RegisterStyle("cfg-on", new UiStyle { Background = new Vector4(0.82f, 0.70f, 0.40f, 1) });
        _off = registration.RegisterStyle("cfg-off", new UiStyle { Background = new Vector4(0.45f, 0.40f, 0.33f, 1) });
        _dead = registration.RegisterStyle("cfg-dead", new UiStyle { Background = new Vector4(0.24f, 0.215f, 0.185f, 1) });
        _wash = registration.RegisterStyle("cfg-wash", new UiStyle { Background = new Vector4(1f, 1f, 1f, 0.14f) });
        _rim = registration.RegisterStyle("cfg-rim", new UiStyle { Background = new Vector4(0.62f, 0.56f, 0.47f, 1f) });
        _rowOn = registration.RegisterStyle("cfg-row-on", new UiStyle { Background = new Vector4(0.29f, 0.235f, 0.18f, 1f) });
        _count = registration.RegisterStyle("cfg-count", new UiStyle { TextAlign = "Center VCenter", TextScale = 1f });
        _countFrame = registration.RegisterStyle("cfg-count-frame", new UiStyle { Background = new Vector4(0.06f, 0.045f, 0.03f, 1f) });
        _rowRaised = registration.RegisterStyle("cfg-row-raised", new UiStyle { Background = new Vector4(0.62f, 0.56f, 0.47f, 1f) });
        _rowLit = registration.RegisterStyle("cfg-row-lit", new UiStyle { Background = new Vector4(0.47f, 0.38f, 0.27f, 1f) });
        _rowOnHover = registration.RegisterStyle("cfg-row-on-hover", new UiStyle { Background = new Vector4(0.29f, 0.235f, 0.18f, 1f), Hover = new Vector4(0.38f, 0.31f, 0.23f, 1f) });
        _rowLitHover = registration.RegisterStyle("cfg-row-lit-hover", new UiStyle { Background = new Vector4(0.47f, 0.38f, 0.27f, 1f), Hover = new Vector4(0.56f, 0.46f, 0.33f, 1f) });
        _rowDeadHover = registration.RegisterStyle("cfg-row-dead-hover", new UiStyle { Background = new Vector4(0.24f, 0.08f, 0.07f, 1f), Hover = new Vector4(0.30f, 0.10f, 0.09f, 1f) });
        _hiOff = registration.RegisterStyle("cfg-hi-off", new UiStyle { Background = new Vector4(0.45f, 0.38f, 0.29f, 1f) });
        _hiOn = registration.RegisterStyle("cfg-hi-on", new UiStyle { Background = new Vector4(0.70f, 0.62f, 0.48f, 1f) });
        _no = registration.RegisterStyle("cfg-no", new UiStyle { TextAlign = "Center VCenter", TextScale = 4f });
        _ver = registration.RegisterStyle("cfg-version", new UiStyle { Text = new Vector4(0.93f, 0.90f, 0.84f, 1f), TextAlign = "Center VCenter", TextScale = 1.1f });
        _dotDark = registration.RegisterStyle("cfg-dot-dark", new UiStyle { Background = new Vector4(0.20f, 0.15f, 0.10f, 1f) });
        _rowDead = registration.RegisterStyle("cfg-row-dead", new UiStyle { Background = new Vector4(0.24f, 0.08f, 0.07f, 1f) });
        _noBox = registration.RegisterStyle("cfg-no-box", new UiStyle { Background = new Vector4(0.82f, 0.18f, 0.15f, 1f) });
        _noBar = registration.RegisterStyle("cfg-no-bar", new UiStyle { Background = new Vector4(0.98f, 0.95f, 0.91f, 1f) });
        _rowOff = registration.RegisterStyle("cfg-row-off", new UiStyle { Background = new Vector4(0.115f, 0.095f, 0.08f, 1f) });
        _dotRim = registration.RegisterStyle("cfg-dot-rim", new UiStyle { Background = new Vector4(0.62f, 0.56f, 0.47f, 1f) });
        _dotRimDead = registration.RegisterStyle("cfg-dot-dead", new UiStyle { Background = new Vector4(0.28f, 0.25f, 0.22f, 1f) });
        _dotOn = registration.RegisterStyle("cfg-dot-on", new UiStyle { Background = new Vector4(0.95f, 0.92f, 0.85f, 1f) });
        _drop = registration.RegisterStyle("cfg-drop", new UiStyle { Background = new Vector4(1f, 0.82f, 0.38f, 0.28f) });
        _bead = registration.RegisterStyle("cfg-bead", new UiStyle { Background = new Vector4(1f, 0.82f, 0.38f, 1f) });
        _left = registration.RegisterStyle("cfg-left", new UiStyle { TextAlign = "Left VCenter", TextScale = 1f });
        _right = registration.RegisterStyle("cfg-right", new UiStyle { TextAlign = "Right VCenter", TextScale = 1f });

        string typed = registration.RegisterAction("search-typed", a =>
        {
            if (a.Kind == UiEventKind.Text) TraderSort.SetQuery(a.Text);
        });
        string toggle = registration.RegisterAction("cfg-toggle", a =>
        {
            if (!int.TryParse(a.Argument, CultureInfo.InvariantCulture, out int i) || i < 0 || i >= s_options.Length) return;

            // The row reports hover, press and release: track the hovered row for the glow, and flip only once, on the release.
            switch (a.Kind)
            {
                case UiEventKind.Enter:
                    _hover = i;
                    return;
                case UiEventKind.Leave:
                    if (_hover == i) _hover = -1;

                    return;
                case UiEventKind.Release:
                    var settings = SortSettings.Current;
                    if (!s_options[i].Active(settings)) return;

                    s_options[i].Set(settings, !s_options[i].Get(settings));
                    return;
            }
        });
        string levels = registration.RegisterAction("cfg-levels", a =>
        {
            if (!int.TryParse(a.Argument, CultureInfo.InvariantCulture, out int step)) return;

            var settings = SortSettings.Current;
            if (!settings.Sort) return;

            int next = (Levels(settings) + step + s_levels.Length) % s_levels.Length;
            settings.ClassHeaders = (next & 1) != 0;
            settings.ModelHeaders = (next & 2) != 0;
        });
        string open = registration.RegisterAction("cfg-open", _ =>
        {
            _open = !_open;
            _hover = -1;
        });
        string close = registration.RegisterAction("cfg-close", _ =>
        {
            _open = false;
            _hover = -1;
        });
        string tab = registration.RegisterAction("tab-drag", Tab);
        context.Log("search: registering the search box and config button");
        // The base ARRANGE button is not needed while the sort is on (the search box sits where it is).
        registration.AddScreenOverrides("trader", "ArrangeButton", _ => SortSettings.Current.Sort ? new UiWidgetOverride { Visible = false } : null);
        registration.AddScreenControls("trader", "Content", UiAnchorPlacement.Inside, screen => Search(screen, typed));
        // The version, as plain text centred up and down in the title bar (a label as tall as the bar, its text centred in it).
        registration.AddScreenControls("trader", "Root@Caption#4", UiAnchorPlacement.Inside, _ => new UiNode("sm-version-text", UiNodeKind.Label)
        {
            Placement = new UiPlacement(128, UiLength.Fill, Right: 62, Top: 0),
            Style = _ver,
            Text = "SortMe! v" + Version,
            Pickable = false,
        });
        registration.AddScreenControls("trader", "Content", UiAnchorPlacement.Inside, screen => Button(open, screen, Scale(screen)));
        registration.AddScreenControls("trader", "Content", UiAnchorPlacement.Inside, screen => Tabs(screen, tab));
        registration.AddScreenControls("trader", "Content", UiAnchorPlacement.Inside, screen =>
        {
            _meitou = screen.Frame.Mode != UiMode.Faithful;
            return _open ? Window(toggle, levels, close, Scale(screen)) : null;
        });
    }

    /// <summary>
    /// A bordered panel: the border, then the fill (<paramref name="fill"/>) inset by <paramref name="edge"/>.
    /// </summary>
    UiNode Framed(string id, UiPlacement at, float edge, string fill)
    {
        var border = new UiNode(id, UiNodeKind.Panel) { Placement = at, Style = _frame };
        border.Children.Add(new UiNode(id + "-fill", UiNodeKind.Panel)
        {
            Placement = new UiPlacement(new UiLength(-edge * 2, 1), new UiLength(-edge * 2, 1), Left: edge, Top: edge),
            Style = fill,
            Pickable = false,
        });
        return border;
    }

    /// <summary>
    /// Our own face for a button (the forged one can be see-through on a skin): a dark fill in a thin rusty frame, with the caption over it. The button
    /// itself carries no text, so nothing draws over the face.
    /// </summary>
    void Face(UiNode button, string id, string text, string? fill = null, bool caption = true, bool paper = false)
    {
        button.Children.Add(new UiNode(id + "-face-rim", UiNodeKind.Panel) { Placement = UiPlacement.Fill, Style = _faceRim, Pickable = false });
        button.Children.Add(new UiNode(id + "-face", UiNodeKind.Panel)
        {
            Placement = new UiPlacement(new UiLength(-4, 1), new UiLength(-4, 1), Left: 2, Top: 2),
            Style = fill ?? _faceFill,
            Pickable = false,
        });
        if (!caption) return;
        button.Children.Add(new UiNode(id + "-caption", UiNodeKind.Label)
        {
            Placement = UiPlacement.Fill,
            Style = _button,
            Text = text.ToUpperInvariant(),
            TextColour = paper && _meitou ? PaperSafeInk : new Vector4(0.90f, 0.87f, 0.80f, 1f),
            Pickable = false,
        });
    }

    /// <summary>
    /// Light tan text for a label over the trader's parchment area. The Meitou window paints any label centred on parchment in dark paper ink, unless
    /// the label's own colour is at or below 0.55 brightness (then it keeps it), so this sits just under that.
    /// </summary>
    static readonly Vector4 PaperSafeInk = new(0.60f, 0.54f, 0.42f, 1f);

    /// <summary>
    /// A flat button with our own face (see Face), so it shows on any skin; the face goes red when it is not available.
    /// </summary>
    UiNode Mini(string id, UiPlacement at, string caption, string action, string argument, string tooltip, bool enabled = true)
    {
        var button = new UiNode(id, UiNodeKind.Button)
        {
            Placement = at,
            Style = _button,
            Action = action,
            Argument = argument,
            Tooltip = tooltip,
            Enabled = true,
        };
        Face(button, id, caption, enabled ? null : _rowDead);
        return button;
    }

    /// <summary>
    /// A toggle row in the look of the game's own toggle lists (the STA panel's BLOCK, HOLD, RANGED): a dot that is hollow when off and filled when on,
    /// the name dim when off and bright when on, and a lighter row when on. It is a button underneath, so it clicks, with the look drawn over it.
    /// </summary>
    UiNode Toggle(string id, UiPlacement at, float height, string caption, string action, string argument, string tooltip, bool on, bool dead, bool hover = false)
    {
        // A panel with its own fill and hover fill (a button node draws the forged look and ignores both). It clicks on release, like the tabs do.
        var fill = _meitou ? (dead ? _rowDeadHover : on ? _rowLitHover : _rowOnHover) : dead ? _rowDead : _faceFill;
        var row = tooltip.Length > 0
            ? new UiNode(id, UiNodeKind.Panel)
            {
                Placement = at,
                Style = fill,
                Action = action,
                Argument = argument,
                Tooltip = tooltip,
                Pointer = UiPointerEvents.Release | UiPointerEvents.Hover,
                Enabled = true,
            }
            : new UiNode(id, UiNodeKind.Panel)
            {
                Placement = at,
                Style = fill,
                Action = action,
                Argument = argument,
                Pointer = UiPointerEvents.Release | UiPointerEvents.Hover,
                Enabled = true,
            };
        if (_meitou)
        {
            // The Meitou look: a raised key (light rule on top, dark one under it), a gold edge at the left and a gold slot at the right when on.
            row.Children.Add(new UiNode(id + "-m-top", UiNodeKind.Panel) { Placement = new UiPlacement(UiLength.Fill, 2, Top: 0), Style = on ? _hiOn : _hiOff, Pickable = false });
            row.Children.Add(new UiNode(id + "-m-bottom", UiNodeKind.Panel) { Placement = new UiPlacement(UiLength.Fill, 3, Top: new UiLength(-3, 1)), Style = _dotDark, Pickable = false });
            if (dead)
            {
                const float sign = 14;
                float iconTop = (height - sign) / 2;
                row.Children.Add(new UiNode(id + "-no", UiNodeKind.Panel) { Placement = new UiPlacement(sign, sign, Left: 10, Top: iconTop), Style = _noBox, Pickable = false });
                row.Children.Add(new UiNode(id + "-nobar", UiNodeKind.Panel) { Placement = new UiPlacement(sign - 6, 2, Left: 14, Top: iconTop + 6), Style = _noBar, Pickable = false });
            }
            else
            {
                if (on) row.Children.Add(new UiNode(id + "-m-edge", UiNodeKind.Panel) { Placement = new UiPlacement(6, UiLength.Fill, Left: 0), Style = _bead, Pickable = false });
                float slotTop = (height - 12) / 2;
                row.Children.Add(new UiNode(id + "-m-slot", UiNodeKind.Panel) { Placement = new UiPlacement(30, 12, Left: new UiLength(-44, 1), Top: slotTop), Style = on ? _bead : _dotRimDead, Pickable = false });
                if (!on) row.Children.Add(new UiNode(id + "-m-slot-in", UiNodeKind.Panel) { Placement = new UiPlacement(26, 8, Left: new UiLength(-42, 1), Top: slotTop + 2), Style = _countFrame, Pickable = false });
            }

            if (hover) row.Children.Add(new UiNode(id + "-glow", UiNodeKind.Panel) { Placement = UiPlacement.Fill, Style = _wash, Pickable = false });
            row.Children.Add(new UiNode(id + "-text", UiNodeKind.Label)
            {
                Placement = new UiPlacement(new UiLength(-70, 1), height, Left: dead ? 32 : 16, Top: 0),
                Style = _left,
                Text = caption.ToUpperInvariant(),
                TextColour = dead ? new Vector4(1f, 0.90f, 0.86f, 1f) : new Vector4(0.98f, 0.95f, 0.88f, 1f),
                Pickable = false,
            });
            return row;
        }

        // Like the game's own toggle lists (HOLD, PASSIVE, RANGED): a dark row in a thin rusty frame, a dot at the left that is dark when off and light when
        // on, and the name dim when off and bright when on.
        var edge = dead ? _noBox : _faceRim;
        row.Children.Add(new UiNode(id + "-e-t", UiNodeKind.Panel) { Placement = new UiPlacement(UiLength.Fill, 2, Top: 0), Style = edge, Pickable = false });
        row.Children.Add(new UiNode(id + "-e-b", UiNodeKind.Panel) { Placement = new UiPlacement(UiLength.Fill, 2, Top: new UiLength(-2, 1)), Style = edge, Pickable = false });
        row.Children.Add(new UiNode(id + "-e-l", UiNodeKind.Panel) { Placement = new UiPlacement(2, UiLength.Fill, Left: 0), Style = edge, Pickable = false });
        row.Children.Add(new UiNode(id + "-e-r", UiNodeKind.Panel) { Placement = new UiPlacement(2, UiLength.Fill, Left: new UiLength(-2, 1)), Style = edge, Pickable = false });

        const float dot = 12;
        float top = (height - dot) / 2;
        if (dead)
        {
            // The NO sign over the dot's place: a red box with a white bar across it.
            row.Children.Add(new UiNode(id + "-no", UiNodeKind.Panel) { Placement = new UiPlacement(dot, dot, Left: 12, Top: top), Style = _noBox, Pickable = false });
            row.Children.Add(new UiNode(id + "-nobar", UiNodeKind.Panel) { Placement = new UiPlacement(dot - 4, 2, Left: 14, Top: top + 5), Style = _noBar, Pickable = false });
        }
        else
        {
            row.Children.Add(new UiNode(id + "-dot", UiNodeKind.Panel) { Placement = new UiPlacement(dot, dot, Left: 12, Top: top), Style = _dotRim, Pickable = false });
            row.Children.Add(new UiNode(id + "-dot-in", UiNodeKind.Panel) { Placement = new UiPlacement(dot - 4, dot - 4, Left: 14, Top: top + 2), Style = on ? _dotOn : _countFrame, Pickable = false });
        }

        if (hover) row.Children.Add(new UiNode(id + "-glow", UiNodeKind.Panel) { Placement = UiPlacement.Fill, Style = _wash, Pickable = false });
        row.Children.Add(new UiNode(id + "-text", UiNodeKind.Label)
        {
            Placement = new UiPlacement(new UiLength(-40, 1), height, Left: 34, Top: 0),
            Style = _left,
            Text = caption.ToUpperInvariant(),
            TextColour = dead ? new Vector4(1f, 0.90f, 0.86f, 1f) : on ? new Vector4(0.98f, 0.95f, 0.88f, 1f) : new Vector4(0.58f, 0.55f, 0.50f, 1f),
            Pickable = false,
        });
        return row;
    }

    /// <summary>
    /// The search box.
    /// </summary>
    UiNode Search(UiScreenContext screen, string typed)
    {
        if (!_logged)
        {
            _logged = true;
            context.Log($"search: box built on {screen.Screen}, anchor {screen.AnchorWidget} at {screen.Anchor}");
        }

        var box = Framed("search-border", new UiPlacement(Fit(screen, Scale(screen)).Search, 32 * Scale(screen), Right: 44 * Scale(screen), Top: 8 * Scale(screen)), 2, _field);
        box.Children[0].Children.Clear();
        if (TraderSort.Query.Length == 0)
        {
            box.Children.Add(new UiNode("search-hint", UiNodeKind.Label)
            {
                Placement = new UiPlacement(new UiLength(-16, 1), new UiLength(-6, 1), Left: 8, Top: 3),
                Style = _hint,
                Text = "Search...",
            });
        }

        box.Children.Add(new UiNode("search-box", UiNodeKind.TextBox)
        {
            Placement = new UiPlacement(new UiLength(-12, 1), new UiLength(-6, 1), Left: 6, Top: 3),
            Style = _ink,
            Text = TraderSort.Query,
            MaxLength = 40,
            Action = typed,
            Tooltip = "Search the stock: every word must be in the item's name.",
        });
        return box;
    }

    /// <summary>
    /// The CONFIG button left of the search box.
    /// </summary>
    /// <summary>
    /// How big the window's pixels are against the 1440p, interface scale 1 the placements below were made for (a stock cell's width over 33.3): a
    /// smaller screen or interface scale shrinks the search box, button and options window by the same factor (not by the window's width, which
    /// SortMe may widen).
    /// </summary>
    static float Scale(UiScreenContext screen) => screen.Frame.Viewport.Height > 0 ? Math.Min(TraderSort.UiK, 2f) : 1f;

    /// <summary>
    /// The sizes of the search box and the CONFIG button and where the button sits, from the window's scale and the money box's real rectangle: the
    /// two controls shrink together when the room between the money box and the window's right edge is less than they need.
    /// </summary>
    (float Search, float Button, float ButtonRight) Fit(UiScreenContext screen, float k)
    {
        float fit = 1;

        return (260 * k * fit, 110 * k * fit, (44 + (260 + 12) * fit) * k);
    }

    UiNode Button(string open, UiScreenContext screen, float k)
    {
        var (_, buttonWidth, buttonRight) = Fit(screen, k);
        var button = new UiNode("cfg-open", UiNodeKind.Button)
        {
            Placement = new UiPlacement(buttonWidth, 32 * k, Right: buttonRight, Top: 8 * k),
            Style = _button,
            Action = open,
            Tooltip = "SortMe! options.",
        };
        Face(button, "cfg-open", "CONFIG");
        return button;
    }

    /// <summary>
    /// The options window under the button: a toggle row per option, the headers stepper and CLOSE.
    /// </summary>
    UiNode Window(string toggle, string levels, string close, float k)
    {
        const float row = 34, margin = 12;
        float height = margin * 2 + row * (s_options.Length + 3);
        var window = Framed("cfg-window", new UiPlacement(380, height, Right: 44 * k, Top: 46 * k), 2, _fill);
        // The title plate: a tan rim, a brown face, a dark seam inside the rim, a rivet at each end and the name between them.
        float titleH = row - 4, titleW = -margin * 2;
        window.Children.Add(new UiNode("cfg-title-rim", UiNodeKind.Panel)
        {
            Placement = new UiPlacement(new UiLength(titleW, 1), titleH, Left: margin, Top: margin),
            Style = _bar,
            Pickable = false,
        });
        window.Children.Add(new UiNode("cfg-title-face", UiNodeKind.Panel)
        {
            Placement = new UiPlacement(new UiLength(titleW - 4, 1), titleH - 4, Left: margin + 2, Top: margin + 2),
            Style = _rowOn,
            Pickable = false,
        });
        window.Children.Add(new UiNode("cfg-title-seam", UiNodeKind.Panel)
        {
            Placement = new UiPlacement(new UiLength(titleW - 10, 1), 1, Left: margin + 5, Top: margin + 4),
            Style = _countFrame,
            Pickable = false,
        });
        window.Children.Add(new UiNode("cfg-title-seam2", UiNodeKind.Panel)
        {
            Placement = new UiPlacement(new UiLength(titleW - 10, 1), 1, Left: margin + 5, Top: margin + titleH - 5),
            Style = _countFrame,
            Pickable = false,
        });
        window.Children.Add(new UiNode("cfg-title-rivet-l", UiNodeKind.Panel)
        {
            Placement = new UiPlacement(5, 5, Left: margin + 10, Top: margin + titleH / 2 - 2.5f),
            Style = _dotOn,
            Pickable = false,
        });
        window.Children.Add(new UiNode("cfg-title-rivet-r", UiNodeKind.Panel)
        {
            Placement = new UiPlacement(5, 5, Left: new UiLength(-margin - 15, 1), Top: margin + titleH / 2 - 2.5f),
            Style = _dotOn,
            Pickable = false,
        });
        window.Children.Add(new UiNode("cfg-title", UiNodeKind.Label)
        {
            Placement = new UiPlacement(new UiLength(titleW, 1), titleH, Left: margin, Top: margin),
            Style = _title,
            Text = "SortMe!",
            TextColour = new Vector4(0.98f, 0.95f, 0.88f, 1f),
        });
        var settings = SortSettings.Current;
        for (int i = 0; i < s_options.Length; i++)
        {
            bool on = s_options[i].Get(settings), dead = !s_options[i].Active(settings);
            window.Children.Add(Toggle("cfg-opt-" + i,
                new UiPlacement(new UiLength(-margin * 2, 1), row - 4, Left: margin, Top: margin + row * (i + 1)), row - 4,
                s_options[i].Label, toggle, i.ToString(CultureInfo.InvariantCulture),
                dead ? Needs(i) + " must be on." : "", on, dead, _hover == i));
        }


        // The headers stepper, like the game's < JOG > one: previous, the current choice (click for the next), next.
        float stepTop = margin + row * (s_options.Length + 1);
        bool on2 = settings.Sort;
        string current = s_levels[Levels(settings)];
        window.Children.Add(Mini("cfg-lv-prev", new UiPlacement(44, row - 4, Left: margin, Top: stepTop), "<", levels, "-1", "Previous choice.", on2));
        window.Children.Add(Mini("cfg-lv-now", new UiPlacement(new UiLength(-margin * 2 - 96, 1), row - 4, Left: margin + 48, Top: stepTop), "Headers: " + current, levels, "1",
            on2 ? "Which headers show in the list: none, class (katanas, sabres, head, chest, ...), model, or both. Click for the next choice." : "Enable sort must be on.", on2));
        window.Children.Add(Mini("cfg-lv-next", new UiPlacement(44, row - 4, Left: new UiLength(-margin - 44, 1), Top: stepTop), ">", levels, "1", "Next choice.", on2));

        window.Children.Add(Mini("cfg-close", new UiPlacement(new UiLength(-margin * 2, 1), row - 4, Left: margin, Top: margin + row * (s_options.Length + 2)), "Close", close, "", "Close this window."));
        return window;
    }

    /// <summary>
    /// A tab's place on screen.
    /// </summary>
    static UiRect TabRect(TraderSort.Overlay o, TraderSort.TabSpot t)
    {
        float cell = o.Area.Width / o.Columns, high = o.BandRows * o.CellHeight / o.TabRows;
        return new UiRect(o.Area.X + t.Col * cell + 2, o.Area.Y + t.Row * high + 2, t.Span * cell - 4, high - 4);
    }

    /// <summary>
    /// Whether <paramref name="p"/> is inside <paramref name="r"/>.
    /// </summary>
    static bool Inside(UiRect r, Vector2 p) => p.X >= r.X && p.X < r.X + r.Width && p.Y >= r.Y && p.Y < r.Y + r.Height;

    /// <summary>
    /// A tab's events: a press opens it and starts a possible drag; moving the pointer far enough makes it a drag, which marks the tab it would go next
    /// to; the release puts it there.
    /// </summary>
    void Tab(UiActionContext a)
    {
        if (!int.TryParse(a.Argument, NumberStyles.Integer, CultureInfo.InvariantCulture, out int section) || TraderSort.CurrentOverlay is not { } o) return;

        if (_seen < 40)
        {
            _seen++;
            context.Log($"tabs: {a.Kind} on {section}, position {a.Position}, start {a.Start}, delta {a.Delta}, over {a.Over}");
        }

        _last = Environment.TickCount64;
        switch (a.Kind)
        {
            case UiEventKind.Press:
                if (_drag == section && _moved) return;

                Begin(section, a.Position, o);
                TraderSort.SelectTab(section);
                break;
            case UiEventKind.Drag:
                if (_drag != section) Begin(section, a.Start, o);

                _pointer = a.Position + _grab;
                if (!_moved && Vector2.Distance(_pointer, _origin) > 6) _moved = true;

                if (_moved) Aim(o);

                break;
            case UiEventKind.Release:
                if (_drag == section && _moved && _target >= 0) TraderSort.MoveTab(section, _target, _after);
                else TraderSort.SelectTab(section);

                Stop();
                break;
        }
    }

    /// <summary>
    /// Starts a possible drag of a tab. The event positions may be screen positions or the tab's own; the press tells which, since it is on the tab.
    /// </summary>
    void Begin(int section, Vector2 at, TraderSort.Overlay o)
    {
        _drag = section;
        _moved = false;
        _target = -1;
        var tab = o.Tabs.Find(t => t.Section == section);
        if (tab is null) return;

        var r = TabRect(o, tab);
        _grab = Inside(r, at) ? Vector2.Zero : new Vector2(r.X + r.Width / 2, r.Y + r.Height / 2) - at;
        _pointer = _origin = at + _grab;
    }

    /// <summary>
    /// Works out which tab the dragged one would go next to, and on which side: dragged to the left past a tab, it goes before it.
    /// </summary>
    void Aim(TraderSort.Overlay o)
    {
        _target = -1;
        int from = o.Tabs.FindIndex(t => t.Section == _drag);
        for (int i = 0; i < o.Tabs.Count; i++)
        {
            if (i == from || !Inside(TabRect(o, o.Tabs[i]), _pointer)) continue;

            _target = o.Tabs[i].Section;
            _after = i > from;
            return;
        }
    }

    /// <summary>
    /// Ends a drag.
    /// </summary>
    void Stop()
    {
        _drag = -1;
        _target = -1;
        _moved = false;
    }

    /// <summary>
    /// The tab strip over the first rows of the stock: a tab per section, the open one pressed in, and while one is dragged a faint copy of it at the
    /// pointer and a gold bar on the side of the tab it would go next to.
    /// </summary>
    UiNode? Tabs(UiScreenContext screen, string tab)
    {
        _meitou = screen.Frame.Mode != UiMode.Faithful;
        if (TraderSort.CurrentOverlay is not { } o || o.Tabs.Count == 0)
        {
            Stop();
            return null;
        }

        // A release that never came (the pointer let go elsewhere) would leave the drag stuck.
        if (_drag >= 0 && Environment.TickCount64 - _last > 5000) Stop();

        var clip = o.Clip;
        var group = new UiNode("sm-tabs", UiNodeKind.Panel)
        {
            Placement = new UiPlacement(clip.Width, clip.Height, Left: clip.X - screen.Anchor.X, Top: clip.Y - screen.Anchor.Y),
            Pickable = false,
        };
        foreach (var t in o.Tabs)
        {
            var r = TabRect(o, t);
            if (r.Y < clip.Y || r.Y + r.Height > clip.Y + clip.Height) continue;

            string id = t.Section.ToString(CultureInfo.InvariantCulture);
            var button = new UiNode("sm-tab-" + id, UiNodeKind.Button)
            {
                Placement = new UiPlacement(r.Width, r.Height, Left: r.X - clip.X, Top: r.Y - clip.Y),
                Style = _button,
                Action = tab,
                Argument = id,
                Pointer = UiPointerEvents.Release | UiPointerEvents.Drag,
                Tooltip = t.Tip + ": click to open, drag to put it somewhere else.",
                TextScale = 1f,
                Enabled = true,
                Opacity = _moved && _drag == t.Section ? 0.4f : 1f,
            };
            Face(button, "sm-tab-" + id, TabName(t.Title), null, true, true);
            Counter(button, "sm-tab-" + id, t.Title, r.Height, r.Width);
            if (t.Section == o.Active) Pressed(button, "sm-tab-" + id);

            if (_moved && _target == t.Section)
            {
                button.Children.Add(new UiNode("sm-tab-" + id + "-drop", UiNodeKind.Panel) { Placement = UiPlacement.Fill, Style = _drop, Pickable = false });
                button.Children.Add(new UiNode("sm-tab-" + id + "-bar", UiNodeKind.Panel)
                {
                    Placement = new UiPlacement(5, UiLength.Fill, Left: _after ? new UiLength(-5, 1) : 0),
                    Style = _bead,
                    Pickable = false,
                });
            }

            group.Children.Add(button);
        }

        if (_moved && o.Tabs.Find(t => t.Section == _drag) is { } dragged)
        {
            var r = TabRect(o, dragged);
            var ghost = new UiNode("sm-tab-ghost", UiNodeKind.Button)
            {
                Placement = new UiPlacement(r.Width, r.Height, Left: _pointer.X - r.Width / 2 - clip.X, Top: _pointer.Y - r.Height / 2 - clip.Y),
                Style = _button,
                Pickable = false,
                Opacity = 0.85f,
                Enabled = true,
            };
            Face(ghost, "sm-tab-ghost", dragged.Title, null, true, true);
            group.Children.Add(ghost);
        }

        return group;
    }

    /// <summary>
    /// A tab title's name (its last word is the count).
    /// </summary>
    static string TabName(string title)
    {
        int space = title.LastIndexOf(' ');
        return space > 0 ? title[..space] : title;
    }

    /// <summary>
    /// The item count of a tab, in a small inset plate at the right (a counter), so it never reads as a rank or an order. The tab's own text is left as it was.
    /// </summary>
    void Counter(UiNode button, string id, string title, float height, float width)
    {
        int space = title.LastIndexOf(' ');
        string count = space > 0 ? title[(space + 1)..] : "";
        float k = TraderSort.UiK, plate = (count.Length * 9 + 16) * k;
        // The digits are a fixed size, so on a short tab (1080p) the plate keeps its height: a smaller gap and rim, or the plate is shorter than the digits and cuts them off.
        float gap = Math.Min(5 * k, height * 0.14f), edge = k < 1f ? 1 : 2;
        if (count.Length == 0) return;

        var counter = new UiNode(id + "-count", UiNodeKind.Panel)
        {
            Placement = new UiPlacement(plate, height - gap * 2, Left: width - plate - 6 * k, Top: gap),
            Style = _countFrame,
            Pickable = false,
        };
        var inner = new UiNode(id + "-count-fill", UiNodeKind.Panel)
        {
            Placement = new UiPlacement(plate - edge * 2, height - gap * 2 - edge * 2, Left: edge, Top: edge),
            Style = _bar,
            Pickable = false,
        };
        counter.Children.Add(inner);
        button.Children.Add(counter);

        // The digits are a label as tall as the whole tab, over the plate: the Meitou renderer sizes a label's text from its height, so one only as
        // tall as the plate draws them small (and the plate's own panel would clip them).
        button.Children.Add(new UiNode(id + "-count-text", UiNodeKind.Label)
        {
            Placement = new UiPlacement(plate, height, Left: width - plate - 6 * k, Top: 0),
            Style = _count,
            Text = count,
            Pickable = false,
        });
    }

    /// <summary>
    /// Marks the open tab: a light wash and an even tan frame all round.
    /// </summary>
    void Pressed(UiNode button, string id)
    {
        button.Children.Add(new UiNode(id + "-wash", UiNodeKind.Panel) { Placement = UiPlacement.Fill, Style = _wash, Pickable = false });
        button.Children.Add(new UiNode(id + "-rim-t", UiNodeKind.Panel) { Placement = new UiPlacement(UiLength.Fill, 2, Top: 0), Style = _rim, Pickable = false });
        button.Children.Add(new UiNode(id + "-rim-l", UiNodeKind.Panel) { Placement = new UiPlacement(2, UiLength.Fill, Left: 0), Style = _rim, Pickable = false });
        button.Children.Add(new UiNode(id + "-lip-b", UiNodeKind.Panel) { Placement = new UiPlacement(UiLength.Fill, 2, Top: new UiLength(-2, 1)), Style = _rim, Pickable = false });
        button.Children.Add(new UiNode(id + "-lip-r", UiNodeKind.Panel) { Placement = new UiPlacement(2, UiLength.Fill, Left: new UiLength(-2, 1)), Style = _rim, Pickable = false });
    }
}
