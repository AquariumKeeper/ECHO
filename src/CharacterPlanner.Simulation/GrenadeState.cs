using System.Collections.Immutable;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation;

/// <summary>
/// A grenade's burst to come (ADR 0077): when, the place it was thrown at and where that stood on the enemies' line, and its damage read as
/// the throw ended.
/// </summary>
internal sealed record GrenadeBurst(double At, int Place, double Position, double Amount);

/// <summary>
/// A second hit to come from a burst (ADR 0077 stage 3: Hoarder), or a blast around another enemy (stage 4: Fireworks Show): when, on which
/// enemy (null: the dummy), and for how much before armor and the enemy's damage-taken factors; a blast's is its centre's.
/// </summary>
internal sealed record GrenadeExtraHit(double At, FightEnemy? Enemy, double Amount, bool Firework, GrenadeSpot? Spot = null);

/// <summary>
/// Where a mini grenade bursts (ADR 0078 stage 7): the place its grenade was thrown at, how far along the enemies' line, and how far off it.
/// </summary>
internal sealed record GrenadeSpot(int Place, double Position, double Off);

/// <summary>
/// A fight's grenades (ADR 0077): how many are left, the throw under way, when the next can start, the bursts and second hits to come in the
/// order they're due, and the talents' refills (stage 3). A grenade is spent as its throw ends, so a throw cut short by going down spends
/// nothing and bursts nowhere. No refill takes the count above the fight's capacity; one that would is lost.
/// </summary>
internal sealed class GrenadeState
{
    private readonly SimGrenade grenade;
    private readonly int capacity;
    private readonly PriorityQueue<GrenadeBurst, (double At, int Order)> pending = new();
    private readonly PriorityQueue<GrenadeExtraHit, (double At, int Order)> extra = new();
    private readonly ImmutableArray<SimGrenadeRefill> refills;
    // Each refill row's next time: on time, when it comes (infinity: not running); on a throw or a kill, when its lockout ends.
    private readonly double[] next;
    private int order;
    private int left;
    private double readyAt;
    private double started;
    private int place;
    private double position;

    public GrenadeState(SimGrenade grenade, int capacity, ImmutableArray<SimGrenadeRefill> refills)
    {
        (this.grenade, this.capacity, this.refills, left) = (grenade, capacity, refills, capacity);
        next = [.. refills.Select(row => row.On == SimGrenadeRefill.Time ? double.PositiveInfinity : 0)];
        Wind(0);
    }

    /// <summary>When the throw under way ends, or null with none.</summary>
    public double? Ends { get; private set; }

    /// <summary>The grenades thrown so far.</summary>
    public int Thrown { get; private set; }

    /// <summary>The grenades the talents gave back so far.</summary>
    public int Refilled { get; private set; }

    /// <summary>The grenades left.</summary>
    public int Left => left;

    /// <summary>When the next burst comes.</summary>
    public double BurstDue => pending.TryPeek(out var burst, out _) ? burst.At : double.PositiveInfinity;

    /// <summary>When the next second hit comes.</summary>
    public double ExtraDue => extra.TryPeek(out var hit, out _) ? hit.At : double.PositiveInfinity;

    /// <summary>When the next refill on time comes.</summary>
    public double RefillDue
    {
        get
        {
            var due = double.PositiveInfinity;
            for (var i = 0; i < refills.Length; i++) { if (refills[i].On == SimGrenadeRefill.Time) { due = Math.Min(due, next[i]); } }
            return due;
        }
    }

    /// <summary>When anything comes next: a refill, a burst or a second hit.</summary>
    public double Due => Math.Min(RefillDue, Math.Min(BurstDue, ExtraDue));

    /// <summary>Whether a throw can start now: a grenade left, none under way, and the last one's wait over.</summary>
    public bool Ready(double time) => left > 0 && Ends is null && time >= readyAt;

    /// <summary>
    /// Starts a throw at the enemy in this place, standing at this position on the line, returning when it ends. The wait for the next starts
    /// now, even if going down stops this one.
    /// </summary>
    public double Start(double time, int at, double metres)
    {
        (place, position, started) = (at, metres, time);
        readyAt = time + grenade.Ready;
        Ends = time + grenade.Throw;
        return Ends.Value;
    }

    /// <summary>
    /// Ends the throw under way, spending its grenade: it bursts after the fuse, for this damage. A refill on the throw then gives it back, if
    /// its lockout from the last it gave has passed by the throw's start. Returns the grenades given back.
    /// </summary>
    public int Finish(double time, double amount)
    {
        Ends = null;
        left--;
        Thrown++;
        var at = time + grenade.Fuse;
        pending.Enqueue(new(at, place, position, amount), (at, order++));
        var back = Give(SimGrenadeRefill.Throw, started);
        Wind(time);
        return back;
    }

    /// <summary>
    /// A grenade killed an enemy: each refill on a kill whose lockout has passed gives one back, and starts its lockout only if one came back.
    /// Returns the grenades given back.
    /// </summary>
    public int Killed(double time)
    {
        var back = Give(SimGrenadeRefill.Kill, time);
        Wind(time);
        return back;
    }

    /// <summary>Gives back each refill on time due by now, winding it again while the count stays below its line. Returns the grenades given back.</summary>
    public int Refill(double time)
    {
        var back = 0;
        for (var i = 0; i < refills.Length; i++)
        {
            if (refills[i].On != SimGrenadeRefill.Time || next[i] > time) { continue; }
            next[i] = double.PositiveInfinity;
            back += Back();
        }
        Wind(time);
        return back;
    }

    /// <summary>Stops a throw under way without spending its grenade (the player went down). Returns whether there was one.</summary>
    public bool Cancel()
    {
        var under = Ends is not null;
        Ends = null;
        return under;
    }

    /// <summary>The next burst due by this time, taken; null with none.</summary>
    public GrenadeBurst? Take(double time) => BurstDue <= time ? pending.Dequeue() : null;

    /// <summary>A second hit, or a blast around another enemy, to come.</summary>
    public void Echo(double at, FightEnemy? enemy, double amount, bool firework = false) => extra.Enqueue(new(at, enemy, amount, firework), (at, order++));

    /// <summary>A mini grenade to come, for this damage at its centre.</summary>
    public void Mini(double at, GrenadeSpot spot, double amount) => extra.Enqueue(new(at, null, amount, Firework: false, spot), (at, order++));

    /// <summary>The next second hit due by this time, taken; null with none.</summary>
    public GrenadeExtraHit? TakeExtra(double time) => ExtraDue <= time ? extra.Dequeue() : null;

    private int Give(string on, double time)
    {
        var back = 0;
        for (var i = 0; i < refills.Length; i++)
        {
            if (refills[i].On != on || time < next[i] || Back() == 0) { continue; }
            next[i] = time + refills[i].Lockout;
            back++;
        }
        return back;
    }

    private int Back()
    {
        if (left >= capacity) { return 0; }
        left++;
        Refilled++;
        return 1;
    }

    // Each refill on time runs while the count is below its line, from when it fell below, and stops once it's back up.
    private void Wind(double time)
    {
        for (var i = 0; i < refills.Length; i++)
        {
            if (refills[i].On != SimGrenadeRefill.Time) { continue; }
            if (left >= refills[i].Below) { next[i] = double.PositiveInfinity; }
            else if (double.IsPositiveInfinity(next[i])) { next[i] = time + refills[i].Every; }
        }
    }
}
