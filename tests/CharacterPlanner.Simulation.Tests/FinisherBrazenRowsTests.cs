using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>Brazen's shot after a kill and Finisher's bonus on any weapon: the committed rows, on ShadeTech's figures (FINISHER_BRAZEN_HANDOFF.md).</summary>
public sealed class FinisherBrazenRowsTests : FightTests
{
    private const string Brazen = "weapon_talent_brazen", PerfectBrazen = "weapon_talent_perfect_brazen", Finisher = "weapon_talent_finisher", PerfectFinisher = "weapon_talent_perfect_finisher",
        KillShot = "brazen_kill_shot", SwapBuff = "finisher_swap_buff";

    // The committed pack as before these rows: no bonus after a kill, and Finisher's only with the pistol holstered, started again by another kill and swap.
    private static readonly Lazy<CompiledPackExpressions> Before = new(() =>
    {
        var pack = CommittedPack().Pack;
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with
        {
            Talents = [.. pack.Talents.Select(talent => talent.ID is Finisher or PerfectFinisher ? talent with { Modifiers = [.. talent.Modifiers.Where(modifier => modifier.WhileHolstered)] } : talent)],
            Simulation = pack.Simulation with
            { Triggers = [.. pack.Simulation.Triggers.Where(row => row.Key != KillShot).Select(row => row.Key == SwapBuff ? row with { NoRenew = false } : row)] }
        }).Compiled);
    });

    private static DummyFightResult Fight(CompiledPackExpressions pack, BuildSnapshot build, string difficulty, double distance = 10, RotationOptions? rotation = null, int iterations = 200) =>
        DummyWeaponSimulator.RunAgainstTargets(pack, build, Context.Add("enemy_target", "1").Add("enemy_difficulty", difficulty),
            new()
            {
                Duration = 120,
                Mode = SimulationMode.Random,
                Iterations = iterations,
                Seed = 1,
                DriveSimpleBuffs = true,
                Distance = distance,
                Rotation = rotation,
                CaptureFirstFightEvents = true
            }, cancellationToken: TestContext.Current.CancellationToken);

    // A gun with its damage core at 15% and nothing else.
    private static BuildSnapshot Gun(string weapon, string talent)
    {
        var build = BuildSnapshot.Create(CommittedPack().Pack).WithEquipment("primary_weapon", weapon).WithAttributeRoll("primary_weapon", "core_1", new AttributeRoll("shotgun_damage_weapon_core", 0.15));
        return talent.Length > 0 ? build.WithTalentSelection("primary_weapon", "talent", talent) : build;
    }

    [Theory]
    [InlineData("primary_weapon_spas_12", "1", 10, 261_339, 261_339, 292_804)]
    [InlineData("primary_weapon_spas_12", "4", 10, 360_176, 376_390, 407_953)]
    [InlineData("primary_weapon_spas_12", "1", 30, 208_300, 208_300, 260_307)]
    [InlineData("primary_weapon_spas_12", "4", 30, 288_999, 308_469, 329_006)]
    [InlineData("primary_weapon_acs_12", "1", 10, 250_833, 259_895, 269_804)]
    [InlineData("primary_weapon_acs_12", "4", 10, 363_214, 399_289, 408_113)]
    [InlineData("primary_weapon_double_barrel_shotgun", "1", 10, 169_832, 169_832, 191_689)]
    [InlineData("primary_weapon_double_barrel_shotgun", "4", 10, 226_208, 237_817, 255_389)]
    public void AKillGivesBrazensNextShotEightPelletsAsShadeTechFound(string weapon, string difficulty, double distance, double none, double before, double now)
    {
        double Total(CompiledPackExpressions pack, string talent) => Math.Round(Fight(pack, Gun(weapon, talent), difficulty, distance).TotalDps!.Mean);
        Assert.Equal((none, before, now), (Total(CommittedPack(), ""), Total(Before.Value, Brazen), Total(CommittedPack(), Brazen)));
    }

    [Theory]
    [InlineData("primary_weapon_police_m4", "sidearm_d50", Finisher, "1", WeaponSwapMode.WhenEmpty, 196_394, 197_622)]
    [InlineData("primary_weapon_police_m4", "sidearm_d50", Finisher, "4", WeaponSwapMode.WhenEmpty, 270_037, 270_258)]
    [InlineData("primary_weapon_spas_12", "sidearm_d50", Finisher, "1", WeaponSwapMode.AfterKill, 233_940, 238_633)]
    // Our own figures: ShadeTech's Orbit, 204,858 to 200,872, has a roll the handoff doesn't name.
    [InlineData("primary_weapon_police_m4", "sidearm_orbit", PerfectFinisher, "1", WeaponSwapMode.WhenEmpty, 200_212, 195_935)]
    public void FinisherMovesLittleAsShadeTechFound(string weapon, string pistol, string talent, string difficulty, WeaponSwapMode mode, double before, double now)
    {
        var build = (weapon == "primary_weapon_spas_12" ? Gun(weapon, "") : R266M4Bare()).WithEquipment("sidearm", pistol).WithTalentSelection("sidearm", "talent", talent)
            .WithAttributeRoll("sidearm", "core_1", new AttributeRoll("pistol_damage_weapon_core", 0.15));
        double Total(CompiledPackExpressions pack) => Math.Round(Fight(pack, build, difficulty, rotation: new("sidearm", mode)).TotalDps!.Mean);
        Assert.Equal((before, now), (Total(Before.Value), Total(CommittedPack())));
    }

    [Fact]
    public void FinishersBonusReachesThePistolToo()
    {
        var pack = CommittedPack();
        var build = R266M4Bare().WithEquipment("sidearm", "sidearm_d50").WithTalentSelection("sidearm", "talent", Finisher);
        foreach (var slot in new[] { "primary_weapon", "sidearm" })
        {
            double Chance(CompiledPackExpressions with, string on) =>
                CharacterPlanner.Core.Engine.BuildResolver.Resolve(with, build, Context.SetItem("weapon_slot", slot).Add(SwapBuff, on)).Calculation.Stats["critical_hit_chance"];
            Assert.Equal(0.3, Chance(pack, "true") - Chance(pack, "false"), 1e-9);
            Assert.Equal(slot == "sidearm" ? 0 : 0.3, Chance(Before.Value, "true") - Chance(Before.Value, "false"), 1e-9);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyAKillWithTheBrazenShotgunCounts(bool shotgunFirst)
    {
        // The shotgun beside an M4, swapped to when the first weapon is empty: with the M4 first, kills come before the shotgun has fired.
        var pack = CommittedPack();
        var build = R266M4Bare().WithEquipment("secondary_weapon", "secondary_weapon_spas_12").WithTalentSelection("secondary_weapon", "talent", Brazen);
        var (first, second) = shotgunFirst ? ("secondary_weapon", "primary_weapon") : ("primary_weapon", "secondary_weapon");
        var fight = DummyWeaponSimulator.RunAgainstTargets(pack, build, Context.SetItem("weapon_slot", first).Add("enemy_target", "1").Add("enemy_difficulty", "1").Add("practical_hit_rate", "100"),
            new() { Duration = 5, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, DriveSimpleBuffs = true, Distance = 10, Rotation = new(second), CaptureFirstFightEvents = true },
            cancellationToken: TestContext.Current.CancellationToken);
        var fired = fight.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.Shot).Select(entry => entry.WeaponSlot).Distinct().ToArray();
        Assert.Contains(fight.FirstFightEvents, entry => entry.Kind == DummyEventKind.Kill);
        Assert.Equal(first, fired[0]);
        Assert.Equal(shotgunFirst || fired.Length > 1, fight.TimedTriggerUptime[KillShot].Seconds > 0);
        if (!shotgunFirst) { Assert.Single(fired); }
    }
}
