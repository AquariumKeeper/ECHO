using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation;

/// <summary>
/// One fight's kills alternating between two ranges (ADR 0039: Virtuoso's Symphony). A fresh start: no count, the last side near.
/// </summary>
public sealed class AlternationState
{
    private readonly SimAlternation rule;
    private readonly int threshold;
    private bool lastFar;
    private double until = double.NegativeInfinity;

    /// <summary>The kills counted toward the threshold.</summary>
    public int Count { get; private set; }

    public AlternationState(SimAlternation rule, double threshold)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (!double.IsFinite(threshold) || threshold < 1 || threshold > 100 || threshold != Math.Floor(threshold))
        { throw new SimulationException("trigger-unsupported", $"An alternation's threshold {rule.Threshold} needs a whole number from 1 to 100"); }
        this.rule = rule;
        this.threshold = (int)threshold;
    }

    /// <summary>The event a kill at this distance fires, or null while the lockout runs, when a kill changes nothing.</summary>
    public string? Kill(double distance, double time)
    {
        if (time < until) { return null; }
        // Exactly at the range is near.
        var far = distance > rule.Range;
        if (far != lastFar) { Count++; }
        lastFar = far;
        if (Count < threshold) { return far ? SimAlternation.FarKill : SimAlternation.NearKill; }
        Count = 0;
        until = time + rule.Lockout;
        return SimAlternation.Full;
    }
}
