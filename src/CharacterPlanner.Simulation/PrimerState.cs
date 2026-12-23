namespace CharacterPlanner.Simulation;

/// <summary>
/// Primers (ADR 0071: Geri and Freki), for one fight. Each primed weapon fires its first magazine from the offensive shoulder, and a reload
/// swaps its shoulder once a round has left since the last swap, so a reload starting over (after a revive) doesn't swap again. Each enemy
/// holds one shoulder's primers. A defensive detonation's raised damage to armor lasts until its end, the latest replacing any before.
/// </summary>
internal sealed class PrimerState
{
    private readonly HashSet<string> defensive = new(StringComparer.Ordinal);
    private readonly HashSet<string> fired = new(StringComparer.Ordinal);
    private readonly Dictionary<FightEnemy, (bool Defensive, int Count)> held = new(ReferenceEqualityComparer.Instance);
    private double armorFactor = 1;
    private double armorUntil = double.NegativeInfinity;

    /// <summary>A round leaves the weapon in <paramref name="slot"/>'s magazine.</summary>
    public void Fired(string slot) => fired.Add(slot);

    /// <summary>A primed weapon's reload starts: its shoulder swaps, if a round has left since the last swap.</summary>
    public void Reload(string slot)
    {
        if (!fired.Remove(slot)) { return; }
        if (!defensive.Remove(slot)) { defensive.Add(slot); }
    }

    /// <summary>Whether the weapon in <paramref name="slot"/> fires from the defensive shoulder.</summary>
    public bool Defensive(string slot) => defensive.Contains(slot);

    /// <summary>
    /// <paramref name="bullets"/> from the weapon in <paramref name="slot"/> land on <paramref name="enemy"/>: the other shoulder's primers there
    /// detonate first, and are returned, then each bullet adds one of its own, up to <paramref name="max"/>.
    /// </summary>
    public (bool Defensive, int Count)? Hit(FightEnemy enemy, string slot, int bullets, int max)
    {
        var shoulder = Defensive(slot);
        (bool Defensive, int Count)? detonated = null;
        var count = 0;
        if (held.TryGetValue(enemy, out var on))
        {
            if (on.Defensive == shoulder) { count = on.Count; }
            else if (on.Count > 0) { detonated = on; }
        }
        held[enemy] = (shoulder, Math.Min(max, count + bullets));
        return detonated;
    }

    /// <summary>A defensive detonation raises the player's bullet damage to armor by <paramref name="factor"/> until <paramref name="until"/>.</summary>
    public void RaiseArmorDamage(double factor, double until)
    {
        armorFactor = factor;
        armorUntil = until;
    }

    /// <summary>The factor on the player's bullet damage to armor at <paramref name="time"/>.</summary>
    public double ArmorDamage(double time) => time < armorUntil ? armorFactor : 1;
}
