using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation;

/// <summary>
/// A skill clock's counts (ADR 0056: Alternating Current; see <see cref="SimSkillClock"/>), worked out from the fight's time alone: the
/// clock reads no skill state and runs while the player is down.
/// </summary>
internal static class SkillClock
{
    // How close to a step a time counts as at it.
    private const double Slack = 1e-9;

    /// <summary>
    /// The count at a time for the slot at a position on the clock (0, the first, or 1, half a period behind), or, alone, for the one slot
    /// holding a skill, which keeps the cap once reached.
    /// </summary>
    public static int Count(SimSkillClock row, int position, bool alone, double time)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (time < 0) { return 0; }
        var rise = row.Max * row.Every;
        if (alone) { return (int)Math.Min(row.Max, Math.Floor((time + Slack) / row.Every)); }
        var since = time - position * row.Period / 2;
        if (since < -Slack) { return 0; }
        var at = Math.Max(0, since) % row.Period;
        // A step landing a hair under the period's end belongs to the next period's start.
        if (row.Period - at <= Slack) { at = 0; }
        if (at < rise - Slack) { return (int)Math.Floor((at + Slack) / row.Every); }
        if (at < rise + row.Hold - Slack) { return row.Max; }
        return Math.Max(0, row.Max - 1 - (int)Math.Floor((at - rise - row.Hold + Slack) / row.Every));
    }

    /// <summary>The time above 0 and the count's seconds, from the start to an end: the count is constant across each step.</summary>
    public static (double Seconds, double StackSeconds) Measure(SimSkillClock row, int position, bool alone, double end)
    {
        ArgumentNullException.ThrowIfNull(row);
        var (seconds, stacked) = (0d, 0d);
        for (var step = 0; step * row.Every < end - Slack; step++)
        {
            var from = step * row.Every;
            var length = Math.Min(row.Every, end - from);
            var count = Count(row, position, alone, from);
            if (count > 0) { seconds += length; }
            stacked += count * length;
        }
        return (seconds, stacked);
    }
}
