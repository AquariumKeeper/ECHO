using System.Collections.Immutable;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation;

/// <summary>
/// The groups stepped through at swaps, in one fight (ADR 0060: Counter; see <see cref="SimSwapCycle"/>). Each swap into one of a row's
/// slots steps its key to the row's next value, from the first, held for the row's duration or until its next step; a step running out
/// leaves the key unset (an empty value) and the cycle's place kept. Nothing else, downs included, moves a cycle.
/// </summary>
internal sealed class SwapCycleState(ImmutableArray<SimSwapCycle> rows)
{
    // Each row's next value, and the value on now (-1 for none) with its end.
    private readonly int[] next = new int[rows.Length];
    private readonly int[] current = [.. rows.Select(_ => -1)];
    private readonly double[] until = [.. rows.Select(_ => double.PositiveInfinity)];
    // Each row's seconds in each value, up to when it last changed.
    private readonly double[] since = new double[rows.Length];
    private readonly double[][] seconds = [.. rows.Select(row => new double[row.Values.Length])];

    /// <summary>A row's value on now, or empty for none.</summary>
    public string Value(int index) => current[index] < 0 ? "" : rows[index].Values[current[index]];

    /// <summary>When the next step runs out.</summary>
    public double Due
    {
        get
        {
            var due = double.PositiveInfinity;
            for (var index = 0; index < rows.Length; index++) { if (current[index] >= 0) { due = Math.Min(due, until[index]); } }
            return due;
        }
    }

    /// <summary>Ends every step due by this time: its key goes unset, and the cycle keeps its place.</summary>
    public void Advance(double time)
    {
        for (var index = 0; index < rows.Length; index++)
        {
            if (current[index] >= 0 && until[index] <= time) { Set(index, -1, until[index]); }
        }
    }

    /// <summary>
    /// A swap at this time drawing the weapon in <paramref name="slot"/>: each row listing that slot steps to its next value, held for its
    /// duration, in place of the one on. Returns whether any step entered its row's refill value.
    /// </summary>
    public bool Swap(double at, string slot)
    {
        var refill = false;
        for (var index = 0; index < rows.Length; index++)
        {
            var row = rows[index];
            if (!row.Slots.Contains(slot)) { continue; }
            Set(index, next[index], at);
            until[index] = at + row.Duration;
            refill |= row.Refill.Length > 0 && row.Values[next[index]] == row.Refill;
            next[index] = (next[index] + 1) % row.Values.Length;
        }
        return refill;
    }

    /// <summary>The keys in a state: each row's value on, or empty.</summary>
    public ImmutableDictionary<string, string> Context(ImmutableDictionary<string, string> state)
    {
        for (var index = 0; index < rows.Length; index++) { state = state.SetItem(rows[index].Key, Value(index)); }
        return state;
    }

    /// <summary>Each key's seconds in each value up to this time (the fight's end, or the player's death).</summary>
    public IEnumerable<(string Key, ImmutableDictionary<string, double> Values)> Measure(double end)
    {
        // A step on at the end counts up to it.
        for (var index = 0; index < rows.Length; index++) { Set(index, current[index], end); }
        return Enumerable.Range(0, rows.Length).Select(index => (rows[index].Key,
            rows[index].Values.Select((value, place) => (value, place)).ToImmutableDictionary(pair => pair.value, pair => seconds[index][pair.place], StringComparer.Ordinal)));
    }

    private void Set(int index, int value, double at)
    {
        if (at > since[index])
        {
            if (current[index] >= 0) { seconds[index][current[index]] += at - since[index]; }
            since[index] = at;
        }
        current[index] = value;
    }
}
