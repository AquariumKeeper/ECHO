using System.Collections.Immutable;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation;

/// <summary>
/// Each enemy's tier in a driven fight, and the tier keys it holds (ADR 0063: High Priority Target, Weakest Link). An enemy's tier is its
/// profile's, or for a mixed profile a draw from the profile's shares, made in the fight's order as enemies come; without a roll (average
/// fights) the largest share, the higher tier on a tie. An enemy of no profile (a fight without a sequence or a chosen target) is of one
/// unknown tier with every other, so ties hold. A key is held by each enemy whose tier is the highest (lowest) among the living enemies.
/// </summary>
internal sealed class TargetTierState
{
    private readonly Dictionary<string, string> picks = new(StringComparer.Ordinal);
    private readonly Dictionary<int, ImmutableArray<SimTierShare>> tiers;
    private readonly Func<int, int> profileOf;
    private readonly Func<double>? roll;
    // Each place's tier, drawn in the fight's order; 0 for an enemy of no profile.
    private readonly List<int> drawn = [];

    /// <param name="rows">The tier keys of the talents the build has.</param>
    /// <param name="table">Each profile's tiers.</param>
    /// <param name="profileOf">Each place's profile in the fight's order, below 0 for none.</param>
    /// <param name="roll">The draw for a mixed profile, or null to take its largest share.</param>
    public TargetTierState(ImmutableArray<SimTierKey> rows, ImmutableArray<SimTargetTier> table, Func<int, int> profileOf, Func<double>? roll)
    {
        ArgumentNullException.ThrowIfNull(profileOf);
        foreach (var row in rows) { picks[row.Key] = row.Pick; }
        tiers = table.ToDictionary(row => row.Profile, row => row.Tiers);
        this.profileOf = profileOf;
        this.roll = roll;
    }

    /// <summary>The keys these rows set, in order.</summary>
    public IEnumerable<string> Keys => picks.Keys.Order(StringComparer.Ordinal);

    /// <summary>Whether <paramref name="key"/> is a tier key of this fight.</summary>
    public bool Drives(string key) => picks.ContainsKey(key);

    /// <summary>The tier of the enemy at <paramref name="place"/> in the fight's order.</summary>
    public int Tier(int place)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(place);
        while (drawn.Count <= place) { drawn.Add(Draw(profileOf(drawn.Count))); }
        return drawn[place];
    }

    private int Draw(int profile)
    {
        if (profile < 0) { return 0; }
        if (!tiers.TryGetValue(profile, out var shares))
        { throw new SimulationException("trigger-unsupported", $"Enemy profile {profile} has no tier, which the tier keys need with several enemies at once"); }
        if (shares.Length == 1) { return shares[0].Tier; }
        if (roll is null)
        {
            // The largest share; the higher tier (the smaller number) on a tie.
            return shares.OrderByDescending(share => share.Share).ThenBy(share => share.Tier).First().Tier;
        }
        var at = roll();
        var sum = 0d;
        foreach (var share in shares)
        {
            sum += share.Share;
            if (at < sum) { return share.Tier; }
        }
        return shares[^1].Tier;
    }

    /// <summary>
    /// Whether the enemy at <paramref name="place"/> holds <paramref name="key"/> among <paramref name="living"/>, the places of the living enemies:
    /// its tier is the highest (lowest) of theirs and its own. Alone, it holds every key.
    /// </summary>
    public bool Holds(string key, int place, IEnumerable<int> living)
    {
        ArgumentNullException.ThrowIfNull(living);
        var pick = picks[key];
        var others = living.Where(other => other != place).ToArray();
        if (others.Length == 0) { return true; }
        var own = Tier(place);
        // Tier 1 ranks highest.
        return pick == SimTierKey.Highest ? others.All(other => own <= Tier(other)) : others.All(other => own >= Tier(other));
    }
}
