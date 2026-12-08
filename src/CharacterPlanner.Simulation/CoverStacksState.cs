using System.Collections.Immutable;
using System.Globalization;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation;

/// <summary>
/// The open cover cycle's clock in one fight (ADR 0049): its phase boundaries, and the counts that step with its phases (see
/// <see cref="SimCoverStacks"/>). Each phase steps once a second from its start, the first step at 1 s, a step due at the phase's end
/// (within <see cref="Slack"/>) taken before the move. A boundary is due too, so the fight's state follows the cover there.
/// </summary>
/// <param name="rows">Each count's row and its stats as the fight starts: gain, cap, loss, spend and repair a stack.</param>
internal sealed class CoverStacksState(CoverCycle cycle, ImmutableArray<(SimCoverStacks Row, double Gain, double Max, double Loss, double Spend, double Repair)> rows)
{
    /// <summary>How far past a phase's end a step still counts as due at it.</summary>
    public const double Slack = 1e-9;

    private readonly double[] counts = new double[rows.Length];
    private bool behind = cycle.Behind(0);
    private double phaseStart;
    private double phaseEnd = PhaseEnd(cycle, 0);
    private double nextStep = 1;

    public ImmutableArray<(SimCoverStacks Row, double Gain, double Max, double Loss, double Spend, double Repair)> Rows => rows;

    /// <summary>A count by its row's index.</summary>
    public double Count(int index) => counts[index];

    /// <summary>When the next step or boundary is due. With no counts only the boundaries are.</summary>
    public double Due => rows.Length > 0 && nextStep <= phaseEnd + Slack ? Math.Min(nextStep, phaseEnd) : phaseEnd;

    /// <summary>
    /// Takes every step and boundary due by this time. A step while the player is down changes nothing. Returns the share of max armor the
    /// spends repair.
    /// </summary>
    public double Advance(double time, bool downed)
    {
        var repair = 0d;
        while (Due <= time)
        {
            if (rows.Length > 0 && nextStep <= phaseEnd + Slack)
            {
                if (!downed) { repair += Step(); }
                nextStep++;
                continue;
            }
            phaseStart = phaseEnd;
            behind = cycle.Behind(phaseStart);
            phaseEnd = PhaseEnd(cycle, phaseStart);
            nextStep = phaseStart + 1;
        }
        return repair;
    }

    /// <summary>
    /// The player getting up at this time, having gone down at another. What was due before it passed with nothing stepping; if the phase moved
    /// on meanwhile, getting up is a move, so its first step is a second later (ADR 0049: the timers restart at each move).
    /// </summary>
    public void GotUp(double at, double since)
    {
        while (Due < at) { Advance(Due, downed: true); }
        if (phaseStart > since) { nextStep = at + 1; }
    }

    /// <summary>The counts' keys, and the open key while the player is in the open, in a state at this time.</summary>
    public ImmutableDictionary<string, string> Context(ImmutableDictionary<string, string> state, double at)
    {
        var open = !cycle.Behind(at);
        for (var index = 0; index < rows.Length; index++)
        {
            var row = rows[index].Row;
            state = state.SetItem(row.Key, counts[index].ToString(CultureInfo.InvariantCulture));
            if (row.OpenKey.Length > 0) { state = open ? state.SetItem(row.OpenKey, "true") : state.Remove(row.OpenKey); }
        }
        return state;
    }

    private double Step()
    {
        var repair = 0d;
        for (var index = 0; index < rows.Length; index++)
        {
            var (row, gain, max, loss, spend, perStack) = rows[index];
            if (behind == (row.GainIn == SimCoverStacks.Cover))
            {
                counts[index] = Math.Min(counts[index] + gain, max);
                continue;
            }
            if (loss > 0) { counts[index] = Math.Max(counts[index] - loss, 0); }
            if (spend > 0)
            {
                var spent = Math.Min(counts[index], spend);
                counts[index] -= spent;
                repair += spent * perStack;
            }
        }
        return repair;
    }

    // The end of the phase a time starts: the next cover boundary after it.
    private static double PhaseEnd(CoverCycle cycle, double start)
    {
        var index = cycle.Index(start);
        return cycle.Behind(start) ? cycle.PeekStart(index + 1) : cycle.CoverStart(index);
    }
}
