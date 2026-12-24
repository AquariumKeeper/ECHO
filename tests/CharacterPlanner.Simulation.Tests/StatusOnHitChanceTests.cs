using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>A status rule with applyOnHit that draws a chance and leaves a running status alone (Dragon's Breath, FLATLINE_HANDOFF.md).</summary>
public sealed class StatusOnHitChanceTests : FightTests
{
    private const string Fafnir = "primary_weapon_fafnir", Talent = "weapon_talent_dragon_s_breath";
    // The row ShadeTech proposed, which r283.candidate.1 brings.
    private static SimTriggerDefinition Burn => new()
    {
        Talent = Talent,
        Key = "target_burning",
        On = "hit",
        Kind = "status",
        Status = "burning",
        Duration = 7,
        ApplyOnHit = true,
        Chance = 0.4,
        NoRenew = true
    };

    private static CompiledPackExpressions PackWith(params SimTriggerDefinition[] rules)
    {
        var pack = CommittedPack().Pack;
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with
        {
            Simulation = pack.Simulation with { Triggers = [.. pack.Simulation.Triggers.Where(rule => rule.Talent != Talent), .. rules] }
        }).Compiled);
    }

    private static StatusTriggerState State(SimTriggerDefinition rule, params double[] draws)
    {
        var left = new Queue<double>(draws);
        return new StatusTriggerState(PackWith(rule), [rule]) { HitRoll = left.Dequeue };
    }

    [Fact]
    public void AHitOnABurningEnemyNeitherRenewsItNorDraws()
    {
        // One draw, for the first hit; a second would find the queue empty.
        var state = State(Burn, 0.39, 0.39);
        Assert.True(state.Fire("hit", 0));
        Assert.False(state.Fire("hit", 6.9));
        Assert.Equal(7, state.NextExpiry);
        // It has run out at 7 s, so the next hit draws again and puts on a new one.
        Assert.True(state.Fire("hit", 7));
        Assert.Equal(14, state.NextExpiry);
    }

    [Fact]
    public void WithoutNoRenewAHitRenewsIt()
    {
        var state = State(Burn with { Chance = 1, NoRenew = false });
        Assert.True(state.Fire("hit", 0));
        Assert.False(state.Fire("hit", 5));
        Assert.Equal(12, state.NextExpiry);
    }

    [Fact]
    public void AFailedDrawPutsNothingOn()
    {
        var state = State(Burn, 0.4, 0.99, 0);
        Assert.False(state.Fire("hit", 0));
        Assert.False(state.Fire("hit", 1));
        Assert.Empty(state.Active(1));
        Assert.True(state.Fire("hit", 2));
    }

    [Fact]
    public void AFailedDrawStartsNoCooldown()
    {
        var state = State(Burn with { Every = 20 }, 0.9, 0.1);
        Assert.False(state.Fire("hit", 0));
        Assert.True(state.Fire("hit", 1));
        Assert.False(state.Fire("hit", 9));
    }

    [Fact]
    public void ABurnFromElsewhereHoldsItOff()
    {
        // No draw is queued, so one would throw.
        var state = State(Burn);
        Assert.True(state.ApplyDirect("burning", 3, 0, 1));
        Assert.False(state.Fire("hit", 2));
        Assert.Equal(3, state.NextExpiry);
    }

    [Fact]
    public void ASkillsBurnHoldsItOff()
    {
        // No draw is queued, so one would throw. The burn runs to 4 s; after it a hit draws.
        var state = State(Burn, 0.1);
        state.ApplyFromSkill("burning", 4, 0, 0, rateIsStatus: false);
        Assert.False(state.Fire("hit", 2));
        Assert.True(state.Fire("hit", 4));
    }

    [Fact]
    public void AClosedGateNeitherDrawsNorPutsItOn()
    {
        var state = State(Burn with { WhileKey = "dragon_gate" });
        Assert.False(state.Fire("hit", 0));
    }

    [Fact]
    public void OnlyWonDrawsAreCounted()
    {
        // Every second win: won, lost, won.
        var state = State(Burn with { Count = 2 }, 0.1, 0.9, 0.1);
        Assert.False(state.Fire("hit", 0));
        Assert.False(state.Fire("hit", 1));
        Assert.True(state.Fire("hit", 2));
    }

    [Fact]
    public void ANewEnemyDrawsAfresh()
    {
        var state = State(Burn, 0.1, 0.1);
        Assert.True(state.Fire("hit", 0));
        state.ResetTarget(1);
        Assert.True(state.Fire("hit", 2));
    }

    [Fact]
    public void AChanceNeedsTheFightsStream()
    {
        var refusal = Assert.Throws<SimulationException>(() => new StatusTriggerState(PackWith(Burn), [Burn]).Fire("hit", 0));
        Assert.Equal("trigger-chance-unsupported", refusal.Code);
    }

    [Fact]
    public void OnlyAStatusRuleOnAHitTakesThem()
    {
        Assert.True(Burn.ChanceFits && Burn.NoRenewFits);
        var armed = Burn with { ApplyOnHit = false };
        Assert.False(armed.ChanceFits || armed.NoRenewFits);
        Assert.False((Burn with { Kind = "stacks" }).ChanceFits);
        Assert.False((Burn with { Chance = 0 }).ChanceFits);
        Assert.False((Burn with { Chance = double.NaN }).ChanceFits);
        Assert.Throws<SimulationException>(() => new StatusTriggerState(PackWith(armed), [armed]));
    }

    [Fact]
    public void TheCommittedPackHasTheRow() => Assert.Equal(Burn, CommittedPack().Pack.Simulation.Triggers.Single(rule => rule.Talent == Talent));

    [Fact]
    public void ThePackTakesTheRowAndWritesItBack()
    {
        var loaded = PackValidator.Load(PackWriter.Write(PackWith(Burn).Pack));
        Assert.Empty(loaded.Diagnostics);
        var read = loaded.Compiled!.Pack.Simulation.Triggers.Single(rule => rule.Talent == Talent);
        Assert.Equal((0.4, true, true), (read.Chance, read.NoRenew, read.ApplyOnHit));
    }

    private static DummyFightResult Fight(CompiledPackExpressions pack, string target, string difficulty) => DummyWeaponSimulator.RunAgainstTargets(pack, FafnirBuild(pack.Pack),
        Context.Add("enemy_target", target).Add("enemy_difficulty", difficulty),
        new() { Duration = 120, Mode = SimulationMode.Random, Iterations = 200, Seed = 1, DriveSimpleBuffs = true, Distance = 8, CaptureFirstFightEvents = true },
        cancellationToken: TestContext.Current.CancellationToken);

    private static BuildSnapshot FafnirBuild(GamePack pack)
    {
        var build = BuildSnapshot.Create(pack).WithEquipment("primary_weapon", Fafnir).WithTalentSelection("primary_weapon", "talent", Talent);
        foreach (var core in pack.Items.Single(item => item.ID == Fafnir).AttributeSlots.Where(place => place.ID.StartsWith("core_", StringComparison.Ordinal)))
        {
            var id = core.Choices[0].AttributeID;
            build = build.WithAttributeRoll("primary_weapon", core.ID, new AttributeRoll(id, pack.Attributes.Single(entry => entry.ID == id).Max));
        }
        foreach (var (slot, piece) in new[] { ("backpack", "backpack"), ("chest", "chest"), ("gloves", "gloves"), ("holster", "holster"), ("knees", "kneepads"), ("mask", "mask") })
        { build = build.WithEquipment(slot, $"{slot}_gila_guard_{piece}"); }
        foreach (var place in new[] { "optics", "magazine", "underbarrel" }) { build = build.WithModSelection("primary_weapon", place, $"weapon_mod_{place}_fafnir_{place}"); }
        return build;
    }

    [Theory]
    // Normal and Heroic: no burn, the row's, and ShadeTech's figure for the row (VANGUARD_SOURCE_REVIEW.md section 3). Without the burn the two
    // agree exactly; its draws are the planner's own.
    [InlineData("4", "1", 409840, 430046, 429615)]
    [InlineData("6", "1", 505337, 537505, 538031)]
    [InlineData("4", "4", 490844, 527239, 527940)]
    [InlineData("6", "4", 521077, 554654, 554632)]
    public void FafnirsBurnComesOutAsTheReviewMeasuredIt(string target, string difficulty, double without, double with, double review)
    {
        var (none, played, always) = (Fight(PackWith(), target, difficulty), Fight(CommittedPack(), target, difficulty), Fight(PackWith(Burn with { Chance = 1, NoRenew = false }), target, difficulty));
        Assert.Equal((without, with), (Math.Round(none.TotalDps!.Mean), Math.Round(played.TotalDps!.Mean)));
        Assert.InRange(played.TotalDps.Mean / review, 0.998, 1.002);
        Assert.InRange(played.TotalDps.Mean, none.TotalDps.Mean, always.TotalDps!.Mean);
        Assert.InRange(played.TargetStatusUptime["burning"].Seconds, 1, always.TargetStatusUptime["burning"].Seconds);
        // Its draws are its own: a chance that never comes up leaves every other roll, and so the whole result, as it was.
        Assert.Equal(none.TotalDps.Mean, Fight(PackWith(Burn with { Chance = 1e-12 }), target, difficulty).TotalDps!.Mean);
    }
}
