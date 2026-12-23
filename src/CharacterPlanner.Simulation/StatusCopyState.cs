using System.Collections.Immutable;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation;

/// <summary>
/// Copies of a status on the player to a weapon's next magazine (ADR 0071: Rule Them All), for one fight. Each row keeps the latest of its
/// statuses newly put on the player. A reload of a weapon reading the row's share arms that weapon's magazine with what's kept and clears it,
/// or, with nothing kept, ends the magazine's copy, unless no round has left since it armed: a reload starting over (after a revive) keeps
/// it. An armed magazine's first floor(magazine x share) rounds carry the status, counted as they leave, hit or miss.
/// </summary>
internal sealed class StatusCopyState(ImmutableArray<SimStatusCopy> rows)
{
    private readonly string?[] kept = new string?[rows.Length];
    private readonly Dictionary<(int Row, string Slot), (string Status, long Left, bool Fresh)> armed = [];

    /// <summary>A status newly on the player: each row listing it keeps it, in place of any before.</summary>
    public void Heard(string status)
    {
        for (var row = 0; row < rows.Length; row++)
        {
            if (rows[row].Statuses.Contains(status, StringComparer.Ordinal)) { kept[row] = status; }
        }
    }

    /// <summary>A reload of the weapon in <paramref name="slot"/> starts, with the rows its profile reads and their shares.</summary>
    public void Reload(string slot, double magazine, ImmutableArray<(int Row, double Share)> copies)
    {
        foreach (var (row, share) in copies)
        {
            if (kept[row] is { } status) { armed[(row, slot)] = (status, (long)Math.Floor(magazine * share), true); }
            else if (!(armed.TryGetValue((row, slot), out var held) && held.Fresh)) { armed.Remove((row, slot)); }
            kept[row] = null;
        }
    }

    /// <summary>A round leaves the weapon in <paramref name="slot"/>'s magazine: the statuses it carries, each with its row.</summary>
    public List<(int Row, string Status)>? Shot(string slot)
    {
        if (armed.Count == 0) { return null; }
        List<(int Row, string Status)>? carried = null;
        foreach (var (key, (status, left, _)) in armed.ToArray())
        {
            if (key.Slot != slot || left < 1) { continue; }
            armed[key] = (status, left - 1, false);
            (carried ??= []).Add((key.Row, status));
        }
        return carried;
    }
}
