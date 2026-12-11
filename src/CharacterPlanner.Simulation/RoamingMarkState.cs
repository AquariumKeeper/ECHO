using System.Collections.Immutable;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation;

/// <summary>
/// A talent's mark on an enemy in reach (ADR 0061 stage 3c: Agonizing Bite), as <see cref="SimRoamingMark"/> describes: a search from the fight's
/// start, a mark the player's next bullet hit on that enemy consumes as a forced critical hit, a run of forced critical hits after it, and the
/// search again as they end, or soon after a reload, a death elsewhere or a down takes the mark off. Enemies don't move in fights, so the source's
/// drop beyond 50 m never comes. Calls come in time order; each first runs the searches due by then.
/// </summary>
internal sealed class RoamingMarkState
{
    private readonly SimRoamingMark row;
    private readonly Func<double> roll;
    // When the next search runs: +Infinity while a mark is on or the player is down.
    private double nextSearch;
    private int? marked;
    private int? lastMarked;
    // The last marked was the only one in reach, and its wait has run: it can be marked again.
    private bool waited;
    private double markedSince;
    // The run of critical hits: from the consuming shot (which it doesn't reach) to its end.
    private double critsFrom = double.NaN;
    private double critsUntil = double.NaN;
    private bool down;
    private double markSeconds;
    private double critSeconds;
    private double clock;

    public RoamingMarkState(SimRoamingMark row, Func<double> roll)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(roll);
        (this.row, this.roll) = (row, roll);
        // The source's first search comes 0.2 s after its start.
        nextSearch = row.RemoveDelay;
    }

    /// <summary>The living enemies a search can mark, by place and distance, at a time; the simulator sets it once the fight's enemies are known.</summary>
    public Func<double, IEnumerable<(int Place, double Distance)>>? Candidates { get; set; }

    /// <summary>The enemy marked now, if any; a read.</summary>
    public int? Marked => marked;

    /// <summary>Runs the searches due by this time, each against the enemies then (the simulator settles them before the enemies change);
    /// returns the time, or the latest seen if it's earlier.</summary>
    public double Advance(double time)
    {
        if (!double.IsFinite(time)) { throw new ArgumentOutOfRangeException(nameof(time), "A roaming mark's time must be finite"); }
        time = Math.Max(time, clock);
        while (nextSearch <= time) { Search(nextSearch); }
        return clock = time;
    }

    /// <summary>Runs the searches due before this time, against the enemies as they were: called before the enemies change (an arrival).</summary>
    public void Settle(double time)
    {
        while (nextSearch < time) { Search(nextSearch); }
    }

    private void Search(double at)
    {
        var all = (Candidates ?? throw new InvalidOperationException("A roaming mark needs its candidates"))(at).ToArray();
        var near = all.Where(enemy => enemy.Distance <= row.Near).Select(enemy => enemy.Place).ToArray();
        // Two or more near: a random one of them; otherwise the closest in the far reach (the first place on a tie). Either way the last
        // marked is skipped while another qualifies.
        var random = near.Length >= 2;
        int[] reach = random ? near : [.. all.Where(enemy => enemy.Distance <= row.Far).OrderBy(enemy => enemy.Distance).ThenBy(enemy => enemy.Place).Select(enemy => enemy.Place)];
        if (reach.Length == 0)
        {
            nextSearch = at + row.Retry;
            return;
        }
        var others = reach.Where(place => place != lastMarked).ToArray();
        int pick;
        if (others.Length == 0)
        {
            // The last marked alone: marked again after a wait.
            if (!waited)
            {
                waited = true;
                nextSearch = at + row.SameDelay;
                return;
            }
            pick = reach[0];
        }
        else { pick = random && others.Length > 1 ? others[Draw(others.Length)] : others[0]; }
        waited = false;
        (marked, lastMarked, markedSince, nextSearch) = (pick, pick, at, double.PositiveInfinity);
    }

    private int Draw(int count) => Math.Min(count - 1, (int)(roll() * count));

    /// <summary>
    /// A bullet hit landing on the enemy at <paramref name="place"/> (a living one): true when it's the marked enemy, whose mark it consumes, so
    /// the hit is a forced critical hit times the factor; the run of critical hits then starts after this shot.
    /// </summary>
    public bool Consume(int place, double time)
    {
        time = Advance(time);
        if (marked != place) { return false; }
        markSeconds += time - markedSince;
        marked = null;
        (critsFrom, critsUntil) = (time, time + row.CritSeconds);
        critSeconds += row.CritSeconds;
        nextSearch = critsUntil;
        return true;
    }

    /// <summary>Whether a bullet hit at this time is forced critical: within the run, after the shot that started it.</summary>
    public bool Crits(double time) => time > critsFrom && time < critsUntil;

    /// <summary>A reload starts: a mark goes, and the search runs after the removal's delay.</summary>
    public void Reload(double time) => Remove(time);

    /// <summary>The enemy at <paramref name="place"/> died: its mark, unless a hit consumed it first, goes as a reload's does.</summary>
    public void Died(int place, double time)
    {
        time = Advance(time);
        if (marked == place) { Remove(time); }
    }

    /// <summary>The player goes down: a mark goes, and no search runs until they're up.</summary>
    public void Down(double time)
    {
        time = Advance(time);
        Remove(time);
        down = true;
        nextSearch = double.PositiveInfinity;
    }

    /// <summary>The player is up again: the search runs at once, where the source polls every half second.</summary>
    public void Up(double time)
    {
        time = Advance(time);
        if (!down) { return; }
        down = false;
        if (marked is null && !(time < critsUntil)) { nextSearch = time; }
        else if (marked is null) { nextSearch = critsUntil; }
        Advance(time);
    }

    private void Remove(double time)
    {
        time = Advance(time);
        if (marked is null) { return; }
        markSeconds += time - markedSince;
        marked = null;
        if (!down) { nextSearch = time + row.RemoveDelay; }
    }

    /// <summary>The player's state: the mark's key off (only the factor reads it), the critical hits' key on while they run (after the consuming
    /// shot, as <see cref="Crits"/>).</summary>
    public ImmutableDictionary<string, string> Context(ImmutableDictionary<string, string> state, double time)
    {
        ArgumentNullException.ThrowIfNull(state);
        state = state.Remove(row.Key);
        return Crits(time) ? state.SetItem(row.CritKey, "true") : state.Remove(row.CritKey);
    }

    /// <summary>How long a mark was on, and the critical hits ran, up to the fight's end (the searches due by then run first).</summary>
    public (double Mark, double Crits) Seconds(double end)
    {
        Advance(end);
        var mark = markSeconds + (marked is null ? 0 : Math.Max(0, end - markedSince));
        var crits = critSeconds - (double.IsNaN(critsUntil) ? 0 : Math.Max(0, critsUntil - Math.Max(end, critsFrom)));
        return (mark, crits);
    }
}
