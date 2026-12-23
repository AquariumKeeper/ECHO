using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0071's primers (<c>primers</c>, Geri and Freki), on the incoming fixture: the gun fires a shot a second from a 10-round magazine,
/// every shot landing for 10, and reloads in 2 s, so magazines start at 0, 12 and 24 s. The target has 100,000 armor and the player 10.
/// </summary>
public sealed partial class IncomingFightTests
{
    private static (CompiledPackExpressions Pack, BuildSnapshot Build) PrimerFixture(string damage = "100", int max = 10, int doubleAt = 10)
    {
        var (original, build) = Fixture(changes: [("enemy_target_armor", "100000"), ("character_health", "100000"), ("test_primer_damage", damage),
            ("test_primer_armor", "0.04"), ("test_primer_armor_damage", "0.1")]);
        var rules = original.Pack with
        {
            Simulation = original.Pack.Simulation with
            {
                Primers = [new() { Talent = "test", Damage = "test_primer_damage", ArmorShare = "test_primer_armor", ArmorDamage = "test_primer_armor_damage", Max = max, DoubleAt = doubleAt, Seconds = 5 }]
            }
        };
        Assert.DoesNotContain(PackValidator.Validate(rules).Diagnostics, diagnostic => diagnostic.Path.StartsWith("simulation.primers", StringComparison.Ordinal));
        return (Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(rules).Compiled), build.WithTalentSelection("primary_weapon", "talent", "test"));
    }

    private static DummyFightResult PrimerFight((CompiledPackExpressions Pack, BuildSnapshot Build) fixture, bool driven = true) =>
        Run(fixture, Options with { Duration = 30, DriveSimpleBuffs = driven });

    [Fact]
    public void TheNextMagazinesFirstHitDetonatesTheLastMagazinesPrimers()
    {
        var result = PrimerFight(PrimerFixture());
        // The first magazine's 10 hits leave 10 offensive primers; the second magazine's first hit, at 12 s, detonates them: 10 x 100, doubled.
        var blast = Assert.Single(result.FirstFightEvents, entry => entry.Kind == DummyEventKind.TalentBlast);
        Assert.Equal((12, 2000), (blast.Time, blast.Damage));
        // The third magazine's first hit, at 24 s, detonates the second's 10 defensive primers: bonus armor of 10 x 4% of the 10 armor, doubled,
        // and bullet damage to armor x (1 + 2 x 10 x 10%) = x 3 for 5 s, from after the detonating shot's own damage: shots at 25 to 28 s deal
        // 30, the rest 10.
        var granted = Assert.Single(result.FirstFightEvents, entry => entry.Kind == DummyEventKind.BonusArmorGranted);
        Assert.Equal((24, 8), (granted.Time, Math.Round(granted.Damage, 9)));
        var shots = result.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.Shot).ToArray();
        Assert.All(shots, shot => Assert.Equal(shot.Time is > 24 and < 29 ? 30 : 10, shot.Damage, 9));
        Assert.Contains(result.Limitations, note => note.Contains("Test: the weapon's magazines are taken as alternating shoulders", StringComparison.Ordinal));
    }

    [Fact]
    public void PrimersStopAtTheCapAndDoubleOnlyFromTheirCount()
    {
        static double Blast(DummyFightResult result) => Assert.Single(result.FirstFightEvents, entry => entry.Kind == DummyEventKind.TalentBlast).Damage;
        // Capped at 5, doubling at 5: 5 x 100, doubled.
        Assert.Equal(1000, Blast(PrimerFight(PrimerFixture(max: 5, doubleAt: 5))));
        // The magazine's 10 hits leave 10 of a cap of 20: below a doubling count of 15 they deal 10 x 100; from 10 they double.
        Assert.Equal(1000, Blast(PrimerFight(PrimerFixture(max: 20, doubleAt: 15))));
        Assert.Equal(2000, Blast(PrimerFight(PrimerFixture(max: 20, doubleAt: 10))));
    }

    [Fact]
    public void ADetonationKillIsCreditedOnceAsTalentDamage()
    {
        // No armor and 1,000 health: the first magazine deals 100, the shot at 12 s 10 more, and its detonation's 2,000 kills, once.
        var (original, build) = PrimerFixture();
        var stats = original.Pack.Stats.Select(stat => stat.ID switch
        {
            "enemy_target_armor" => stat with { Formula = "0" },
            "enemy_target_health" => stat with { Formula = "1000" },
            _ => stat
        });
        var compiled = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(original.Pack with { Stats = [.. stats] }).Compiled);
        var result = Run((compiled, build), Options with { Duration = 14, DriveSimpleBuffs = true });
        var kill = Assert.Single(result.FirstFightEvents, entry => entry.Kind == DummyEventKind.Kill);
        Assert.Equal(12, kill.Time);
        Assert.Equal(1, result.Kills);
        Assert.Equal(890, Assert.Single(result.FirstFightEvents, entry => entry.Kind == DummyEventKind.TalentBlast).Damage, 9);
        Assert.NotNull(result.TalentDps);
        Assert.True(result.TalentDps!.Mean > 0);
    }

    [Fact]
    public void NoDamageOrNoDriveNoPrimers()
    {
        var none = PrimerFight(PrimerFixture("0"));
        Assert.DoesNotContain(none.FirstFightEvents, entry => entry.Kind is DummyEventKind.TalentBlast or DummyEventKind.BonusArmorGranted);
        Assert.DoesNotContain(none.Limitations, note => note.Contains("alternating shoulders", StringComparison.Ordinal));
        var undriven = PrimerFight(PrimerFixture(), driven: false);
        Assert.DoesNotContain(undriven.FirstFightEvents, entry => entry.Kind is DummyEventKind.TalentBlast or DummyEventKind.BonusArmorGranted);
        Assert.Equal("weapon-stat-invalid", Assert.Throws<SimulationException>(() => PrimerFight(PrimerFixture("-1"))).Code);
    }

    [Fact]
    public void AShoulderSwapsOnlyOnceARoundHasLeft()
    {
        var state = new PrimerState();
        var enemy = new FightEnemy(0, 1, null, 100, 100, 0, 1, [], null);
        Assert.False(state.Defensive("a"));
        // A reload with no round fired since the last swap, as one starting over after a revive, keeps the shoulder.
        state.Reload("a");
        Assert.False(state.Defensive("a"));
        Assert.Null(state.Hit(enemy, "a", 3, 10));
        state.Fired("a");
        state.Reload("a");
        Assert.True(state.Defensive("a"));
        // The defensive shoulder's first hit detonates the 3 offensive primers, then adds its own 2.
        Assert.Equal((false, 3), state.Hit(enemy, "a", 2, 10));
        Assert.Null(state.Hit(enemy, "a", 20, 10));
        state.Fired("a");
        state.Reload("a");
        Assert.Equal((true, 10), state.Hit(enemy, "a", 1, 10));
    }
}
