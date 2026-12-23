namespace CharacterPlanner.Simulation;

public sealed record IncomingHit(double DamageTaken, double BonusArmorDamage, double ArmorDamage, double HealthDamage,
    bool ArmorBroken, bool Downed)
{
    public double ArmorRepaired { get; init; }
}
public sealed record IncomingRepair(double Armor, double Health);

/// <summary>
/// Player pools for incoming damage. Mitigation is supplied by Core before applying a hit. Bonus armor is the fight state's
/// amount plus timed grants (temporary armor) and lasting bonus armor (ADR 0021), all spent before armor: grants first, soonest to
/// lapse first, then the lasting amount, then the state's, which lapses only when the state changes (ADR 0020). A grant is lost at
/// its expiry.
/// </summary>
public sealed class IncomingDamageState
{
    /// <summary>The state's bonus armor left, plus every grant live at the last pool update (a hit, repair or regeneration).</summary>
    public double BonusArmor => BonusArmorAt(clock);

    /// <summary>Bonus armor at <paramref name="time"/>: the state's left, and the grants not yet lapsed by then (ADR 0021's reading).</summary>
    public double BonusArmorAt(double time) => stateBonusLeft + lasting + timed.Where(grant => grant.Until > time).Sum(grant => grant.Amount);
    /// <summary>
    /// A fall takes its difference from what's left of the state's bonus armor (ADR 0038: Heartstopper's lost stacks take their shares), so
    /// while what's left covers it, stacks lost and gained back leave it as it was. Every fall in such a fight does so.
    /// </summary>
    public bool FallsTakeShares { get; init; }
    public double MaxArmor => maxArmor;
    public double MaxHealth => maxHealth;
    public double Armor { get; private set; }
    public double Health { get; private set; }
    public bool Downed => Health == 0;
    public bool ArmorFull => Armor >= maxArmor;
    public double ArmorFraction => maxArmor == 0 ? 1 : Armor / maxArmor;
    public double? FirstArmorBreak { get; private set; }
    /// <summary>
    /// When armor last became full, or null while it isn't (ADR 0050: Ground Control's passes read it). Regeneration that fills armor
    /// between two updates fills it at the moment it got there, not at the update.
    /// </summary>
    public double? FullSince { get; private set; }
    public double? DownAt { get; private set; }
    private double clock;
    // The state's bonus armor left, and the amount the state gives (ADR 0020).
    private double stateBonusLeft;
    private double stateBonus;
    // Bonus armor with no expiry, until damage spends it (ADR 0021: Headache at full armor).
    private double lasting;
    // Timed bonus armor grants, ordered by expiry so the soonest to lapse is spent first.
    private readonly List<(double Amount, double Until)> timed = [];
    private readonly double maxArmor;
    private readonly double maxHealth;

    public IncomingDamageState(double armor, double bonusArmor, double health)
    {
        if (!double.IsFinite(armor) || armor < 0 || !double.IsFinite(bonusArmor) || bonusArmor < 0 ||
            !double.IsFinite(health) || health <= 0)
        { throw new ArgumentOutOfRangeException(nameof(armor), "Player pools must be finite and nonnegative, with positive health"); }
        Armor = armor;
        stateBonusLeft = bonusArmor;
        stateBonus = bonusArmor;
        Health = health;
        maxArmor = armor;
        maxHealth = health;
        FullSince = 0;
    }

    /// <summary>
    /// Spend a mitigated hit through bonus armor, armor, then health; discard overkill. <paramref name="armorRepairOnBreak"/> repairs
    /// armor after a hit that breaks it, or with <paramref name="repairAtZero"/> after any damage that leaves it at 0 (ADR 0073).
    /// </summary>
    public IncomingHit Apply(double damage, double time, double armorRepairOnBreak = 0, bool repairAtZero = false)
    {
        if (!double.IsFinite(time) || time < clock) { throw new ArgumentOutOfRangeException(nameof(time), "Hit time must be finite and monotonic"); }
        if (!double.IsFinite(damage) || damage < 0) { throw new ArgumentOutOfRangeException(nameof(damage)); }
        if (!double.IsFinite(armorRepairOnBreak) || armorRepairOnBreak < 0) { throw new ArgumentOutOfRangeException(nameof(armorRepairOnBreak)); }
        timed.RemoveAll(grant => grant.Until <= time);
        var remaining = Downed ? 0 : damage;
        double bonusDamage = 0;
        for (var index = 0; index < timed.Count && remaining > 0; index++)
        {
            var spent = Math.Min(timed[index].Amount, remaining);
            timed[index] = (timed[index].Amount - spent, timed[index].Until);
            remaining -= spent;
            bonusDamage += spent;
        }
        timed.RemoveAll(grant => grant.Amount <= 0);
        var lastingDamage = Math.Min(lasting, remaining);
        remaining -= lastingDamage;
        bonusDamage += lastingDamage;
        lasting -= lastingDamage;
        var stateDamage = Math.Min(stateBonusLeft, remaining);
        remaining -= stateDamage;
        bonusDamage += stateDamage;
        var armorDamage = Math.Min(Armor, remaining);
        remaining -= armorDamage;
        var healthDamage = Math.Min(Health, remaining);
        remaining -= healthDamage;
        var armorBroken = Armor > 0 && armorDamage == Armor;
        var downed = Health > 0 && healthDamage == Health;
        // Restored armor does not absorb the same hit's overflow into health, and a downed player receives none.
        var taken = Downed ? 0 : damage - remaining;
        var atZero = repairAtZero && taken > 0 && Armor - armorDamage <= 0;
        var repaired = (armorBroken || atZero) && !downed ? Math.Min(maxArmor, armorRepairOnBreak) : 0;
        stateBonusLeft -= stateDamage;
        Armor -= armorDamage;
        Armor += repaired;
        Health -= healthDamage;
        // An armor break repaired to full in the same hit fills it again now.
        FullSince = Armor < maxArmor ? null : armorDamage > 0 ? time : FullSince ?? time;
        if (armorBroken) { FirstArmorBreak ??= time; }
        if (downed) { DownAt = time; }
        clock = time;
        return new(taken, bonusDamage, armorDamage, healthDamage, armorBroken, downed) { ArmorRepaired = repaired };
    }

    /// <summary>
    /// Grant temporary armor (bonus armor) until <paramref name="until"/>. A downed player receives none. It doesn't move the
    /// pool clock, so regeneration still integrates from the last update.
    /// </summary>
    public double GrantBonusArmor(double amount, double time, double until)
    {
        if (!double.IsFinite(time) || time < clock) { throw new ArgumentOutOfRangeException(nameof(time), "Grant time must be finite and monotonic"); }
        if (!double.IsFinite(amount) || amount < 0) { throw new ArgumentOutOfRangeException(nameof(amount)); }
        if (!double.IsFinite(until) || until <= time) { throw new SimulationException("time-not-advancing", "Temporary armor must last past its grant"); }
        if (Downed || amount == 0) { return 0; }
        timed.RemoveAll(grant => grant.Until <= time);
        var index = timed.FindIndex(grant => grant.Until > until);
        timed.Insert(index < 0 ? timed.Count : index, (amount, until));
        return amount;
    }

    /// <summary>
    /// Follow a new fight state's bonus armor (ADR 0020). A rise adds the difference to what's left, so damage already taken stays
    /// taken; a fall keeps no more than the new amount, and none at 0, or with <see cref="FallsTakeShares"/> takes the difference from
    /// what's left. A downed player gains none. Returns the amount gained.
    /// </summary>
    public double FollowStateBonusArmor(double amount)
    {
        if (!double.IsFinite(amount) || amount < 0) { throw new ArgumentOutOfRangeException(nameof(amount)); }
        var gained = amount > stateBonus && !Downed ? amount - stateBonus : 0;
        stateBonusLeft = amount >= stateBonus ? stateBonusLeft + gained : Math.Min(amount, FallsTakeShares ? Math.Max(0, stateBonusLeft - (stateBonus - amount)) : stateBonusLeft);
        stateBonus = amount;
        return gained;
    }

    /// <summary>
    /// Adds bonus armor with no expiry, spent after timed grants and before the state's (ADR 0021: Headache). A downed player gains none.
    /// Returns the amount added.
    /// </summary>
    public double AddLastingBonusArmor(double amount)
    {
        if (!double.IsFinite(amount) || amount < 0) { throw new ArgumentOutOfRangeException(nameof(amount)); }
        if (Downed) { return 0; }
        lasting += amount;
        return amount;
    }

    /// <summary>Integrate a constant armor rate since the last pool update, capped before multiplication to avoid overflow.</summary>
    public IncomingRepair Regenerate(double armorPerSecond, double time)
    {
        if (!double.IsFinite(time) || time < clock) { throw new ArgumentOutOfRangeException(nameof(time)); }
        if (!double.IsFinite(armorPerSecond) || armorPerSecond < 0) { throw new ArgumentOutOfRangeException(nameof(armorPerSecond)); }
        var elapsed = time - clock;
        var missing = maxArmor - Armor;
        var fills = armorPerSecond > 0 && elapsed > 0 && missing > 0 && elapsed >= missing / armorPerSecond;
        var filledAt = clock + (fills ? missing / armorPerSecond : 0);
        var amount = armorPerSecond == 0 || elapsed == 0 ? 0 :
            elapsed >= missing / armorPerSecond ? missing : armorPerSecond * elapsed;
        var repaired = Repair(amount, 0, time);
        if (fills && !Downed) { FullSince = Math.Min(time, filledAt); }
        return repaired;
    }

    /// <summary>Repair a fraction of currently missing armor, including repeated per-pellet recovery.</summary>
    public IncomingRepair RepairMissingArmor(double fraction, double time)
    {
        if (!double.IsFinite(fraction) || fraction < 0 || fraction > 1) { throw new ArgumentOutOfRangeException(nameof(fraction)); }
        return Repair((maxArmor - Armor) * fraction, 0, time);
    }

    /// <summary>Takes back a down that a revive is coming for (ADR 0037): the pools stay spent, and the fight goes on.</summary>
    public void AwaitRevive()
    {
        if (!Downed) { throw new InvalidOperationException("Only a downed player awaits a revive"); }
        DownAt = null;
    }

    /// <summary>The player dies while down (ADR 0037), so the fight ends now.</summary>
    public void Perish(double time)
    {
        if (!Downed || !double.IsFinite(time) || time < clock) { throw new ArgumentOutOfRangeException(nameof(time)); }
        DownAt = time;
        clock = time;
    }

    /// <summary>A downed player is revived (ADR 0037): full health and a share of maximum armor, with no bonus armor.</summary>
    public IncomingRepair Revive(double armorShare, double time)
    {
        if (!Downed || !double.IsFinite(time) || time < clock) { throw new ArgumentOutOfRangeException(nameof(time)); }
        if (!double.IsFinite(armorShare) || armorShare < 0) { throw new ArgumentOutOfRangeException(nameof(armorShare)); }
        timed.Clear();
        (lasting, stateBonusLeft) = (0, 0);
        Health = maxHealth;
        Armor = maxArmor * Math.Min(1, armorShare);
        FullSince = Armor < maxArmor ? null : time;
        clock = time;
        return new(Armor, Health);
    }

    /// <summary>Immediate recovery capped to missing pools. It grants no bonus armor and cannot revive a downed player.</summary>
    public IncomingRepair Repair(double armorAmount, double healthAmount, double time)
    {
        if (!double.IsFinite(time) || time < clock) { throw new ArgumentOutOfRangeException(nameof(time), "Repair time must be finite and monotonic"); }
        if (!double.IsFinite(armorAmount) || armorAmount < 0 || !double.IsFinite(healthAmount) || healthAmount < 0)
        { throw new ArgumentOutOfRangeException(nameof(armorAmount), "Repair amounts must be finite and nonnegative"); }
        timed.RemoveAll(grant => grant.Until <= time);
        var armor = Downed ? 0 : Math.Min(armorAmount, maxArmor - Armor);
        var health = Downed ? 0 : Math.Min(healthAmount, maxHealth - Health);
        // A repair that fills armor fills it exactly, so rounding can't leave it a hair short of full (ADR 0050 reads full armor).
        Armor = !Downed && armorAmount >= maxArmor - Armor ? maxArmor : Armor + armor;
        if (Armor >= maxArmor && !Downed) { FullSince ??= time; }
        Health += health;
        clock = time;
        return new(armor, health);
    }
}
