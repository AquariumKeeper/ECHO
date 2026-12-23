using System.Collections.Immutable;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation;

/// <summary>
/// Talents' cycles of statuses on enemies in one fight (ADR 0079: Septic Shock). See <see cref="SimStatusCycle"/> for the rules; this keeps each
/// enemy's count, the share of pellets its cycle's first hitting shot landed, when the cycle ends, and since when it holds the key.
/// </summary>
internal sealed class StatusCycleState
{
    private sealed class Cycle
    {
        public int Hits { get; set; }
        public double Share { get; set; }
        public double EndsAt { get; set; } = double.NegativeInfinity;
        /// <summary>Since when this cycle holds the key; infinity before its hit.</summary>
        public double HeldSince { get; set; } = double.PositiveInfinity;
        /// <summary>The time the cycle before held it, for a stretch reaching back past this one's start.</summary>
        public (double From, double To) Before { get; set; } = (double.PositiveInfinity, double.NegativeInfinity);
    }

    private readonly ImmutableArray<SimStatusCycle> rows;
    private readonly Dictionary<(FightEnemy Enemy, int Row), Cycle> cycles = [];
    private readonly double[] seconds;
    // The enemy whose keys' time counts, as buffs' does: the one being shot, from when it was last measured; null once it died.
    private FightEnemy? measured;
    private double measuredAt;

    public StatusCycleState(ImmutableArray<SimStatusCycle> rows)
    {
        this.rows = rows;
        seconds = new double[rows.Length];
    }

    /// <summary>Whether <paramref name="key"/> is a cycle's key.</summary>
    public bool Drives(string key) => rows.Any(row => row.Key == key);

    /// <summary>
    /// A shot of the row's weapon landed <paramref name="pellets"/> on this living enemy. Returns the status it puts on, and for how long before the
    /// player's bonuses, or null.
    /// </summary>
    public (string Status, double Duration)? Hit(int row, FightEnemy enemy, int pellets, double time)
    {
        ArgumentNullException.ThrowIfNull(enemy);
        ArgumentOutOfRangeException.ThrowIfLessThan(pellets, 1);
        Settle(time);
        var rule = rows[row];
        if (!cycles.TryGetValue((enemy, row), out var cycle)) { cycles[(enemy, row)] = cycle = new(); }
        if (!(time < cycle.EndsAt))
        {
            if (double.IsFinite(cycle.HeldSince)) { cycle.Before = (cycle.HeldSince, cycle.EndsAt); }
            (cycle.Hits, cycle.Share, cycle.HeldSince) = (0, Math.Min(1, (double)pellets / rule.Pellets), double.PositiveInfinity);
        }
        // Past the last hit that counts, nothing changes until the cycle ends.
        if (cycle.Hits >= rule.LastHit) { return null; }
        cycle.Hits++;
        cycle.EndsAt = time + rule.Seconds;
        if (cycle.Hits == rule.KeyHit) { cycle.HeldSince = time; }
        foreach (var step in rule.Steps)
        {
            if (step.Hit == cycle.Hits) { return (step.Status, step.Base + step.Scaled * cycle.Share); }
        }
        return null;
    }

    /// <summary>Whether this enemy holds the key at this time.</summary>
    public bool Holds(string key, FightEnemy enemy, double time) =>
        Find(key, enemy) is { } cycle && time >= cycle.HeldSince && time < cycle.EndsAt;

    /// <summary>How much of [<paramref name="from"/>, <paramref name="to"/>) this enemy holds the key.</summary>
    public double OnSpan(string key, FightEnemy enemy, double from, double to) => Find(key, enemy) is { } cycle ? Span(cycle, from, to) : 0;

    /// <summary>The player's state now follows this enemy, so its keys' time counts from here.</summary>
    public void Hold(FightEnemy enemy, double at)
    {
        Settle(at);
        measured = enemy;
    }

    /// <summary>The enemy followed died: what it held ends.</summary>
    public void Died(double at)
    {
        Settle(at);
        if (measured is null) { return; }
        for (var row = 0; row < rows.Length; row++) { cycles.Remove((measured, row)); }
        measured = null;
    }

    /// <summary>Each key and how long the enemy being shot held it, up to <paramref name="end"/>.</summary>
    public IEnumerable<(string Key, double Seconds)> Measure(double end)
    {
        Settle(end);
        return rows.Select((row, index) => (row.Key, seconds[index]));
    }

    private void Settle(double at)
    {
        if (!(at > measuredAt)) { return; }
        for (var row = 0; measured is not null && row < rows.Length; row++)
        {
            if (cycles.TryGetValue((measured, row), out var cycle)) { seconds[row] += Span(cycle, measuredAt, at); }
        }
        measuredAt = at;
    }

    private Cycle? Find(string key, FightEnemy enemy)
    {
        for (var row = 0; row < rows.Length; row++) { if (rows[row].Key == key) { return cycles.GetValueOrDefault((enemy, row)); } }
        return null;
    }

    private static double Span(Cycle cycle, double from, double to) =>
        Math.Max(0, Math.Min(to, cycle.EndsAt) - Math.Max(from, cycle.HeldSince)) + Math.Max(0, Math.Min(to, cycle.Before.To) - Math.Max(from, cycle.Before.From));
}
