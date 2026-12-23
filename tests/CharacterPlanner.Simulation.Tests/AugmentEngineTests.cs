using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    private protected static CompiledPackExpressions AugmentRowsPack(string? echo = null, string? refill = null, int rounds = 2, string echoStat = "test_echo_chance",
        string refillStat = "test_refill_chance")
    {
        var pack = CommittedPack().Pack;
        var stats = pack.Stats.Concat([new() { ID = "test_echo_chance", Name = "Test echo chance", Formula = echo ?? "0" }, new() { ID = "test_refill_chance", Name = "Test refill chance", Formula = refill ?? "0" }]);
        var changed = pack with
        {
            Stats = [.. stats],
            Simulation = pack.Simulation with
            {
                HitEchoes = echo is null && echoStat == "test_echo_chance" ? [] : [new() { Augment = "augment_echo", ChanceStat = echoStat }],
                ShotRefills = refill is null && refillStat == "test_refill_chance" ? [] : [new() { Augment = "augment_paradox", ChanceStat = refillStat, Rounds = rounds }]
            }
        };
        Assert.DoesNotContain(PackValidator.Validate(changed).Diagnostics, diagnostic => diagnostic.Severity == "error");
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
    }

    private protected static DummyFightResult AugmentRowsFight(CompiledPackExpressions pack, BuildSnapshot? build = null, bool targets = false, bool driven = true, double duration = 30) =>
        targets
            ? DummyWeaponSimulator.RunAgainstTargets(pack, build ?? Equip(pack.Pack, "primary_weapon_acr"), Context.Add("enemy_target", "1").Add("enemy_difficulty", "1"),
                new() { Duration = duration, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, DriveSimpleBuffs = driven, CaptureFirstFightEvents = true },
                cancellationToken: TestContext.Current.CancellationToken)
            : DummyWeaponSimulator.Run(pack, build ?? Equip(pack.Pack, "primary_weapon_acr"), Context,
                new() { Duration = duration, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, DriveSimpleBuffs = driven, CaptureFirstFightEvents = true },
                cancellationToken: TestContext.Current.CancellationToken);

    // ADR 0068: Amalgam's status on a hit, with a test stat for a fixed chance or the augment's own, and the statuses given.
    private protected static readonly (string Status, double Duration)[] AmalgamSix =
        [("bleeding", 10), ("blinded", 7), ("burning", 7), ("disoriented", 10), ("disrupted", 15), ("shocked", 5)];

    private protected static CompiledPackExpressions HitStatusPack(string chance, double every, params (string Status, double Duration)[] statuses) =>
        HitStatusPack(chance, every, "test_status_chance", statuses);

    private protected static CompiledPackExpressions HitStatusPack(string chance, double every, string chanceStat, (string Status, double Duration)[] statuses)
    {
        var pack = CommittedPack().Pack;
        var changed = pack with
        {
            Stats = [.. pack.Stats, new() { ID = "test_status_chance", Name = "Test status chance", Formula = chance }],
            Simulation = pack.Simulation with
            {
                StatusResistance = [],
                HitStatuses = [new() { Augment = "augment_amalgam", ChanceStat = chanceStat, Every = every,
                    Statuses = [.. statuses.Select(entry => new SimHitStatusEntry { Status = entry.Status, Duration = entry.Duration })] }]
            }
        };
        Assert.DoesNotContain(PackValidator.Validate(changed).Diagnostics, diagnostic => diagnostic.Severity == "error");
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
    }

    private protected static BuildSnapshot AmalgamBuild(GamePack pack) => Augmented(pack, "primary_weapon_acr", ("mask", "augment_amalgam"));

    private protected static DummyFightResult AmalgamFight(CompiledPackExpressions pack, bool driven = true, double duration = 30) =>
        DummyWeaponSimulator.Run(pack, AmalgamBuild(pack.Pack), Context.SetItem("prototype_activity", "0"),
            new() { Duration = duration, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, DriveSimpleBuffs = driven, CaptureFirstFightEvents = true },
            cancellationToken: TestContext.Current.CancellationToken);

    private protected static double Uptime(DummyFightResult result, string status) => Math.Round(result.TargetStatusUptime.GetValueOrDefault(status)?.Seconds ?? 0, 3);
}

/// <summary>
/// ADR 0068's engine: a Prototype augment's second hit (<c>hitEchoes</c>, Echo) and rounds back on a shot (<c>shotRefills</c>, Paradox), in driven
/// fights, each drawn on its own stream against a stat read from the weapon in hand's state. The committed pack has no rows yet, so these add them,
/// with a test stat for a fixed chance where the fight needs one.
/// </summary>
public sealed class AugmentEngineTests : FightTests
{
    private static double Echoed(DummyFightResult result) => result.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.TalentBlast).Sum(entry => entry.Damage);

    [Fact]
    public void EveryPelletEchoingDealsItsDamageTwiceAndChangesNoShot()
    {
        var plain = AugmentRowsFight(AugmentRowsPack());
        var echoed = AugmentRowsFight(AugmentRowsPack(echo: "1"));
        // On the dummy each pellet's copy is what it dealt, as talent damage; the shots, their draws and their damage don't move.
        Assert.Equal(plain.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot), echoed.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot));
        Assert.Equal(echoed.WeaponDps.Mean, echoed.TalentDps!.Mean, 6);
        Assert.Equal(2 * plain.TotalDps!.Mean, echoed.TotalDps!.Mean, 6);
        // One copy for each shot that landed (the ACR has one pellet).
        Assert.Equal(echoed.FirstFightEvents.Count(e => e.Kind == DummyEventKind.Shot && e.Damage > 0), echoed.FirstFightEvents.Count(e => e.Kind == DummyEventKind.TalentBlast));
    }

    [Fact]
    public void AnEchosChanceIsItsShareOfThePellets()
    {
        var echoed = AugmentRowsFight(AugmentRowsPack(echo: "0.25"), duration: 120);
        var share = (double)echoed.FirstFightEvents.Count(e => e.Kind == DummyEventKind.TalentBlast) / echoed.FirstFightEvents.Count(e => e.Kind == DummyEventKind.Shot && e.Damage > 0);
        Assert.InRange(share, 0.2, 0.3);
        // An undriven fight plays no row.
        Assert.Null(AugmentRowsFight(AugmentRowsPack(echo: "1"), driven: false).TalentDps);
    }

    [Fact]
    public void AnEchosKillIsSettledAsABlastsAndShortensTheFight()
    {
        var plain = AugmentRowsFight(AugmentRowsPack(), targets: true);
        var echoed = AugmentRowsFight(AugmentRowsPack(echo: "1"), targets: true);
        Assert.True(echoed.Kills >= plain.Kills * 1.5, $"{echoed.Kills} against {plain.Kills}");
        // Each kill is counted once, whether a bullet or its copy made it, as is its event; the copies are talent damage, the bullets weapon damage.
        Assert.Equal(echoed.Kills, echoed.FirstFightEvents.Count(e => e.Kind == DummyEventKind.Kill));
        Assert.True(Echoed(echoed) > 0 && Echoed(echoed) < echoed.WeaponDps.Mean * 30);
    }

    [Fact]
    public void EveryShotPuttingTwoRoundsBackNeverEmptiesTheMagazine()
    {
        var plain = AugmentRowsFight(AugmentRowsPack());
        Assert.True(plain.Reloads > 0);
        // Rounds back never pass the magazine as loaded, and a shot fired with the last round reloads nothing.
        var refilled = AugmentRowsFight(AugmentRowsPack(refill: "1"));
        Assert.Equal(0, refilled.Reloads);
        Assert.Equal(0, AugmentRowsFight(AugmentRowsPack(refill: "1", rounds: 1)).Reloads);
        // A half chance of two rounds a shot keeps it from emptying as often.
        var half = AugmentRowsFight(AugmentRowsPack(refill: "0.3"));
        Assert.InRange(half.Reloads, 1, plain.Reloads - 1);
    }

    [Fact]
    public void RoundsBackComeOnMissesToo()
    {
        var build = Equip(CommittedPack().Pack, "primary_weapon_acr");
        var context = Context.Add("practical_hit_rate", "0");
        var result = DummyWeaponSimulator.Run(AugmentRowsPack(refill: "1"), build, context,
            new() { Duration = 30, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, DriveSimpleBuffs = true }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(0, result.Reloads);
        Assert.Equal(0, result.WeaponDps.Mean);
    }

    [Theory]
    [InlineData("augment_echo")]
    [InlineData("augment_paradox")]
    public void TheAugmentsFightWhereTheirRowsArePlayed(string augment)
    {
        var pack = augment == "augment_echo" ? AugmentRowsPack(echoStat: "augment_echo") : AugmentRowsPack(refillStat: "augment_paradox");
        var build = Augmented(pack.Pack, "primary_weapon_acr", ("mask", augment), ("chest", augment), ("backpack", augment), ("gloves", augment), ("holster", augment), ("knees", augment));
        var context = Context.SetItem("prototype_activity", "0");
        DummyFightResult Fight(bool driven, CompiledPackExpressions with, BuildSnapshot? worn = null) => DummyWeaponSimulator.Run(with, worn ?? build, context,
            new() { Duration = 60, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, DriveSimpleBuffs = driven, CaptureFirstFightEvents = true },
            cancellationToken: TestContext.Current.CancellationToken);
        var fight = Fight(true, pack);
        if (augment == "augment_echo") { Assert.True(Echoed(fight) > 0); }
        else { Assert.True(fight.Reloads < Fight(true, pack, Augmented(pack.Pack, "primary_weapon_acr")).Reloads); }
        // Without talent triggers, the augment is refused as before.
        Assert.Equal("shot-mechanic-unsupported", Assert.Throws<SimulationException>(() => Fight(false, pack)).Code);
        // The static estimate's rounds back are played where the refill rows account for all of them: with a row of 1 round in place of 2, the rest
        // is unplayed, and the fight refuses.
        if (augment == "augment_paradox")
        { Assert.Equal("shot-mechanic-unsupported", Assert.Throws<SimulationException>(() => Fight(true, AugmentRowsPack(refillStat: "augment_paradox", rounds: 1))).Code); }
    }

    [Fact]
    public void AChanceOutsideAShareIsRefused()
    {
        var refusal = Assert.Throws<SimulationException>(() => AugmentRowsFight(AugmentRowsPack(echo: "1.5")));
        Assert.Equal(("weapon-stat-invalid", "An augment's chance test_echo_chance needs a share from 0 to 1"), (refusal.Code, refusal.Message));
    }

    // ADR 0068: Synesthesia's cut, with a test stat for a fixed chance or the augment's own.
    private static CompiledPackExpressions CooldownCutPack(string chanceStat = "test_cut_chance", string chance = "0")
    {
        var pack = CommittedPack().Pack;
        var changed = pack with
        {
            Stats = [.. pack.Stats, new() { ID = "test_cut_chance", Name = "Test cut chance", Formula = chance }],
            Simulation = pack.Simulation with { HitCooldownCuts = [new() { Augment = "augment_synesthesia", ChanceStat = chanceStat, Seconds = 0.2 }] }
        };
        Assert.DoesNotContain(PackValidator.Validate(changed).Diagnostics, diagnostic => diagnostic.Severity == "error");
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
    }

    [Fact]
    public void ALandedPelletsCutBringsTheSkillBackSooner()
    {
        // Every pellet that lands takes 0.2 s off the Sticky Bomb's cooldown, so it's back sooner and deals more; a chance of 0 changes nothing.
        var build = R242Build("none", cores: false, "skill_explosive_sticky_bomb");
        var cut = R242Fight(build, pack: CooldownCutPack(chance: "1"));
        var none = R242Fight(build, pack: CooldownCutPack());
        var plain = R242Fight(build);
        Assert.True(cut.SkillDps!.Total.Mean > none.SkillDps!.Total.Mean, $"{cut.SkillDps.Total.Mean} vs {none.SkillDps.Total.Mean}");
        Assert.Equal(plain.TotalDps!.Mean, none.TotalDps!.Mean);
    }

    [Fact]
    public void SynesthesiaIsPlayedOnlyWhereItsRowIs()
    {
        var pack = CooldownCutPack(chanceStat: "augment_synesthesia");
        var build = Augmented(pack.Pack, "primary_weapon_acr", ("mask", "augment_synesthesia"));
        DummyFightResult Fight(bool driven, CompiledPackExpressions with) => DummyWeaponSimulator.Run(with, build, Context.SetItem("prototype_activity", "0"),
            new() { Duration = 30, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, DriveSimpleBuffs = driven },
            cancellationToken: TestContext.Current.CancellationToken);
        static bool Silent(DummyFightResult result) => result.Limitations.Any(note => note.StartsWith("These Prototype augments do nothing in fights", StringComparison.Ordinal) &&
            note.Contains("Synesthesia", StringComparison.Ordinal));
        Assert.False(Silent(Fight(true, pack)));
        // Without talent triggers, or without the row, it still does nothing, and the fight says so.
        Assert.True(Silent(Fight(false, pack)));
        var committed = CommittedPack().Pack;
        Assert.True(Silent(Fight(true, Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(committed with
        { Simulation = committed.Simulation with { HitCooldownCuts = [] } }).Compiled))));
    }

    [Fact]
    public void ASuccessPutsAStatusOnAndWaits()
    {
        // Every landed pellet would succeed, but each success starts 5 s without draws: a 1 s blind from the first shot and every 5 s after it,
        // six in 30 s.
        var blinded = AmalgamFight(HitStatusPack("1", 5, ("blinded", 1)));
        Assert.Equal(6, Uptime(blinded, "blinded"));
        // A chance of 0 puts nothing on.
        Assert.Equal(0, Uptime(AmalgamFight(HitStatusPack("0", 5, ("blinded", 1))), "blinded"));
        // With nothing to draw, a build carrying the augment ticks no burn: the fight has no status damage at all.
        Assert.Null(AmalgamFight(HitStatusPack("0", 5, ("burning", 7))).StatusDps);
        // A burn from it ticks the pack's burn damage, as a talent's does.
        var burning = AmalgamFight(HitStatusPack("1", 5, ("burning", 7)));
        Assert.True(Uptime(burning, "burning") > 25);
        Assert.True(burning.StatusDps!.Mean > 0);
        Assert.Equal(blinded.WeaponDps.Mean, burning.WeaponDps.Mean);
    }

    [Fact]
    public void TheStatusIsPickedEvenlyFromTheRow()
    {
        // Over 120 s, 24 successes: each of the six goes on.
        var fight = AmalgamFight(HitStatusPack("1", 5, AmalgamSix), duration: 120);
        Assert.All(AmalgamSix, entry => Assert.True(Uptime(fight, entry.Status) > 0, entry.Status));
        Assert.Equal(0, Uptime(fight, "poisoned"));
        Assert.Equal(0, Uptime(fight, "ensnared"));
    }

    [Fact]
    public void AmalgamIsPlayedOnlyWhereItsRowIs()
    {
        var pack = HitStatusPack("0", 5, "augment_amalgam", AmalgamSix);
        static bool Silent(DummyFightResult result) => result.Limitations.Any(note => note.StartsWith("These Prototype augments do nothing in fights", StringComparison.Ordinal) &&
            note.Contains("Amalgam", StringComparison.Ordinal));
        var played = AmalgamFight(pack, duration: 120);
        Assert.False(Silent(played));
        Assert.True(played.TargetStatusUptime.Where(entry => entry.Key != "any").Sum(entry => entry.Value.Seconds) > 0);
        // Without talent triggers, or without the row, it does nothing, and the fight says so.
        Assert.True(Silent(AmalgamFight(pack, driven: false)));
        var committed = CommittedPack().Pack;
        Assert.True(Silent(AmalgamFight(Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(committed with
        { Simulation = committed.Simulation with { HitStatuses = [] } }).Compiled))));
    }
}
