using System.Collections.Immutable;
using System.Globalization;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation;

/// <summary>
/// The counts cashed in at a swap away, in one fight (ADR 0059: Busy Little Bee; see <see cref="SimSwapStacks"/>). Each row counts the
/// enemies its talent's weapon hits that it hasn't hit since its list last cleared, up to its cap, while its bonus isn't running. A swap away
/// from that weapon with a count starts the bonus: the key holds the count for the bonus's length, and the count and list clear. At the
/// bonus's end the key goes to 0.
/// </summary>
internal sealed class SwapStacksState(ImmutableArray<SimSwapStacks> rows)
{
    private readonly int[] counts = new int[rows.Length];
    private readonly HashSet<(int Place, double ArrivedAt)>[] hit = [.. rows.Select(_ => new HashSet<(int, double)>())];
    // Each bonus's value and end; no bonus is 0 until -infinity.
    private readonly int[] values = new int[rows.Length];
    private readonly double[] until = [.. rows.Select(_ => double.NegativeInfinity)];
    // Each key's time above 0 and its stack-seconds, up to when it last changed.
    private readonly double[] since = new double[rows.Length];
    private readonly double[] onSeconds = new double[rows.Length];
    private readonly double[] stackSeconds = new double[rows.Length];

    /// <summary>A row's count of enemies hit.</summary>
    public int Count(int index) => counts[index];

    /// <summary>A row's bonus value: the count at its swap while it runs, else 0.</summary>
    public int Value(int index) => values[index];

    /// <summary>When the next bonus ends.</summary>
    public double Due
    {
        get
        {
            var next = double.PositiveInfinity;
            for (var index = 0; index < rows.Length; index++) { if (values[index] > 0) { next = Math.Min(next, until[index]); } }
            return next;
        }
    }

    /// <summary>Ends every bonus due by this time: its key goes to 0, and its count and list clear.</summary>
    public void Advance(double time)
    {
        for (var index = 0; index < rows.Length; index++)
        {
            if (values[index] == 0 || until[index] > time) { continue; }
            Set(index, 0, until[index]);
            counts[index] = 0;
            hit[index].Clear();
        }
    }

    /// <summary>
    /// A landed hit on an enemy (its place and arrival) by the weapon in hand, whose talents are <paramref name="weapon"/>: each row of one
    /// of them, with no bonus running, counts the enemy if it's new to its list, up to its cap.
    /// </summary>
    public void Hit((int Place, double ArrivedAt) enemy, IReadOnlySet<string>? weapon)
    {
        if (weapon is null) { return; }
        for (var index = 0; index < rows.Length; index++)
        {
            if (values[index] > 0 || counts[index] >= rows[index].Max || !weapon.Contains(rows[index].Talent)) { continue; }
            if (hit[index].Add(enemy)) { counts[index]++; }
        }
    }

    /// <summary>
    /// A swap at this time away from the weapon whose talents are <paramref name="weapon"/>: each row of one of them, with no bonus running
    /// and a count, starts its bonus, holding the count, and its count and list clear. Returns whether any did.
    /// </summary>
    public bool Swap(double at, IReadOnlySet<string>? weapon)
    {
        if (weapon is null) { return false; }
        var started = false;
        for (var index = 0; index < rows.Length; index++)
        {
            if (values[index] > 0 || counts[index] == 0 || !weapon.Contains(rows[index].Talent)) { continue; }
            Set(index, counts[index], at);
            until[index] = at + rows[index].Duration;
            counts[index] = 0;
            hit[index].Clear();
            started = true;
        }
        return started;
    }

    /// <summary>The keys in a state: each bonus's value.</summary>
    public ImmutableDictionary<string, string> Context(ImmutableDictionary<string, string> state)
    {
        for (var index = 0; index < rows.Length; index++) { state = state.SetItem(rows[index].Key, values[index].ToString(CultureInfo.InvariantCulture)); }
        return state;
    }

    /// <summary>Each key's seconds above 0 and its stack-seconds up to this time (the fight's end, or the player's death).</summary>
    public IEnumerable<(string Key, double Seconds, double StackSeconds)> Measure(double end)
    {
        // A bonus running at the end counts up to it.
        for (var index = 0; index < rows.Length; index++) { Set(index, values[index], end); }
        return Enumerable.Range(0, rows.Length).Select(index => (rows[index].Key, onSeconds[index], stackSeconds[index]));
    }

    private void Set(int index, int value, double at)
    {
        if (at > since[index])
        {
            if (values[index] > 0) { onSeconds[index] += at - since[index]; }
            stackSeconds[index] += values[index] * (at - since[index]);
            since[index] = at;
        }
        values[index] = value;
    }
}
