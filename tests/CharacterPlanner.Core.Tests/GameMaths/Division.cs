using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Core.Tests.GameMaths;

/// <summary>
/// The committed Division 2 pack, and helpers for the game-maths tests ported from the Go engine's G-tests (the
/// frozen reference for the game's maths, ADR 0002): a build, its resolution under assumptions, and closeness.
/// </summary>
internal static class Division
{
    public static CompiledPackExpressions Compiled { get; } = Load();

    private static CompiledPackExpressions Load()
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "packs", "division-2");
        var files = Directory.EnumerateFiles(directory).ToImmutableSortedDictionary(path => Path.GetFileName(path), path => (ReadOnlyMemory<byte>)File.ReadAllBytes(path), StringComparer.Ordinal);
        return PackValidator.Load(files).Compiled ?? throw new InvalidOperationException("The Division 2 pack didn't load");
    }

    /// <summary>An empty build, as Go's build.CreateBuild.</summary>
    public static BuildSnapshot Build() => BuildSnapshot.Create(Compiled.Pack);

    /// <summary>Assumptions from key and value pairs, as Go's ResolveContext.</summary>
    public static ImmutableDictionary<string, string> Context(params (string Key, string Value)[] values) =>
        values.ToImmutableDictionary(value => value.Key, value => value.Value, StringComparer.Ordinal);

    /// <summary>The weapon in hand, as Go's ResolveContext{"weapon_slot": slot}.</summary>
    public static ImmutableDictionary<string, string> Weapon(string slot) => Context((GamePack.WeaponSlotSelector, slot));

    /// <summary>Resolves a build, as Go's Resolve and ResolveWithContext.</summary>
    public static ResolvedBuild Resolve(BuildSnapshot build, ImmutableDictionary<string, string>? context = null) =>
        BuildResolver.Resolve(Compiled, build, context ?? ImmutableDictionary<string, string>.Empty);

    /// <summary>A resolution's stats.</summary>
    public static ImmutableDictionary<string, double> Stats(BuildSnapshot build, ImmutableDictionary<string, string>? context = null) =>
        Resolve(build, context).Calculation.Stats;

    /// <summary>A stat, 0 when absent, as Go's map read.</summary>
    public static double Of(this ImmutableDictionary<string, double> stats, string id) => stats.GetValueOrDefault(id);

    /// <summary>Go's closeTo: |got - want| within tolerance.</summary>
    public static void CloseTo(double got, double want, double tolerance)
    {
        if (Math.Abs(got - want) > tolerance) { Assert.Fail($"got {got}, want {want} (within {tolerance})"); }
    }

    /// <summary>
    /// The output each of 31 skills' Expertise raises (SKILL_FORMULAS_SOURCE_REVIEW.md section 3, from shdresearch.juice), ordinary and
    /// overcharged; the Defender's and Fortified Cover's are in parts named after it. Written out here, so a test doesn't take it from the pack.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> ExpertiseOutputs = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["skill_precision_smart_cover"] = "duration_seconds",
        ["skill_fortified_smart_cover"] = "bonus_armor_reference",
        ["skill_emp_sticky_bomb"] = "radius_meters",
        ["skill_repair_trap"] = "repair",
        ["skill_shock_trap"] = "shock_duration_seconds",
        ["skill_decoy"] = "threat_multiplier",
        ["skill_scanner_pulse"] = "effect_duration_seconds",
        ["skill_remote_pulse"] = "radius_meters",
        ["skill_jammer_pulse"] = "radius_meters",
        ["skill_banshee_pulse"] = "disorient_duration_seconds",
        ["skill_restorer_hive"] = "duration_seconds",
        ["skill_reviver_hive"] = "range_meters",
        ["skill_booster_hive"] = "buff_amount_reference",
        ["skill_artificer_hive"] = "buff_amount_reference",
        ["skill_reinforcer_chem_launcher"] = "cloud_duration_seconds",
        ["skill_riot_foam_chem_launcher"] = "foam_health_reference",
        ["skill_blinder_firefly"] = "blind_duration_seconds",
        ["skill_mender_seeker_mine"] = "repair_rate",
        ["skill_defender_drone"] = "damage_reduction_reference",
        ["skill_fixer_drone"] = "duration_seconds",
        ["skill_tactician_drone"] = "scan_range_meters",
        ["skill_bulwark_shield"] = "active_regeneration_reference",
        ["skill_crusader_shield"] = "active_regeneration_reference",
        ["skill_deflector_shield"] = "active_regeneration_reference",
        ["skill_striker_shield"] = "active_regeneration_reference",
        ["skill_leech_hive"] = "range_meters",
        ["skill_the_howl"] = "armor_damage",
        ["skill_blackout_seeker"] = "blind_duration_seconds",
        ["skill_corrosive_trap"] = "damage",
        ["skill_gas_bomber_drone"] = "poison_duration_seconds",
        ["skill_trophy_system_drone"] = "reflection_range_meters",
    };

    /// <summary>What a grade adds to the bracket of one of <see cref="ExpertiseOutputs"/>: 0.01 a grade, and 0 for any other output.</summary>
    internal static double GradeBonus(string skill, string output, long rank) => ExpertiseOutputs.GetValueOrDefault(skill) == output ? rank * .01 : 0;
}
