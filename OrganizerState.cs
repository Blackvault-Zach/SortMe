using Meitou.Modding;
using Meitou.Simulation;

namespace SortMe;

/// <summary>
/// Keeps the trader sections' order and which are collapsed in the save (one set per save, not per character or trader).
/// </summary>
public sealed class OrganizerState : ITickSystem, IModSaveData
{
    /// <summary>
    /// A new world starts with the default order and nothing collapsed.
    /// </summary>
    public OrganizerState() => TraderSort.ResetState();

    /// <inheritdoc />
    public void Write(Stream stream) => TraderSort.WriteState(stream);

    /// <inheritdoc />
    public void Read(Stream stream) => TraderSort.ReadState(stream);
}
