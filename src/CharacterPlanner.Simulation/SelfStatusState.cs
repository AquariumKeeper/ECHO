using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation;

/// <summary>
/// The status a talent puts on the player after a reload, in one fight (ADR 0080: Payment in Kind). See <see cref="SimSelfStatus"/> for the rules; this
/// keeps the stacks at the last reload that did it, and the one on its way.
/// </summary>
internal sealed class SelfStatusState(SimSelfStatus row)
{
    // By the stacks' key, as each weapon's copy of the talent has its own.
    private readonly Dictionary<string, int> last = new(StringComparer.Ordinal);
    private string coming = "";

    public SimSelfStatus Row { get; } = row;
    /// <summary>When the status on its way goes on, or null.</summary>
    public double? Due { get; private set; }

    /// <summary>The talent's weapon finished a reload with this many stacks. Returns whether it takes the running status off, for a new one.</summary>
    public bool Reloaded(string key, int stacks, double at)
    {
        if (stacks == 0) { RanOut(key); }
        if (stacks == last.GetValueOrDefault(key)) { return false; }
        (last[key], coming, Due) = (stacks, key, at + Row.Delay);
        return true;
    }

    /// <summary>The stacks had run out, so the next reload counts whatever their number.</summary>
    public void RanOut(string key) => last.Remove(key);

    /// <summary>The status goes on now: the share of maximum armor each tick takes, for the stacks its weapon's copy has now (R279).</summary>
    public double Land(Func<string, int> stacks)
    {
        Due = null;
        return stacks(coming) * Row.Share;
    }

    /// <summary>The player went down: nothing on its way comes.</summary>
    public void Stop() => Due = null;
}
