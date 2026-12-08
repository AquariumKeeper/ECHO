namespace CharacterPlanner.Simulation;

/// <summary>
/// What one enemy holds through a fight (ADR 0011): its pools, the statuses on it and their ticks, the shock credit against its
/// fire, the pellets that landed on it, and the marks and stacks of rules that mean one enemy. What belongs to the player, such as
/// buffs, other stacks and armed counters, stays with the player's own state.
/// </summary>
internal sealed class FightEnemy
{
    private readonly TargetPool? pool;
    private readonly double fullArmor;
    private readonly double fullHealth;

    public FightEnemy(int place, int profile, double? distance, double fullArmor, double fullHealth, double arrivedAt, int attackers, IEnumerable<string> slots, StatusDamageState? dots,
        bool reached = true)
    {
        (Place, Profile, Distance, ArrivedAt, this.fullArmor, this.fullHealth, Dots, Reached) = (place, profile, distance, arrivedAt, fullArmor, fullHealth, dots, reached);
        pool = new(fullArmor, fullHealth);
        Shock = new(attackers);
        PelletHits = slots.ToDictionary(slot => slot, _ => 0, StringComparer.Ordinal);
    }

    private FightEnemy(FightEnemy from)
    {
        (Place, Profile, Distance, ArrivedAt) = (from.Place, from.Profile, from.Distance, from.ArrivedAt);
        Shock = new(1);
        PelletHits = from.PelletHits.Keys.ToDictionary(slot => slot, _ => 0, StringComparer.Ordinal);
    }

    /// <summary>
    /// Nobody, while the player moves from this enemy to another. It reads as dead, so a move runs as the wait between a kill and
    /// the next arrival does.
    /// </summary>
    public static FightEnemy Between(FightEnemy from) => new(from);

    /// <summary>This enemy's place in the fight's order.</summary>
    public int Place { get; }

    /// <summary>Its target profile in a sequence, or -1 without one.</summary>
    public int Profile { get; }

    public double? Distance { get; }

    /// <summary>
    /// When the player first reached it, which time to kill counts from. For one a blast made before the player came (ADR 0013), when
    /// it was made, until the player reaches it.
    /// </summary>
    public double ArrivedAt { get; private set; }

    /// <summary>Whether the player has reached it; false for one a blast made while it waited.</summary>
    public bool Reached { get; private set; }

    /// <summary>The player reaches it: time to kill counts from now, unless it was reached before.</summary>
    public void Reach(double at)
    {
        if (Reached) { return; }
        (ArrivedAt, Reached) = (at, true);
    }

    /// <summary>Whether this is <see cref="Between"/>'s nobody rather than an enemy.</summary>
    public bool Placeholder => pool is null;

    public ShockFireState Shock { get; }
    public TargetStatuses Statuses { get; } = new();
    public EnemyMarks Marks { get; } = new();
    public StatusDamageState? Dots { get; }
    public Dictionary<string, int> PelletHits { get; }
    /// <summary>When each skill's damage last reached this enemy (ADR 0052: Camaraderie's contributors).</summary>
    public Dictionary<string, double> SkillsReached { get; } = new(StringComparer.Ordinal);
    public double Armor => pool?.Armor ?? 0;
    /// <summary>Its maximum armor and health, as it arrived (ADR 0041: Full Flag's size).</summary>
    public double FullArmor => fullArmor;
    public double FullHealth => fullHealth;
    public double Health => pool?.Health ?? 0;
    public bool Dead => pool?.Dead ?? true;
    /// <summary>Whether the enemy has lost health (ADR 0029: The Howl's outright kill needs it).</summary>
    public bool HealthBelowFull => pool is not null && pool.Health < fullHealth;
    /// <summary>Kills the enemy outright, returning the armor and health it had left.</summary>
    public double Finish() => Apply(double.MaxValue, 1, 1);
    public double Apply(double raw, double armorFactor, double healthFactor) => pool?.Apply(raw, armorFactor, healthFactor) ?? 0;
    public double RemainingPercent() => pool?.RemainingPercent(fullArmor, fullHealth) ?? 0;
}
