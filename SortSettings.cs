using Meitou.Modding;

namespace SortMe;

/// <summary>
/// The player's settings for the trader window's sorting, shown under the mod's row on the Settings screen.
/// </summary>
public sealed class SortSettings
{
    /// <summary>
    /// The settings in force: the registered object once the mod has loaded, defaults before.
    /// </summary>
    public static SortSettings Current { get; internal set; } = new();

    /// <summary>
    /// Whether the stock is sorted at all.
    /// </summary>
    [Setting("Enable sort", Hint = "Off: no sorting or sections at all; only the grade order and the grade filters apply.")]
    public bool Sort { get; set; } = true;

    /// <summary>
    /// Whether items are ordered by value.
    /// </summary>
    [Setting("Sort by value", Hint = "Highest value first (within a class when sorting is on); same-name items then go by grade. With sorting on, models and classes stay grouped; items that flow in order (production, research, limbs) go purely by value.")]
    public bool ByValue { get; set; }

    /// <summary>
    /// Whether the stock is sectioned into tabs.
    /// </summary>
    [Setting("Enable tabs", Hint = "A tab strip with a tab per section; one section shows at a time and the tabs can be dragged into a new order. Off: every section in one scrolling list.")]
    public bool Tabs { get; set; } = true;

    /// <summary>
    /// Whether the best grade comes first in a section.
    /// </summary>
    [Setting("Best grade first", Hint = "On: the best grade comes first in each section. Off: the worst comes first.")]
    public bool BestFirst { get; set; } = true;

    /// <summary>
    /// Whether crossbows (and their bolts) sit in the weapons section.
    /// </summary>
    [Setting("Crossbows with weapons", Hint = "On: crossbows go at the end of the weapons section. Off: they have a section of their own. Bolts always follow the crossbows.")]
    public bool CrossbowsWithWeapons { get; set; }

    /// <summary>
    /// Whether backpacks have a section of their own.
    /// </summary>
    [Setting("Backpacks separate", Hint = "On: backpacks have a section of their own. Off: they go in Other.")]
    public bool BackpacksSeparate { get; set; } = true;

    /// <summary>
    /// Whether identical items (same model and grade) show as one cell with a count.
    /// </summary>
    [Setting("Stack duplicates", Hint = "Items of the same model and grade show as one cell with a count (x3) at its corner. Weapons, armour, crossbows, limbs and backpacks only.")]
    public bool StackDuplicates { get; set; } = true;

    /// <summary>
    /// Whether a small header is shown for each class (katanas, sabres, head, chest, ...).
    /// </summary>
    [Setting("Class headers", Hint = "A small header over each weapon class and armour slot.", SubGroup = "Headers")]
    public bool ClassHeaders { get; set; } = true;

    /// <summary>
    /// Whether a small header is shown for each model.
    /// </summary>
    [Setting("Model headers", Hint = "The model's name (Nodachi, Katana, ...) at the left of its items, or over them when there is no room.", SubGroup = "Headers")]
    public bool ModelHeaders { get; set; } = true;

    /// <summary>
    /// Whether only the best grade of each model shows.
    /// </summary>
    [Setting("Only show highest grade", Hint = "Shows only the highest grade of each weapon, armour piece, crossbow or limb model.", SubGroup = "Filter")]
    public bool OnlyBest { get; set; }

    /// <summary>
    /// Whether every item of the highest grade shows when there are several.
    /// </summary>
    [Setting("If several of the highest grade, show all", Hint = "On: every copy of the highest grade shows. Off: only one.", SubGroup = "Filter")]
    public bool ShowAllBest { get; set; } = true;

    /// <summary>
    /// A key that changes when any setting does, for caches.
    /// </summary>
    internal int Stamp => (Sort ? 1 << 20 : 0) | (ByValue ? 1 << 21 : 0) | (Tabs ? 1 : 0) | (BestFirst ? 2 : 0) | (CrossbowsWithWeapons ? 4 : 0) | (BackpacksSeparate ? 8 : 0)
        | (StackDuplicates ? 1 << 22 : 0) | (ClassHeaders ? 16 : 0) | (ModelHeaders ? 32 : 0) | (OnlyBest ? 64 : 0) | (ShowAllBest ? 128 : 0);
}
