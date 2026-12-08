using System.Collections.Immutable;
using System.Globalization;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation;

/// <summary>
/// The counts built while the player has bonus armor, in one fight (ADR 0059: Intimidate; see <see cref="SimBonusArmorStacks"/>). Each row
/// ticks every so many seconds from the fight's start, and at a tick gains 1, up to its cap, if the player has bonus armor then and isn't
/// down; otherwise it goes to 0.
/// </summary>
/// <param name="holding">Whether the player has bonus armor at a time.</param>
internal sealed class BonusArmorStacksState(ImmutableArray<SimBonusArmorStacks> rows, Func<double, bool> holding)
{
    private readonly int[] counts = new int[rows.Length];
    private readonly long[] ticks = new long[rows.Length];
    // Each count's time above 0 and its stack-seconds, up to when it last changed.
    private readonly double[] since = new double[rows.Length];
    private readonly double[] onSeconds = new double[rows.Length];
    private readonly double[] stackSeconds = new double[rows.Length];
    // Each key and its rows, found once: every read of the fight's state writes them.
    private readonly (string Key, int[] Rows)[] keys = [.. Enumerable.Range(0, rows.Length).GroupBy(index => rows[index].Key, StringComparer.Ordinal)
        .Select(group => (group.Key, group.ToArray()))];

    /// <summary>A count by its row's index.</summary>
    public int Count(int index) => counts[index];

    /// <summary>When the next tick is due.</summary>
    public double Due
    {
        get
        {
            var next = double.PositiveInfinity;
            for (var index = 0; index < rows.Length; index++) { next = Math.Min(next, TickAt(index)); }
            return next;
        }
    }

    /// <summary>Takes every tick due by this time. A tick while the player is down, or without bonus armor, sets the count to 0.</summary>
    public void Advance(double time, bool downed)
    {
        while (Due is var tick && tick <= time)
        {
            var held = !downed && holding(tick);
            for (var index = 0; index < rows.Length; index++)
            {
                if (TickAt(index) != tick) { continue; }
                ticks[index]++;
                Set(index, held ? Math.Min(counts[index] + 1, rows[index].Max) : 0, tick);
            }
        }
    }

    /// <summary>The counts' keys in a state. Rows sharing a key (a talent and its Perfect, never worn together) write the higher count.</summary>
    public ImmutableDictionary<string, string> Context(ImmutableDictionary<string, string> state)
    {
        foreach (var (key, indices) in keys)
        {
            var count = 0;
            foreach (var index in indices) { count = Math.Max(count, counts[index]); }
            state = state.SetItem(key, count.ToString(CultureInfo.InvariantCulture));
        }
        return state;
    }

    /// <summary>
    /// Each key's seconds above 0 and its stack-seconds up to this time (the fight's end, or the player's death). Rows sharing a key give the
    /// one with more stack-seconds.
    /// </summary>
    public IEnumerable<(string Key, double Seconds, double StackSeconds)> Measure(double end)
    {
        for (var index = 0; index < rows.Length; index++) { Set(index, counts[index], end); }
        return keys.Select(group => group.Rows.MaxBy(index => stackSeconds[index])).Select(index => (rows[index].Key, onSeconds[index], stackSeconds[index]));
    }

    private void Set(int index, int count, double at)
    {
        if (at > since[index])
        {
            if (counts[index] > 0) { onSeconds[index] += at - since[index]; }
            stackSeconds[index] += counts[index] * (at - since[index]);
            since[index] = at;
        }
        counts[index] = count;
    }

    // A row's next tick: its count of ticks taken plus one, times its interval, so the times don't drift.
    private double TickAt(int index) => (ticks[index] + 1) * rows[index].Every;
}
