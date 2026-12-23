using System.Globalization;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    private protected static (CompiledPackExpressions Pack, Core.Builds.BuildSnapshot Build) Boomerang(SimTriggerDefinition rule, double critChance, int magazine = 3, int health = 0)
    {
        var (original, build) = BuffBuild();
        var rules = original.Pack with
        {
            Stats = [.. original.Pack.Stats.Select(stat => stat.ID switch
            {
                "equipped_weapon_magazine_size" => stat with { Formula = magazine.ToString(CultureInfo.InvariantCulture) },
                "effective_critical_hit_chance" => stat with { Formula = critChance.ToString(CultureInfo.InvariantCulture) },
                "enemy_target_health" when health > 0 => stat with { Formula = health.ToString(CultureInfo.InvariantCulture) },
                _ => stat
            })],
            Simulation = new() { Triggers = [rule] }
        };
        Assert.DoesNotContain(PackValidator.Validate(rules).Diagnostics, d => d.Code.StartsWith("bad-sim", StringComparison.Ordinal));
        return (Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(rules).Compiled), build);
    }

    private protected static double[] ShotDamage(DummyFightResult result) => [.. result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot).Select(e => e.Damage)];
}

/// <summary>
/// ADR 0065: a buff's <c>magazine_round</c> grant gives the shot's round back to its magazine (Boomerang's return), before the fight decides
/// on a reload, and never above the magazine as loaded; the key it sets carries the next shot's bonus.
/// </summary>
public sealed class BoomerangEngineTests : FightTests
{
    // Boomerang's shape on the test gun: each landed crit rolls the rule's chance; a success gives the round back and turns on the key, whose
    // +10 the next shot takes and spends. A reload's start or a swap clears it. A shot a second, 2 s reloads, every shot lands.
    private static SimTriggerDefinition BoomerangRule(double chance = 1) => new()
    {
        Talent = "test_buff",
        Key = "buff",
        On = "crit",
        Kind = "buff",
        Chance = chance,
        ConsumeOn = "shot",
        ResetOn = "reload",
        AlsoResetOn = "swap",
        Grant = "magazine_round",
        GrantAmount = 1
    };

    private static DummyFightResult BoomerangFight(CompiledPackExpressions pack, Core.Builds.BuildSnapshot build, double duration = 10, ulong seed = 1) =>
        Run(pack, build, Context, new() { Duration = duration, Mode = SimulationMode.Random, Iterations = 1, Seed = seed, DriveSimpleBuffs = true, CaptureFirstFightEvents = true });

    [Fact]
    public void EveryCritReturningItsRoundNeverEmptiesTheMagazineAndBonusesTheNextShot()
    {
        // Each shot's crit gives its round back, so the magazine of three never empties: ten shots in 10 s and no reload. The first shot has
        // no bonus; each after takes the one its predecessor's crit set, and its own crit sets it again.
        var (pack, build) = Boomerang(BoomerangRule(), critChance: 1);
        var result = BoomerangFight(pack, build);
        Assert.Equal([10, 20, 20, 20, 20, 20, 20, 20, 20, 20], ShotDamage(result));
        Assert.Equal(0, result.Reloads);
    }

    [Fact]
    public void WithoutCritsNothingReturns()
    {
        // Shots at 0, 1 and 2 s, a reload 3-5 s, shots at 5, 6 and 7 s, a reload from 8 s.
        var (pack, build) = Boomerang(BoomerangRule(), critChance: 0);
        var result = BoomerangFight(pack, build);
        Assert.Equal([10, 10, 10, 10, 10, 10], ShotDamage(result));
        Assert.Equal(2, result.Reloads);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void AHalfChanceReturnsRoundsAsItsBonusShotsShow(ulong seed)
    {
        // Every shot crits and rolls 50%. A shot is bonused exactly when the shot before it rolled a success, and that success gave its round
        // back: the magazine read from those rolls empties exactly where the fight waits out a 2 s reload.
        var (pack, build) = Boomerang(BoomerangRule(chance: 0.5), critChance: 1);
        var result = BoomerangFight(pack, build, duration: 40, seed: seed);
        var shots = result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot).ToArray();
        var ammo = 3;
        var (returns, reloads) = (0, 0);
        for (var i = 0; i + 1 < shots.Length; i++)
        {
            var success = shots[i + 1].Damage == 20;
            ammo = success ? ammo : ammo - 1;
            returns += success ? 1 : 0;
            var gap = shots[i + 1].Time - shots[i].Time;
            if (ammo == 0) { Assert.Equal(3, gap, 9); ammo = 3; reloads++; }
            else { Assert.Equal(1, gap, 9); }
        }
        // Both outcomes happen, so the check above saw both.
        Assert.InRange(returns, 1, shots.Length - 2);
        Assert.InRange(reloads, 1, shots.Length);
    }

    [Theory]
    // Enemies of 25 health (a shot's damage counts up to the health left): the gun's plain 10 then its bonused shot kill, the other weapon's
    // 100 kills, and each kill swaps. The gun's killing crit set the bonus again: with the swap clearing it, the gun comes back plain;
    // without, its first shot takes it.
    [InlineData("swap", new double[] { 10, 15, 25, 10, 15 })]
    [InlineData("", new double[] { 10, 15, 25, 20, 5 })]
    public void ASwapAwayClearsAWaitingBonus(string alsoResetOn, double[] expected)
    {
        var (pack, build) = Boomerang(BoomerangRule() with { AlsoResetOn = alsoResetOn }, critChance: 1, health: 25);
        var result = DummyWeaponSimulator.RunAgainstTargets(pack, build.WithEquipment("secondary_weapon", "other"), Context,
            new() { Duration = 8, Mode = SimulationMode.Random, Iterations = 1, DriveSimpleBuffs = true, CaptureFirstFightEvents = true, Rotation = new("secondary_weapon", WeaponSwapMode.AfterKill) },
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(expected, ShotDamage(result));
    }

    [Fact]
    public void UnderRotationAReturnKeepsTheMagazineFromEmptying()
    {
        // One round a magazine, swapping when empty: without crits each weapon fires once and is swapped away; with every crit returning,
        // the gun never empties and never swaps.
        var plain = Boomerang(BoomerangRule(), critChance: 0, magazine: 1);
        var crits = Boomerang(BoomerangRule(), critChance: 1, magazine: 1);
        DummyFightResult Fight((CompiledPackExpressions Pack, Core.Builds.BuildSnapshot Build) setup) => Run(setup.Pack, setup.Build.WithEquipment("secondary_weapon", "other"), Context,
            new() { Duration = 6, Mode = SimulationMode.Random, Iterations = 1, DriveSimpleBuffs = true, CaptureFirstFightEvents = true, Rotation = new("secondary_weapon") });
        Assert.Contains(Fight(plain).FirstFightEvents, e => e.Kind == DummyEventKind.SwapStarted);
        var returning = Fight(crits);
        Assert.DoesNotContain(returning.FirstFightEvents, e => e.Kind == DummyEventKind.SwapStarted);
        Assert.Equal([10, 20, 20, 20, 20, 20], ShotDamage(returning));
    }
}
