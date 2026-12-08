using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation;

/// <summary>
/// A cover timer's key (ADR 0057: Overwatch; see <see cref="SimCoverTimer"/>), worked out from the fight's time and its cover: on once the
/// player has been in cover for <see cref="SimCoverTimer.After"/> seconds, and off <see cref="SimCoverTimer.Linger"/> seconds after leaving
/// it. Returning within the linger keeps the timer running. Peeking is in cover (the owner), so the peek cycle is in cover throughout. The
/// key is off while the player is down, and getting up starts the timer again from 0 (the caller passes when, as <c>since</c>).
/// </summary>
internal static class CoverTimer
{
    private const double Slack = 1e-9;

    /// <summary>
    /// Whether the key is on, for a player up since a time (0 at the fight's start): from the open cycle's stays, or, with no open cycle, in
    /// cover throughout when <paramref name="covered"/> (the peek cycle, or the user's in-cover setting) and never otherwise.
    /// </summary>
    public static bool On(SimCoverTimer row, CoverCycle? cycle, bool covered, double time, double since = 0)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (Throughout(row, cycle)) { return covered && time - since >= row.After - Slack; }
        var index = cycle!.Index(time);
        // Behind cover: the stay's own time, from the player's getting up if later.
        if (cycle.Behind(time)) { return time - Math.Max(cycle.CoverStart(index), since) >= row.After - Slack; }
        // In the open: the stay before it, from the player's getting up if later, outlasted the timer, and the linger hasn't run out.
        var stayEnd = cycle.PeekStart(index);
        return since <= stayEnd + Slack && stayEnd - Math.Max(cycle.CoverStart(index - 1), since) >= row.After - Slack &&
            time - stayEnd < row.Linger - Slack;
    }

    /// <summary>
    /// The key's time on from the fight's start to an end, leaving out the times the player was down: each from when they went down to when
    /// they got up.
    /// </summary>
    public static double Seconds(SimCoverTimer row, CoverCycle? cycle, bool covered, double end, IReadOnlyList<(double Down, double Up)>? downs = null)
    {
        ArgumentNullException.ThrowIfNull(row);
        var (seconds, since) = (0d, 0d);
        foreach (var (down, up) in downs ?? [])
        {
            seconds += SecondsUp(row, cycle, covered, since, Math.Min(down, end));
            since = up;
        }
        return seconds + SecondsUp(row, cycle, covered, since, end);
    }

    // The key's time on while the player is up, from a time to another.
    private static double SecondsUp(SimCoverTimer row, CoverCycle? cycle, bool covered, double since, double stop)
    {
        if (stop <= since) { return 0; }
        if (Throughout(row, cycle)) { return covered ? Math.Max(0, stop - since - row.After) : 0; }
        var seconds = 0d;
        // From the stay the player got up in (or the next, if in the open); each stay's time on runs from its timer's end into the open.
        // The open cycle starts behind cover at 0 s, the first stay's start.
        for (var index = cycle!.Index(since); cycle.CoverStart(index) < stop; index++)
        {
            var from = Math.Max(cycle.CoverStart(index), since) + row.After;
            var to = Math.Min(stop, cycle.PeekStart(index + 1) + row.Linger);
            seconds += Math.Max(0, to - from);
        }
        return seconds;
    }

    // With no open cycle the player is in cover throughout or never; an open cycle whose times in the open are all shorter than the linger
    // never resets the timer, so it's in cover throughout too.
    private static bool Throughout(SimCoverTimer row, CoverCycle? cycle) => cycle is null || !cycle.Open || cycle.Peek < row.Linger - Slack;
}
