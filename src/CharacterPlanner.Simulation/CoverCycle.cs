namespace CharacterPlanner.Simulation;

/// <summary>
/// The player's cover cycle (ADR 0009): each cycle peeks for <see cref="Peek"/> seconds, then stays fully behind cover for
/// <see cref="Cover"/> seconds. The fight starts at a peek. In the open variant (ADR 0049, <see cref="Open"/>) the shooting phase is in
/// the open, not peeking from cover, and the fight starts behind cover: the cycles run as before, shifted back by one shooting phase.
/// </summary>
internal sealed class CoverCycle(double peek, double cover, bool open = false)
{
    public double Peek { get; } = peek;
    public double Cover { get; } = cover;
    /// <summary>Whether the shooting phase is in the open and the fight starts behind cover (ADR 0049).</summary>
    public bool Open { get; } = open;
    private double Period { get; } = peek + cover;
    // The cycle's time at the fight's start: the open variant starts at the first cycle's cover phase.
    private double Offset { get; } = open ? peek : 0;

    /// <summary>The cycle a time falls in, corrected so that the cycle's start is never after the time and its end always is.</summary>
    public double Index(double time)
    {
        var shifted = time + Offset;
        var index = Math.Floor(shifted / Period);
        if (PeekStart(index + 1) <= time) { index++; }
        else if (PeekStart(index) > time) { index--; }
        return index;
    }

    /// <summary>When the cycle's cover phase starts.</summary>
    public double CoverStart(double index) => index * Period + Peek - Offset;

    /// <summary>When the cycle's peek (or time in the open) starts.</summary>
    public double PeekStart(double index) => index * Period - Offset;

    /// <summary>Whether the player is fully behind cover at this time.</summary>
    public bool Behind(double time) => time >= CoverStart(Index(time));

    /// <summary>The share of a fight of this length spent behind cover: a fight that ends mid-cycle has less than a full cycle's share.</summary>
    public double BehindShare(double duration) => (BehindBy(duration) - BehindBy(0)) / duration;

    // Time behind cover up to this time, from an origin of its own: only differences are meaningful.
    private double BehindBy(double time)
    {
        var index = Index(time);
        return (index + (Open ? 1 : 0)) * Cover + Math.Max(0, time - CoverStart(index));
    }
}
