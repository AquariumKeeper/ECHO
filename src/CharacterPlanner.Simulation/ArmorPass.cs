namespace CharacterPlanner.Simulation;

/// <summary>
/// An armor pass's key (ADR 0050: Ground Control's): passes come every so many seconds from the fight's start, and the key is on from the first
/// pass at or after armor last filled that also comes after the last damage to the player. A pass at a hit's own time runs after the hit, so
/// it restores nothing.
/// </summary>
internal static class ArmorPass
{
    public static bool On(double? fullSince, double? lastDamage, double every, double at)
    {
        if (fullSince is not { } full) { return false; }
        var pass = Math.Max(Math.Ceiling(full / every - 1e-9), lastDamage is { } hit ? Math.Floor(hit / every + 1e-9) + 1 : 0) * every;
        return pass <= at + 1e-9;
    }
}
