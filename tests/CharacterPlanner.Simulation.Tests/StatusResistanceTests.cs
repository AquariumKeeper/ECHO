using System.Collections.Immutable;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0075's enemy status resistance (<c>simulation.statusResistance</c>), on Amalgam's fixture: an ACR whose every landed pellet would put
/// a 1 s blind on, each success starting 5 s without draws, six in 30 s. These put a row of their own in
/// place of the committed pack's, with a test stat for the blind's resistance.
/// </summary>
public sealed class StatusResistanceTests : FightTests
{
    private static CompiledPackExpressions ResistancePack(string resistance, double duration = 1, string? cut = null)
    {
        var amalgam = HitStatusPack("1", 5, ("blinded", duration)).Pack;
        StatDefinition[] cutStats = cut is null ? [] : [new() { ID = "test_resistance_cut", Name = "Test resistance cut", Formula = cut }];
        var changed = amalgam with
        {
            Stats = [.. amalgam.Stats, new() { ID = "test_blind_resistance", Name = "Test blind resistance", Formula = resistance }, .. cutStats],
            Simulation = amalgam.Simulation with
            {
                StatusResistance = [new() { Status = "blinded", Stat = "test_blind_resistance" }],
                HitResistanceCuts = cut is null ? [] : [new() { Talent = "weapon_talent_primer_rounds", Status = "blinded", Cut = "test_resistance_cut", Seconds = 5 }]
            }
        };
        Assert.DoesNotContain(PackValidator.Validate(changed).Diagnostics, diagnostic => diagnostic.Severity == "error");
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
    }

    private static DummyFightResult ResistanceFight(CompiledPackExpressions pack, int target, ImmutableArray<int> sequence = default) =>
        DummyWeaponSimulator.RunAgainstTargets(pack, AmalgamBuild(pack.Pack), Context.SetItem("prototype_activity", "0").SetItem("enemy_target", target.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new() { Duration = 30, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, DriveSimpleBuffs = true, TargetSequence = sequence },
            cancellationToken: TestContext.Current.CancellationToken);

    [Theory]
    [InlineData("0", 6)]
    [InlineData("0.25", 6 * 0.75)]
    [InlineData("0.5", 6 * 0.5)]
    [InlineData("-0.5", 6 * 1.5)]
    [InlineData("0.6", 0)]
    [InlineData("1", 0)]
    [InlineData("1.5", 0)]
    public void AStatusLastsWhatTheEnemysResistanceLeavesAboveTheFloor(string resistance, double uptime)
    {
        // Six 1 s blinds: each lasts 1 − resistance, below 0 lengthening it; at 0.6 one would last 0.4 s, under the 0.5 s floor, and at 1
        // or more the enemy is immune. The shots don't move.
        var plain = AmalgamFight(HitStatusPack("1", 5, ("blinded", 1)));
        var resisted = AmalgamFight(ResistancePack(resistance));
        Assert.Equal(uptime, Uptime(resisted, "blinded"), 9);
        Assert.Equal(plain.WeaponDps.Mean, resisted.WeaponDps.Mean);
        Assert.Contains(resisted.Limitations, note => note.StartsWith("Enemies resist the statuses the player puts on them", StringComparison.Ordinal));
        Assert.DoesNotContain(plain.Limitations, note => note.StartsWith("Enemies resist", StringComparison.Ordinal));
    }

    [Fact]
    public void WithoutTheRowNothingIsResistedOrFloored()
    {
        // A 0.25 s blind goes on without the row; with it, at resistance 0, it's under the floor.
        Assert.Equal(6 * 0.25, Uptime(AmalgamFight(HitStatusPack("1", 5, ("blinded", 0.25))), "blinded"), 9);
        Assert.Equal(0, Uptime(AmalgamFight(ResistancePack("0", duration: 0.25)), "blinded"));
    }

    [Fact]
    public void ACutComesOffTheEnemysResistance()
    {
        // At 0.25, the first blind goes on before the first hit's cut, 0.75 s; the five after, under a 0.5 cut, last 1 − (0.25 − 0.5).
        var cut = AmalgamFight(ResistancePack("0.25", cut: "0.5"));
        Assert.Equal(0.75 + 5 * 1.25, Uptime(cut, "blinded"), 9);
        Assert.Contains(cut.Limitations, note => note.Contains("comes off that enemy's own resistance", StringComparison.Ordinal));
        // On an immune enemy a cut of 0.5 still leaves it immune: 1.5 − 0.5 is 1.
        Assert.Equal(0, Uptime(AmalgamFight(ResistancePack("1.5", cut: "0.5")), "blinded"));
    }

    [Fact]
    public void EachEnemyResistsWithItsOwnProfile()
    {
        // The resistance is 0.5 against profile 6 alone. With profile 4 chosen, a sequence of profile 6 halves the blinds, and one of
        // profile 4 resists nothing; with profile 6 chosen and no sequence, the chosen target's halves them.
        var pack = ResistancePack("context_value('enemy_target') >= 6 ? 0.5 : 0");
        var unresisted = ResistancePack("0");
        var sixes = Uptime(ResistanceFight(unresisted, 4, [6]), "blinded");
        Assert.True(sixes > 0);
        Assert.Equal(sixes * 0.5, Uptime(ResistanceFight(pack, 4, [6]), "blinded"), 9);
        Assert.Equal(Uptime(ResistanceFight(unresisted, 4, [4]), "blinded"), Uptime(ResistanceFight(pack, 4, [4]), "blinded"), 9);
        Assert.Equal(Uptime(ResistanceFight(unresisted, 6), "blinded") * 0.5, Uptime(ResistanceFight(pack, 6), "blinded"), 9);
        Assert.Equal(Uptime(ResistanceFight(unresisted, 4), "blinded"), Uptime(ResistanceFight(pack, 4), "blinded"), 9);
    }

    [Fact]
    public void TheRowValidatesAndRoundTrips()
    {
        var pack = ResistancePack("0.25").Pack;
        var read = Assert.IsType<GamePack>(PackReader.Read(PackWriter.Write(pack)).Pack);
        Assert.Equal(pack.Simulation.StatusResistance, read.Simulation.StatusResistance);
        foreach (var (rows, path) in new (ImmutableArray<SimStatusResistance>, string)[]
        {
            ([new() { Status = "stunned", Stat = "test_blind_resistance" }], ".status"),
            ([new() { Status = "blinded", Stat = "test_blind_resistance" }, new() { Status = "blinded", Stat = "test_blind_resistance" }], ".status"),
            ([new() { Status = "blinded", Stat = "no_such_stat" }], ".stat")
        })
        {
            var bad = pack with { Simulation = pack.Simulation with { StatusResistance = rows } };
            Assert.Contains(PackValidator.Validate(bad).Diagnostics, d => d.Path.StartsWith("simulation.statusResistance", StringComparison.Ordinal) &&
                d.Path.EndsWith(path, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void ALengthAlreadyScaledStillMeetsTheReceiversResistance()
    {
        // A spread or a skill's control status is put on unscaled by the player's factors, but the receiver resists it.
        var statuses = new StatusTriggerState(CommittedPack(), []);
        statuses.Hold(new TargetStatuses { Resistances = new Dictionary<string, double> { ["blinded"] = 0.5, ["shocked"] = 1 } });
        Assert.True(statuses.ApplyDirect("blinded", 2, 0, 1, scale: false));
        Assert.Equal(1, statuses.Application("blinded")!.Value.Until);
        // 0.9 s at 0.5 is 0.45 s, under the floor: not put on, and the blind already on isn't touched.
        Assert.False(statuses.ApplyDirect("blinded", 0.9, 0.5, 1, scale: false));
        Assert.Equal(1, statuses.Application("blinded")!.Value.Until);
        // Scaled, the player's factor of 2 and the resistance both apply: 2 s × 2 × 0.5.
        Assert.True(statuses.ApplyDirect("blinded", 2, 10, 2));
        Assert.Equal(12, statuses.Application("blinded")!.Value.Until);
        // Immune, and a status named by no row resists nothing.
        Assert.False(statuses.ApplyDirect("shocked", 5, 20, 1));
        Assert.True(statuses.ApplyDirect("ensnared", 2, 20, 1, scale: false));
        Assert.Equal(22, statuses.Application("ensnared")!.Value.Until);
    }

    [Fact]
    public void AnUnscaledPutTakesTheCutAsItStartsAndKeepsItsShareWhileRunning()
    {
        var statuses = new StatusTriggerState(CommittedPack(), []);
        statuses.Hold(new TargetStatuses { Resistances = new Dictionary<string, double> { ["burning"] = 0.5 } });
        // A spread starting under a 0.5 cut: 2 s × (1 − (0.5 − 0.5)).
        statuses.CutResistance("burning", 0.5, 3);
        Assert.True(statuses.ApplyDirect("burning", 2, 0, 1, scale: false));
        Assert.Equal(2, statuses.Application("burning")!.Value.Until);
        // A burn starting at 10 s with no cut takes 0.5; a spread onto it at 11 s, under a new cut, extends by the share it started with.
        Assert.True(statuses.ApplyDirect("burning", 4, 10, 1, scale: false));
        Assert.Equal(12, statuses.Application("burning")!.Value.Until);
        statuses.CutResistance("burning", 0.5, 20);
        Assert.True(statuses.ApplyDirect("burning", 4, 11, 1, scale: false));
        Assert.Equal(13, statuses.Application("burning")!.Value.Until);
        // A refresh under the floor doesn't extend it: 0.8 s × 0.5 is 0.4 s, though the enemy's share now would be 1.
        Assert.False(statuses.ApplyDirect("burning", 0.8, 12, 1, scale: false));
        Assert.Equal(13, statuses.Application("burning")!.Value.Until);
    }
}

public sealed class StatusTriggerStateResistanceTests
{
    [Theory]
    [InlineData("shot", 0.5, 1, 3.5, 0)]
    [InlineData("second", 0.5, 1, 3.5, 0)]
    [InlineData("second", 0.95, 0.25, 0, 7.5)]
    public void ATalentsStatusMeetsTheHeldEnemysResistance(string on, double burning, double bleeding, double burnSeconds, double bleedSeconds)
    {
        // Ignited's 7 s burn and Sadist's 10 s bleed, armed by a shot and put on by the hit after, or put on at once on a whole second.
        var files = Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "packs", "division-2"))
            .ToDictionary(path => Path.GetFileName(path), path => (ReadOnlyMemory<byte>)File.ReadAllBytes(path));
        var original = Assert.IsType<CompiledPackExpressions>(PackValidator.Load(files).Compiled);
        var rules = original.Pack.Simulation.Triggers.Where(rule => rule.Talent is "weapon_talent_ignited" or "weapon_talent_sadist")
            .Select(rule => rule with { Also = [], NotSkills = [], AnyEnemy = false, On = on, Count = 0 }).ToImmutableArray();
        var pack = original with { Pack = original.Pack with { Simulation = original.Pack.Simulation with { Triggers = rules } } };
        var state = new StatusTriggerState(pack, rules);
        state.Hold(new TargetStatuses { Resistances = new Dictionary<string, double> { ["burning"] = burning, ["bleeding"] = bleeding } });
        state.Fire(on, 0);
        if (on == "shot") { state.Fire("hit", 1); }
        var seconds = state.UptimeSeconds(20);
        Assert.Equal(burnSeconds, seconds["burning"], 9);
        Assert.Equal(bleedSeconds, seconds["bleeding"], 9);
        Assert.True(state.MetResistance);
    }
}

/// <summary>ADR 0075, stage 2: a skill's own status on the enemy being shot, which its schedule times.</summary>
public sealed partial class IncomingFightTests
{
    // A Burn Sticky Bomb's shape (an impact, then a burn 4 a second for 3 s), or a Stinger Hive's (2 s of stings at 10, and the burn from
    // the first until 3 s after the last), against a burning resistance.
    private static double ResistedSkillTicks(string resistance, bool stinger = false, bool driven = true)
    {
        var (original, build) = stinger ? IncomingSkillFixture(impact: "0", rate: "10", window: "2", cooldown: "20", changes: LongFight)
            : IncomingSkillFixture(impact: "5", cooldown: "20", changes: LongFight);
        var pack = WithSkillStatus(original, rule => stinger ? rule with { Status = "burning", StatusRate = "status_rate", StatusWindow = "status_window" }
            : rule with { Rate = "", Window = "", Status = "burning", StatusRate = "status_rate", StatusWindow = "status_window" });
        var rules = pack.Pack with
        {
            Stats = [.. pack.Pack.Stats, new() { ID = "burn_resistance", Formula = resistance }],
            Simulation = pack.Pack.Simulation with { StatusResistance = [new() { Status = "burning", Stat = "burn_resistance" }] }
        };
        return SkillTicks(Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(rules).Compiled), build, 10, driven);
    }

    [Theory]
    [InlineData("0", 4 * 3)]
    [InlineData("0.5", 4 * 1.5)]
    [InlineData("0.9", 0)]
    [InlineData("1", 0)]
    [InlineData("-0.5", 4 * 3)]
    public void ASkillsOwnStatusLastsWhatTheResistanceLeavesAfterItsLastApplication(string resistance, double ticks)
    {
        // The burn's 3 s after the impact shrink to 3 × (1 − resistance); one application under 0.5 s, or an immune enemy, takes none, and a
        // resistance below 0 doesn't run it past its schedule. Fights with skills resist it whether driven or not.
        Assert.Equal(ticks, ResistedSkillTicks(resistance), 6);
        Assert.Equal(ticks, ResistedSkillTicks(resistance, driven: false), 6);
    }

    [Fact]
    public void ASkillApplyingItsStatusKeepsItOnUntilItsLastApplication()
    {
        // The stings deal their 20 as before; the burn runs through the 2 s of stings and 1.5 s after the last.
        Assert.Equal(20 + 4 * 5, ResistedSkillTicks("0", stinger: true), 6);
        Assert.Equal(20 + 4 * 3.5, ResistedSkillTicks("0.5", stinger: true), 6);
        Assert.Equal(20, ResistedSkillTicks("1", stinger: true), 6);
    }

    [Fact]
    public void ASkillsStatusEndsByItsShareAtItsLastApplication()
    {
        var statuses = new StatusTriggerState(IncomingSkillFixture().Pack, []);
        statuses.Hold(new TargetStatuses { Resistances = new Dictionary<string, double> { ["burning"] = 0.85 } });
        // Applied until 2 s with a 3 s window, under a 0.5 cut: 2 + 3 × 0.65. Below 0 it doesn't pass the schedule's end; a schedule
        // lengthened past its window keeps the lengthening, less the share; immune, none.
        statuses.CutResistance("burning", 0.5, 1);
        Assert.Equal(2 + 3 * 0.65, statuses.SkillUntil("burning", 5, 2, 3, 0)!.Value, 9);
        Assert.Equal(5, new StatusTriggerState(IncomingSkillFixture().Pack, []).SkillUntil("burning", 5, 2, 3, 0));
        var lengthened = new StatusTriggerState(IncomingSkillFixture().Pack, []);
        lengthened.Hold(new TargetStatuses { Resistances = new Dictionary<string, double> { ["burning"] = 0 } });
        Assert.Equal(9, lengthened.SkillUntil("burning", 9, 2, 3, 0));
        lengthened.Hold(new TargetStatuses { Resistances = new Dictionary<string, double> { ["burning"] = -0.5 } });
        Assert.Equal(5, lengthened.SkillUntil("burning", 5, 2, 3, 0));
        lengthened.Hold(new TargetStatuses { Resistances = new Dictionary<string, double> { ["burning"] = 1 } });
        Assert.Null(lengthened.SkillUntil("burning", 5, 2, 3, 0));
        // Once the cut has ended, a new application (0.15 × 3 s, under the floor) doesn't go on; the burn already on still deals to its end.
        Assert.Equal(4 * 1, statuses.DealSkillStatus("burning", 4, 0, 1, 2 + 3 * 0.65, applying: true, out var newlyOn), 9);
        Assert.True(newlyOn);
        Assert.Null(statuses.SkillUntil("burning", 5, 2, 3, 1));
        Assert.Equal(4 * 2.95, statuses.DealSkillStatus("burning", 4, 1, 4, 5, applying: false, out _), 9);
    }
}
