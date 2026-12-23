using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation;

/// <summary>
/// Damage held back from the player in one fight (ADR 0079: Tenacity). See <see cref="SimDamageDelay"/> for the rules; this keeps the share, and
/// while the time runs, what is held and the kills meanwhile.
/// </summary>
internal sealed class DamageDelayState(SimDamageDelay row)
{
    private double share = row.Base;
    private double? startedAt;
    private double held;
    private int kills;

    public SimDamageDelay Row { get; } = row;
    /// <summary>When what's held lands, or null while nothing runs.</summary>
    public double? Due => startedAt + Row.Seconds;
    /// <summary>The fight's totals: seconds running, damage held back, and what kills took off it.</summary>
    public double Seconds { get; private set; }
    public double Held { get; private set; }
    public double Removed { get; private set; }

    /// <summary>Bullets of the talent's weapon landed on a living enemy.</summary>
    public void Landed(long body, long head) => share = Math.Min(Row.Max, share + body * Row.BodyShot + head * Row.Headshot);

    /// <summary>The talent's weapon starts a reload.</summary>
    public void Reload() => share = Math.Max(Row.Base, share * (1 - Row.ReloadCut));

    /// <summary>A headshot kill with the talent's weapon, once its own kill has counted: it starts the time, unless it's running.</summary>
    public void Start(double at)
    {
        if (startedAt is null) { (startedAt, held, kills) = (at, 0, 0); }
    }

    /// <summary>A kill with talent credit.</summary>
    public void Kill(double at)
    {
        if (at < Due && kills < Row.Kills) { kills++; }
    }

    /// <summary>The damage reaching the player now, of <paramref name="amount"/>: the rest is held back.</summary>
    public double Take(double amount, double at)
    {
        if (!(at < Due)) { return amount; }
        var kept = amount * share;
        held += kept;
        Held += kept;
        if (!double.IsFinite(Held)) { throw new SimulationException("damage-overflow", "Delayed damage overflowed"); }
        return amount - kept;
    }

    /// <summary>The time ends: what's left to land. The share starts again from the base.</summary>
    public double End(double at)
    {
        var left = held - held * kills / Row.Kills;
        Stop(at);
        return left;
    }

    /// <summary>The player went down, or the fight ended: what's held is gone, less what kills had taken off it, and nothing lands. The share is the base again.</summary>
    public void Stop(double at)
    {
        Removed += held * kills / Row.Kills;
        if (startedAt is { } since) { Seconds += Math.Max(0, Math.Min(at, since + Row.Seconds) - since); }
        (startedAt, held, kills, share) = (null, 0, 0, Row.Base);
    }
}
