using System.Collections.Immutable;
using System.Globalization;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation;

/// <summary>
/// The counts for each skill slot in one fight (ADR 0054: Kinetic Momentum; see <see cref="SimSkillStacks"/>). Each row ticks every so many
/// seconds from the fight's start, and at a tick gains 1, up to its cap, if its slot isn't cooling then. A slot's counts go to 0 at each of its
/// cooldown starts, found again at every call, since starts the fight computes (a use's end, an early end, a lengthened use) can move. At one
/// time the clears come before the ticks.
/// </summary>
/// <param name="cooling">Whether a slot is cooling at a time: its cooldown running, or starting then.</param>
/// <param name="startSince">A slot's first cooldown start at or after a time among what the fight knows now, or infinity with none.</param>
internal sealed class SkillStacksState(ImmutableArray<SimSkillStacks> rows, Func<string, double, bool> cooling, Func<string, double, double> startSince)
{
    /// <summary>How close to a tick a cooldown start counts as at it.</summary>
    public const double Slack = 1e-9;

    private readonly int[] counts = new int[rows.Length];
    private readonly long[] ticks = new long[rows.Length];
    // Each count's time above 0 and its stack-seconds, up to when it last changed.
    private readonly double[] since = new double[rows.Length];
    private readonly double[] onSeconds = new double[rows.Length];
    private readonly double[] stackSeconds = new double[rows.Length];
    private readonly string[] slots = [.. rows.Select(row => row.Slot).Distinct(StringComparer.Ordinal)];
    // Each key and its rows, found once: every read of the fight's state writes them.
    private readonly (string Key, int[] Rows)[] keys = [.. Enumerable.Range(0, rows.Length).GroupBy(index => rows[index].Key, StringComparer.Ordinal)
        .Select(group => (group.Key, group.ToArray()))];
    private readonly Dictionary<string, double> cleared = rows.Select(row => row.Slot).Distinct(StringComparer.Ordinal)
        .ToDictionary(slot => slot, _ => double.NegativeInfinity, StringComparer.Ordinal);

    public ImmutableArray<SimSkillStacks> Rows => rows;

    /// <summary>A count by its row's index.</summary>
    public int Count(int index) => counts[index];

    /// <summary>When the next tick or clear is due.</summary>
    public double Due => Math.Min(NextTick(), NextClear());

    /// <summary>
    /// Takes every clear and tick due by this time, the clears at a time first. A tick while the player is down changes nothing, but keeps
    /// its time; a clear still lands.
    /// </summary>
    public void Advance(double time, bool downed)
    {
        while (true)
        {
            var clear = NextClear();
            var tick = NextTick();
            if (clear <= time && clear <= tick)
            {
                foreach (var slot in slots)
                {
                    if (SlotClear(slot) != clear) { continue; }
                    cleared[slot] = clear;
                    for (var index = 0; index < rows.Length; index++) { if (rows[index].Slot == slot) { Set(index, 0, clear); } }
                }
                continue;
            }
            if (tick > time) { return; }
            for (var index = 0; index < rows.Length; index++)
            {
                if (TickAt(index) != tick) { continue; }
                ticks[index]++;
                if (!downed && !cooling(rows[index].Slot, tick)) { Set(index, Math.Min(counts[index] + 1, rows[index].Max), tick); }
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
        return Enumerable.Range(0, rows.Length).GroupBy(index => rows[index].Key, StringComparer.Ordinal)
            .Select(group => group.MaxBy(index => stackSeconds[index]))
            .Select(index => (rows[index].Key, onSeconds[index], stackSeconds[index]));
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

    private double NextTick()
    {
        var next = double.PositiveInfinity;
        for (var index = 0; index < rows.Length; index++) { next = Math.Min(next, TickAt(index)); }
        return next;
    }

    // A slot's next clear: its first cooldown start after the last one cleared. Each slot has one start the fight knows of at a time (its
    // last use's), so one at the last clear's time is that one.
    private double SlotClear(string slot)
    {
        var start = startSince(slot, cleared[slot]);
        return start > cleared[slot] ? start : double.PositiveInfinity;
    }

    private double NextClear()
    {
        var next = double.PositiveInfinity;
        foreach (var slot in slots) { next = Math.Min(next, SlotClear(slot)); }
        return next;
    }
}
