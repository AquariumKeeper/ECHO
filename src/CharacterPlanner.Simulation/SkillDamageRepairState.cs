using System.Collections.Immutable;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation;

/// <summary>
/// The skill damage gathered for armor repairs, in one fight (ADR 0066: Return to Sender; see <see cref="SimSkillDamageRepair"/>). Each row
/// gathers the damage of skills it doesn't leave out, and gives it up at its next tick, every so many seconds from the fight's start.
/// </summary>
internal sealed class SkillDamageRepairState
{
    // Continuous damage's times are sums of tenths, so a batch due with a tick can land a hair after it. A tick waits that long for it.
    private const double Slack = 1e-9;
    private readonly ImmutableArray<SimSkillDamageRepair> rows;
    private readonly double[] gathered;
    // Each row's next tick with damage to repair from, and its last one taken, as counts of its interval.
    private readonly long[] next;
    private readonly long[] taken;

    public SkillDamageRepairState(ImmutableArray<SimSkillDamageRepair> rows)
    {
        this.rows = rows;
        gathered = new double[rows.Length];
        next = new long[rows.Length];
        taken = new long[rows.Length];
    }

    /// <summary>When the next repair is due: the tick after the damage that waits for one.</summary>
    public double Due
    {
        get
        {
            var due = double.PositiveInfinity;
            for (var index = 0; index < rows.Length; index++) { due = Math.Min(due, TickAt(index)); }
            return due;
        }
    }

    /// <summary>A skill's hit dealt this much: it waits for the tick at or after this time, one not taken yet.</summary>
    public void Add(string skill, double dealt, double at)
    {
        if (dealt <= 0) { return; }
        for (var index = 0; index < rows.Length; index++)
        {
            if (rows[index].Except.Contains(skill)) { continue; }
            if (gathered[index] == 0)
            { next[index] = Math.Max(taken[index] + 1, (long)Math.Ceiling((at - Slack / 2) / rows[index].Every)); }
            gathered[index] += dealt;
        }
    }

    /// <summary>Gives up what gathered for every tick due by this time, by its row's index.</summary>
    public ImmutableArray<(int Row, double Damage)> Take(double time)
    {
        var due = ImmutableArray.CreateBuilder<(int, double)>();
        for (var index = 0; index < rows.Length; index++)
        {
            if (TickAt(index) > time) { continue; }
            due.Add((index, gathered[index]));
            gathered[index] = 0;
            taken[index] = next[index];
        }
        return due.ToImmutable();
    }

    // The count times the interval, so the times don't drift.
    private double TickAt(int index) => gathered[index] == 0 ? double.PositiveInfinity : next[index] * rows[index].Every + Slack;
}
