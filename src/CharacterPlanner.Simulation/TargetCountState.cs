using System.Collections.Immutable;
using System.Globalization;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation;

/// <summary>
/// Counts of the enemies targeting the player (ADR 0051: Aegis's Stoic), in a driven fight under enemy fire. Each row's count is recounted
/// every so many seconds from the fight's start; a read takes it as at the last recount at or before the read, and a recount at an event's
/// own time counts after it. The fight notes each change in who is alive and within range as it happens, and each Decoy use's window as it
/// sees it; while a Decoy draws the fire, the enemies target it, so the count goes to the row's Decoy key and the player's is 0.
/// </summary>
internal sealed class TargetCountState
{
    private readonly ImmutableArray<SimTargetCount> rows;
    // Each row's living enemies within its radius, from when, in time order.
    private readonly List<(double At, int Count)>[] living;
    // Each Decoy use's window, by plan index and use time: from its effects' start to its end.
    private readonly Dictionary<(int Index, double Use), (double From, double Until)> drawing = [];

    /// <param name="rows">The rows of the talents the build has.</param>
    /// <param name="start">Each row's living enemies within its radius at the fight's start.</param>
    public TargetCountState(ImmutableArray<SimTargetCount> rows, Func<SimTargetCount, int> start)
    {
        ArgumentNullException.ThrowIfNull(start);
        this.rows = rows;
        living = [.. rows.Select(row => new List<(double, int)> { (0, start(row)) })];
    }

    /// <summary>Who is alive and within each row's radius has changed at <paramref name="at"/>.</summary>
    public void Living(double at, Func<SimTargetCount, int> count)
    {
        ArgumentNullException.ThrowIfNull(count);
        for (var index = 0; index < rows.Length; index++)
        {
            var history = living[index];
            var now = count(rows[index]);
            var (last, was) = history[^1];
            if (now == was) { continue; }
            // A change at the same moment as the last replaces it; time never runs back.
            if (at <= last) { history[^1] = (last, now); }
            else { history.Add((at, now)); }
        }
    }

    /// <summary>A Decoy use is running: from its effects' start until its end, as the fight sees it now (a refresh may lengthen it).</summary>
    public void Drawing(int index, double use, double from, double until) => drawing[(index, use)] = (from, until);

    /// <summary>A Decoy use's health is spent at <paramref name="at"/>: it draws no more.</summary>
    public void Spent(int index, double use, double from, double at) =>
        drawing[(index, use)] = drawing.TryGetValue((index, use), out var window) ? (window.From, Math.Min(window.Until, at)) : (from, at);

    /// <summary>The keys as read at <paramref name="at"/>: each row's count as at its last recount.</summary>
    public ImmutableDictionary<string, string> Context(ImmutableDictionary<string, string> state, double at)
    {
        ArgumentNullException.ThrowIfNull(state);
        for (var index = 0; index < rows.Length; index++)
        {
            var row = rows[index];
            var recount = Math.Floor(at / row.Every + 1e-9) * row.Every;
            var count = 0;
            foreach (var (from, value) in living[index])
            {
                if (from > recount + 1e-9) { break; }
                count = value;
            }
            count = Math.Min(count, row.Max);
            var drawn = drawing.Values.Any(window => window.From <= recount + 1e-9 && recount < window.Until - 1e-9);
            state = state.SetItem(row.Key, (drawn ? 0 : count).ToString(CultureInfo.InvariantCulture));
            if (row.DecoyKey.Length > 0) { state = state.SetItem(row.DecoyKey, (drawn ? count : 0).ToString(CultureInfo.InvariantCulture)); }
        }
        return state;
    }
}
