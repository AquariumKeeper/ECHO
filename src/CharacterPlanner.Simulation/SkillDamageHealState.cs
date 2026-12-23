using System.Collections.Immutable;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation;

/// <summary>
/// The heals from skill damage waiting to land, in one fight (ADR 0068: Anomaly; see <see cref="SimSkillDamageHeal"/>). A heal lands at once,
/// a hair after the damage, with the fight's other events then. The state keeps the skills' uses, for when an agent's damage starts to heal.
/// </summary>
internal sealed class SkillDamageHealState(ImmutableArray<SimSkillDamageHeal> rows)
{
    // Continuous damage's times are sums of tenths, so a heal waits a hair, as the repairs from skill damage do, and a use's delay that ends
    // at a moment counts the damage there.
    private const double Slack = 1e-9;
    private readonly List<double> uses = [];
    private readonly List<(double At, double Amount)> pending = [];

    public ImmutableArray<SimSkillDamageHeal> Rows { get; } = rows;

    /// <summary>When the next heal lands: a hair after the earliest damage waiting.</summary>
    public double Due => pending.Count == 0 ? double.PositiveInfinity : pending.Min(entry => entry.At) + Slack;

    /// <summary>A skill was used now: either skill's use starts the agents' delay.</summary>
    public void Used(double at) => uses.Add(at);

    /// <summary>
    /// The share of a skill's damage, dealt from <paramref name="from"/> to <paramref name="to"/> (the same moment for an impact) by the use
    /// made at <paramref name="deployed"/>, that a row heals from: none for a skill it leaves out, all for another that isn't an agent's, and
    /// for an agent's, the part from the row's delay after the first use made while that agent was out or up to the delay before it came out.
    /// </summary>
    public double Counted(int row, string skill, double deployed, double from, double to)
    {
        var rule = Rows[row];
        if (rule.Except.Contains(skill)) { return 0; }
        if (!rule.Agents.Contains(skill)) { return 1; }
        var first = uses.FindIndex(at => at >= deployed - rule.AgentDelay - Slack);
        if (first < 0) { return 0; }
        var healing = uses[first] + rule.AgentDelay;
        if (to <= from) { return to + Slack >= healing ? 1 : 0; }
        return Math.Clamp((to - Math.Max(from, healing)) / (to - from), 0, 1);
    }

    /// <summary>A heal from damage dealt now.</summary>
    public void Add(double amount, double at)
    {
        if (amount > 0) { pending.Add((at, amount)); }
    }

    /// <summary>Gives up the heals due by this time, summed.</summary>
    public double Take(double time)
    {
        var total = 0.0;
        foreach (var (at, amount) in pending) { if (at + Slack <= time) { total += amount; } }
        pending.RemoveAll(entry => entry.At + Slack <= time);
        return Math.Min(double.MaxValue, total);
    }
}
