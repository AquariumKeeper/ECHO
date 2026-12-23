namespace CharacterPlanner.Simulation;

/// <summary>An explosion to come from a skill's use (ADR 0067): its row, the skill's plan, the use, and the damage read as the skill was used.</summary>
internal sealed record SkillExplosion(double At, int Row, int Plan, double Use, double Amount, bool Repeat);

/// <summary>
/// The explosions still to come from thrown skills, in one fight (ADR 0067: Explosive Delivery), in the order they're due, and how long each
/// row's lockout lasts.
/// </summary>
internal sealed class SkillExplosionState(int rows)
{
    private readonly PriorityQueue<SkillExplosion, (double At, int Order)> pending = new();
    private readonly double[] lockedUntil = new double[rows];
    private int order;

    /// <summary>When the next explosion goes off.</summary>
    public double Due => pending.TryPeek(out var next, out _) ? next.At : double.PositiveInfinity;

    public void Add(SkillExplosion explosion) => pending.Enqueue(explosion, (explosion.At, order++));

    /// <summary>Whether a use of one of the row's locked skills sets off nothing; otherwise the lockout starts.</summary>
    public bool Locked(int row, double at, double seconds)
    {
        if (at < lockedUntil[row]) { return true; }
        lockedUntil[row] = at + seconds;
        return false;
    }

    /// <summary>The next explosion due by this time, taken; null with none.</summary>
    public SkillExplosion? Take(double time) => Due <= time ? pending.Dequeue() : null;
}
