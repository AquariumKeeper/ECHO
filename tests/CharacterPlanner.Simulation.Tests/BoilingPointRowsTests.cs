using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>Boiling Point's forced critical hits past the 60% cap: the committed rows, on ShadeTech's figures (BOILING_POINT_HANDOFF.md).</summary>
public sealed class BoilingPointRowsTests : FightTests
{
    private const string Boiling = "weapon_talent_boiling_point", Perfect = "weapon_talent_perfect_boiling_point", Forced = "forced_critical_hit_share";
    private static readonly string[] CritGear =
        ["mask_ceska_vyroba_s_r_o_mask", "backpack_ceska_vyroba_s_r_o_backpack", "gloves_ceska_vyroba_s_r_o_gloves", "holster_grupo_sombra_s_a_holster", "knees_grupo_sombra_s_a_kneepads"];

    // The committed pack as before these rows: the cap held in the late part too.
    private static readonly Lazy<CompiledPackExpressions> Before = new(() =>
    {
        var pack = CommittedPack().Pack;
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with
        {
            Talents = [.. pack.Talents.Select(talent => talent with { Modifiers = [.. talent.Modifiers.Where(modifier => modifier.Stat != Forced)] })]
        }).Compiled);
    });

    private static BuildSnapshot Build(string weapon, string type, string talent, bool gear = false)
    {
        var second = type switch { "rifle" => new AttributeRoll("critical_hit_damage_weapon_core", 0.34), "lmg" => new("dtoc_weapon_core", 0.12), "smg" => new("critical_hit_chance_weapon_core", 0.21), _ => new("health_damage_weapon_core", 0.21) };
        var build = BuildSnapshot.Create(CommittedPack().Pack).WithEquipment("primary_weapon", weapon).WithTalentSelection("primary_weapon", "talent", talent)
            .WithAttributeRoll("primary_weapon", "core_1", new AttributeRoll($"{type}_damage_weapon_core", 0.15)).WithAttributeRoll("primary_weapon", "core_2", second);
        return gear ? CritGear.Aggregate(build, (next, id) => next.WithEquipment(id[..id.IndexOf('_', StringComparison.Ordinal)], id)) : build;
    }

    [Theory]
    [InlineData("primary_weapon_acr", "assault_rifle", Boiling, false, 375_623, 392_985)]
    [InlineData("primary_weapon_acr", "assault_rifle", Boiling, true, 389_111, 415_641)]
    [InlineData("primary_weapon_stoner_lamg", "lmg", Boiling, false, 523_036, 539_296)]
    [InlineData("primary_weapon_stoner_lamg", "lmg", Boiling, true, 535_772, 560_720)]
    [InlineData("primary_weapon_converted_smg_9_a2", "smg", Boiling, false, 346_484, 359_586)]
    [InlineData("primary_weapon_converted_smg_9_a2", "smg", Boiling, true, 356_768, 376_684)]
    [InlineData("primary_weapon_steamer", "assault_rifle", Perfect, false, 377_380, 395_910)]
    [InlineData("primary_weapon_steamer", "assault_rifle", Perfect, true, 391_762, 420_044)]
    [InlineData("primary_weapon_teapot", "rifle", Perfect, false, 509_069, 548_177)]
    [InlineData("primary_weapon_teapot", "rifle", Perfect, true, 521_325, 570_988)]
    public void TheFightsAreAsShadeTechFound(string weapon, string type, string talent, bool gear, double before, double now)
    {
        double Total(CompiledPackExpressions pack) => Math.Round(DummyWeaponSimulator.RunAgainstTargets(pack, Build(weapon, type, talent, gear), Context,
            new() { Duration = 60, Mode = SimulationMode.Random, Iterations = 300, Seed = 1, DriveSimpleBuffs = true }, cancellationToken: TestContext.Current.CancellationToken).TotalDps!.Mean);
        Assert.Equal((before, now), (Total(Before.Value), Total(CommittedPack())));
    }

    [Theory]
    [InlineData("primary_weapon", "", 0, 0, 67_731, 67_731)]
    [InlineData("primary_weapon", "early", 0, 0, 67_731, 67_731)]
    [InlineData("primary_weapon", "late", 0.6, 1, 77_891, 84_664)]
    public void TheLatePartIsAllCriticalHits(string hand, string phase, double before, double now, double bodyshotBefore, double bodyshotNow)
    {
        var build = Build("primary_weapon_acr", "assault_rifle", Boiling);
        void Check(CompiledPackExpressions pack, double chance, double bodyshot)
        {
            var context = Context.SetItem("weapon_slot", hand);
            var stats = BuildResolver.Resolve(pack, build, phase.Length > 0 ? context.Add("boiling_point_phase", phase) : context).Calculation.Stats;
            Assert.Equal((chance, bodyshot), (stats["effective_critical_hit_chance"], Math.Round(stats["equipped_weapon_average_bodyshot_damage"])));
        }
        Check(Before.Value, before, bodyshotBefore);
        Check(CommittedPack(), now, bodyshotNow);
    }

    [Fact]
    public void TheOtherWeaponGetsNoneOfIt()
    {
        var build = Build("primary_weapon_acr", "assault_rifle", Boiling).WithEquipment("secondary_weapon", "secondary_weapon_acr");
        var stats = BuildResolver.Resolve(CommittedPack(), build, Context.SetItem("weapon_slot", "secondary_weapon").Add("boiling_point_phase", "late")).Calculation.Stats;
        Assert.Equal((0, 0), (stats[Forced], stats["effective_critical_hit_chance"]));
    }
}
