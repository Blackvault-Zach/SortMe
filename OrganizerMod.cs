using Meitou.Modding;
using Meitou.Simulation;

namespace SortMe;

/// <summary>
/// The mod's entry, named by "entry" in meitou.json.
/// </summary>
public sealed class SortMeMod : IMod
{
    /// <summary>
    /// Registers the settings and the trader window patches.
    /// </summary>
    public void Initialize(ModContext context)
    {
        context.AddSettings(SortSettings.Current);
        TraderSort.Apply(context);
        context.AddUi(new SearchUi(context));
        context.AddSystem("state", _ => new OrganizerState(), SystemAnchor.End);
        context.Log("SortMe! loaded.");
    }
}
