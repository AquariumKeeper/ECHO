using System.Collections.Immutable;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation;

/// <summary>
/// A talent's pool of empowered hits in one fight (ADR 0048: Aces &amp; Eights' Dead Man's Hand). See <see cref="SimPool"/> for the rules; this
/// keeps the count, whether the next count is the uncounted reset, the shots left, when the timer ends, and how long the key has been on.
/// </summary>
/// <param name="hands">Each roll's weight and its shots, read as the fight starts and capped at the pool's cap.</param>
/// <param name="roll">The fight's own stream for the pool's draws, a value in [0, 1) each call.</param>
internal sealed class CardPoolState(SimPool pool, ImmutableArray<(double Weight, int Shots)> hands, Func<double> roll)
{
    private int count;
    private bool skip;
    private int shots;
    private double until = double.NegativeInfinity;
    private double onSince = double.NaN;
    private double seconds;

    public int Shots => shots;
    public int Count => count;

    /// <summary>Whether the pool holds at this time: shots left and the timer running.</summary>
    public bool On(double time) => shots > 0 && time < until;

    /// <summary>The pool's key in a state: on while the pool holds, otherwise off (the user's setting too).</summary>
    public ImmutableDictionary<string, string> Context(ImmutableDictionary<string, string> state, double time) =>
        On(time) ? state.SetItem(pool.Key, "true") : state.Remove(pool.Key);

    /// <summary>
    /// A landed hit with the pool's weapons at this time: it spends one if the pool holds, then counts, a headshot twice. The count reaching the
    /// pool's rolls one hand into the pool and restarts the timer.
    /// </summary>
    public void Hit(double time, bool headshot)
    {
        Expire(time);
        if (shots > 0)
        {
            shots--;
            if (shots == 0) { Close(time); }
        }
        for (var run = headshot ? 2 : 1; run > 0; run--)
        {
            if (skip)
            {
                skip = false;
                count = 0;
                continue;
            }
            if (++count < pool.Count) { continue; }
            Grant(time);
        }
    }

    /// <summary>How long the key has been on up to this time (the fight's end, or the player going down).</summary>
    public double Seconds(double end)
    {
        Expire(end);
        return seconds + (shots > 0 && !double.IsNaN(onSince) ? Math.Max(0, Math.Min(end, until) - onSince) : 0);
    }

    private void Grant(double time)
    {
        count = 0;
        skip = pool.SkipAfterGrant;
        var draw = roll();
        var added = 0;
        foreach (var (weight, handShots) in hands)
        {
            if (draw < weight)
            {
                added = handShots;
                break;
            }
            draw -= weight;
        }
        if (added == 0 && shots == 0) { return; }
        if (shots == 0) { onSince = time; }
        shots = Math.Min(pool.Max, shots + added);
        until = time + pool.Duration;
    }

    // The timer's end empties the pool.
    private void Expire(double time)
    {
        if (shots == 0 || time < until) { return; }
        shots = 0;
        Close(until);
    }

    private void Close(double time)
    {
        if (!double.IsNaN(onSince)) { seconds += Math.Max(0, time - onSince); }
        onSince = double.NaN;
    }
}
