using System.Collections.Immutable;
using System.Globalization;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation;

/// <summary>
/// The counts spent by hits taken, in one fight (ADR 0059: Prima Donna; see <see cref="SimRepairStacks"/>). Each row starts at its starting
/// value, and ticks every so many seconds from the fight's start, gaining 1 at a tick, up to its cap, unless the player is down then. A hit
/// taken spends 1 from each row that can (<see cref="Spend"/>).
/// </summary>
internal sealed class RepairStacksState
{
    private readonly ImmutableArray<SimRepairStacks> rows;
    private readonly int[] counts;
    private readonly long[] ticks;
    // Each count's time above 0 and its stack-seconds, up to when it last changed.
    private readonly double[] since;
    private readonly double[] onSeconds;
    private readonly double[] stackSeconds;

    public RepairStacksState(ImmutableArray<SimRepairStacks> rows)
    {
        this.rows = rows;
        counts = [.. rows.Select(row => row.Start)];
        ticks = new long[rows.Length];
        since = new double[rows.Length];
        onSeconds = new double[rows.Length];
        stackSeconds = new double[rows.Length];
    }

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

    /// <summary>Takes every tick due by this time. A tick while the player is down gains nothing, but keeps its time.</summary>
    public void Advance(double time, bool downed)
    {
        while (Due is var tick && tick <= time)
        {
            for (var index = 0; index < rows.Length; index++)
            {
                if (TickAt(index) != tick) { continue; }
                ticks[index]++;
                if (!downed) { Set(index, Math.Min(counts[index] + 1, rows[index].Max), tick); }
            }
        }
    }

    /// <summary>
    /// A hit taken at this time: each row of a talent in <paramref name="holding"/> (any, without a weapon rotation) with a count spends 1.
    /// Returns whether any did, so the hit is repaired.
    /// </summary>
    public bool Spend(double at, IReadOnlySet<string>? holding)
    {
        var spent = false;
        for (var index = 0; index < rows.Length; index++)
        {
            if (counts[index] < 1 || holding?.Contains(rows[index].Talent) == false) { continue; }
            Set(index, counts[index] - 1, at);
            spent = true;
        }
        return spent;
    }

    /// <summary>The counts' keys in a state.</summary>
    public ImmutableDictionary<string, string> Context(ImmutableDictionary<string, string> state)
    {
        for (var index = 0; index < rows.Length; index++) { state = state.SetItem(rows[index].Key, counts[index].ToString(CultureInfo.InvariantCulture)); }
        return state;
    }

    /// <summary>Each key's seconds above 0 and its stack-seconds up to this time (the fight's end, or the player's death).</summary>
    public IEnumerable<(string Key, double Seconds, double StackSeconds)> Measure(double end)
    {
        for (var index = 0; index < rows.Length; index++) { Set(index, counts[index], end); }
        return Enumerable.Range(0, rows.Length).Select(index => (rows[index].Key, onSeconds[index], stackSeconds[index]));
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
