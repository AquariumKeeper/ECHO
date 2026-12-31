using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation;

/// <summary>
/// The repair a used armor kit starts with a specialization that replaces the kit's own (ADR 0010 stage 4: Distributed Repair and
/// Extracellular Matrix Mesh), in one fight. See <see cref="SimKitRepair"/> for the rules; <paramref name="factor"/> is 1 plus the row's
/// bonus, as the fight starts.
/// </summary>
internal sealed class KitRepairState(SimKitRepair row, double factor)
{
    private double startedAt;
    private int landed = -1;

    /// <summary>When the next part lands, or null while nothing repairs. Counted from the start, so rounding doesn't add up.</summary>
    public double? Due => landed < 0 ? null : startedAt + (landed + 1) * row.Period;

    /// <summary>The share of maximum armor and of maximum health one part repairs.</summary>
    public (double Armor, double Health) Part { get; } = (row.Armor * factor / row.Parts, row.Health * factor / row.Parts);

    /// <summary>A kit's use has ended. No other kit is used while this repairs, so it never starts over.</summary>
    public void Start(double at) => (startedAt, landed) = (at, 0);

    /// <summary>One part lands; the last ends the repair.</summary>
    public void Land()
    {
        if (++landed >= row.Parts) { Stop(); }
    }

    /// <summary>The player went down, which ends the repair.</summary>
    public void Stop() => landed = -1;
}
