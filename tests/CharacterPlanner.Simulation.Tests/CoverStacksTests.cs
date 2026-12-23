using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>ADR 0049, stage 3b: counts stepping with the open cover cycle (Umbra Initiative's two branches).</summary>
public sealed class CoverStacksStateTests
{
    private static readonly SimCoverStacks Shadows = new() { Talent = "t", Key = "shadows", GainIn = SimCoverStacks.Cover, OpenKey = "open" };
    private static readonly SimCoverStacks Light = new() { Talent = "t", Key = "light", GainIn = SimCoverStacks.Open };

    private static CoverStacksState State(double open, double cover) => new(new CoverCycle(open, cover, open: true),
        [(Shadows, 10, 50, 2, 0, 0), (Light, 10, 50, 0, 10, 0.008)]);

    [Fact]
    public void EachPhaseStepsOnceASecondFromItsStart()
    {
        // 3.5 s behind cover, then 2.5 s in the open. Behind cover the first count gains at 1, 2 and 3 s; in the open (from 3.5 s) it loses 2 at
        // 4.5 and 5.5 s while the second gains; back behind cover (from 6 s) the first gains again, to its cap, and the second spends 10 a step,
        // repairing 0.8% of max armor each.
        var state = State(2.5, 3.5);
        Assert.Equal(1, state.Due);
        Assert.Equal(0, state.Advance(3.4, downed: false));
        Assert.Equal((30d, 0d), (state.Count(0), state.Count(1)));
        Assert.Equal(3.5, state.Due);
        state.Advance(5.9, downed: false);
        Assert.Equal((26d, 20d), (state.Count(0), state.Count(1)));
        Assert.Equal(0.08, state.Advance(7, downed: false), 12);
        Assert.Equal(0.08, state.Advance(8, downed: false), 12);
        Assert.Equal(0, state.Advance(9, downed: false));
        Assert.Equal((50d, 0d), (state.Count(0), state.Count(1)));
    }

    [Fact]
    public void AStepAtAPhasesEndCountsAndAShortStayStepsNothing()
    {
        // 3 s behind cover: the step due at 3 s, as the player leaves, still counts. 0.5 s in the open steps nothing there.
        var state = State(0.5, 3);
        state.Advance(3.4, downed: false);
        Assert.Equal((30d, 0d), (state.Count(0), state.Count(1)));
        // Back behind cover at 3.5 s: the next step is at 4.5 s.
        Assert.Equal(3.5, state.Due);
        state.Advance(3.5, downed: false);
        Assert.Equal(4.5, state.Due);
    }

    [Fact]
    public void GettingUpInAnotherPhaseRestartsItsClock()
    {
        // Down in the open at 4 s (2 s in the open, 3 s behind cover: open 3 to 5), up at 6.5 s behind cover (from 5): getting up is a move, so
        // the first step is at 7.5 s, not 6. Up in the phase it went down in, the clock runs on.
        var state = State(2, 3);
        state.Advance(4, downed: false);
        state.GotUp(6.5, since: 4);
        Assert.Equal(7.5, state.Due);
        var same = State(2, 3);
        same.Advance(3.2, downed: false);
        same.GotUp(3.6, since: 3.2);
        Assert.Equal(4, same.Due);
    }

    [Fact]
    public void WithNoCountsOnlyTheBoundariesAreDue()
    {
        var state = new CoverStacksState(new CoverCycle(2, 3, open: true), []);
        Assert.Equal(3, state.Due);
        state.Advance(3, downed: false);
        Assert.Equal(5, state.Due);
    }

    [Fact]
    public void NothingStepsWhileDownAndTheOpenKeyFollowsTheCover()
    {
        var state = State(2, 3);
        state.Advance(2, downed: true);
        Assert.Equal(0, state.Count(0));
        state.Advance(3, downed: false);
        Assert.Equal(10, state.Count(0));
        var empty = ImmutableDictionary<string, string>.Empty.Add("open", "true");
        Assert.Equal(("10", false), (state.Context(empty, 2.9)["shadows"], state.Context(empty, 2.9).ContainsKey("open")));
        Assert.Equal("true", state.Context(empty, 3.1)["open"]);
    }
}

public abstract partial class FightTests
{
    // The committed pack, or the same pack without its cover counts.
    private protected static CompiledPackExpressions WithUmbraRows(bool rows = true)
    {
        if (rows) { return CommittedPack(); }
        var pack = CommittedPack().Pack;
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with { Simulation = pack.Simulation with { CoverStacks = [] } }).Compiled);
    }

    private protected static DummyFightResult UmbraFight(CompiledPackExpressions pack, bool open = true, bool fire = false, double duration = 60, int iterations = 3) =>
        DummyWeaponSimulator.RunAgainstTargets(pack, SetBuild(pack.Pack, "gear_set_umbra_initiative", 4),
            Context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon").Add("enemy_target", "6").Add("enemy_difficulty", "4").Add("enemy_hit_rate", fire ? "50" : "0")
                .Add("umbra_light_stacks", "50").Add("umbra_light_active", "true"),
            new()
            {
                Duration = duration,
                Mode = SimulationMode.Random,
                Iterations = iterations,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeIncoming = fire,
                CaptureFirstFightEvents = true,
                OpenSeconds = open ? 4 : null,
                PeekSeconds = open ? null : 4,
                CoverSeconds = 5,
                PeekHitShare = open ? null : 1
            },
            cancellationToken: TestContext.Current.CancellationToken);
}

public sealed class CoverStacksTests : FightTests
{
    // R200's rows (r200.candidate.1): From the Shadows' critical hit and RPM count on the pack's umbra_light_* stats and keys, and Into the
    // Light's armor count on umbra_into_the_light_stacks.
    private static readonly SimCoverStacks ShadowsRow = new()
    {
        Talent = "gear_talent_from_the_shadows_into_the_light",
        Key = "umbra_light_stacks",
        GainIn = SimCoverStacks.Cover,
        Gain = "umbra_light_stack_gain",
        Max = "umbra_light_stack_limit",
        Loss = "umbra_light_normal_decay",
        OpenKey = "umbra_light_active"
    };
    private static readonly SimCoverStacks LightRow = new()
    {
        Talent = "gear_talent_from_the_shadows_into_the_light",
        Key = "umbra_into_the_light_stacks",
        GainIn = SimCoverStacks.Open,
        Gain = "umbra_shadow_stack_gain",
        Max = "umbra_shadow_stack_limit",
        Spend = "umbra_shadow_stack_consumption",
        RepairPerStack = "umbra_shadow_repair_per_stack"
    };

    [Fact]
    public void TheCommittedCoverCountsAreR200s()
    {
        var pack = CommittedPack().Pack;
        Assert.Equal([ShadowsRow, LightRow], pack.Simulation.CoverStacks);
        Assert.Contains(pack.NumericContextInputs, input => input.ID == LightRow.Key && input.Default == 0 && input.Max == 100);
        Assert.All(new[] { "gear_talent_from_the_shadows_into_the_light", "gear_talent_from_the_shadows", "gear_talent_into_the_light" },
            id => Assert.Equal("partial", pack.Talents.Single(entry => entry.ID == id).Coverage!.Status));
        // The set's bonus still reads the count, on the open key.
        var bonus = pack.Sets.Single(set => set.ID == "gear_set_umbra_initiative").Bonuses.SelectMany(row => row.Modifiers)
            .Where(modifier => modifier.RequiresContext?.ContainsKey(ShadowsRow.OpenKey) == true).Select(modifier => modifier.Stat).Order(StringComparer.Ordinal);
        Assert.Equal(["critical_hit_damage", "rate_of_fire"], bonus);
    }

    [Fact]
    public void UmbrasBonusFollowsTheStacksBuiltInCover()
    {
        // Four pieces and the ACR, 5 s behind cover then 4 s in the open: the rows drive the count and the open key in place of the user's 50
        // stacks, always on. Each stay in cover builds 50 (10 a step), and the open phase reads them, losing 2 a step (50 to 44 in its 4 s):
        // a little less than the setting's 50 throughout, well above none.
        var (with, without) = (UmbraFight(WithUmbraRows()), UmbraFight(WithUmbraRows(rows: false)));
        var none = UmbraFight(WithUmbraRows(rows: false) is var bare ? Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(bare.Pack with
        {
            Sets = [.. bare.Pack.Sets.Select(set => set.ID != "gear_set_umbra_initiative" ? set : set with
            {
                Bonuses = [.. set.Bonuses.Select(bonus => bonus with { Modifiers = [.. bonus.Modifiers.Where(modifier => modifier.RequiresContext?.ContainsKey("umbra_light_active") != true)] })]
            })]
        }).Compiled) : bare);
        Assert.True(with.TotalDps!.Mean > none.TotalDps!.Mean * 1.1 && with.TotalDps.Mean < without.TotalDps!.Mean, $"{with.TotalDps.Mean} between {none.TotalDps.Mean} and {without.TotalDps!.Mean}");
        Assert.Contains(with.Limitations, note => note.Contains("umbra_light_stacks steps once a second from each phase's start: 10 gained a step behind cover, up to 50, 2 lost a step", StringComparison.Ordinal));
        // In the peek cycle the rows step aside: the user's settings stand, and the result says so.
        var (peekWith, peekWithout) = (UmbraFight(WithUmbraRows(), open: false), UmbraFight(WithUmbraRows(rows: false), open: false));
        Assert.Equal(peekWithout.TotalDps!.Mean, peekWith.TotalDps!.Mean, 9);
        Assert.Contains(peekWith.Limitations, note => note.Contains("umbra_light_stacks steps with cover only in the open cover cycle; here the user's settings stand", StringComparison.Ordinal));
    }

    [Fact]
    public void IntoTheLightRepairsBehindCoverAsItSpends()
    {
        // Under enemy fire: stacks built in the open (10 a step) are spent behind cover, 10 a step, each repairing 0.8% of max armor. Every such
        // repair lands on a whole second of a cover phase (5 s behind cover from 0, 9, 18, ...), never in the open.
        var pack = WithUmbraRows();
        var result = UmbraFight(pack, fire: true, duration: 40);
        var cycle = new CoverCycle(4, 5, open: true);
        // A spend of 10 repairs 10 x 0.8% of max armor; the open phase's 4 steps build 40, so each later stay spends 10 four times (the
        // armor regeneration's own repairs come in other amounts).
        var maxArmor = BuildResolver.Resolve(pack, SetBuild(pack.Pack, "gear_set_umbra_initiative", 4), Context).Calculation.Stats["character_armor"];
        var repairs = result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.ArmorRepaired && Math.Abs(e.Damage - 0.08 * maxArmor) < 1e-6).ToArray();
        Assert.NotEmpty(repairs);
        Assert.All(repairs, repair =>
        {
            Assert.True(cycle.Behind(repair.Time), $"a repair at {repair.Time}");
            var start = cycle.CoverStart(cycle.Index(repair.Time));
            Assert.Equal(Math.Round(repair.Time - start), repair.Time - start, 9);
        });
        Assert.Equal([10, 11, 12, 13], repairs.Select(repair => repair.Time).Where(time => time < 18));
        // With the backpack's Into the Light (R200) each step spends 20, repairing 16%: the open phase's 4 steps build 80, spent at 10 to 13 s.
        var backpack = SetBuild(pack.Pack, "gear_set_umbra_initiative", 4).WithTalentSelection("backpack", "talent", "gear_talent_into_the_light");
        Assert.Equal(20, BuildResolver.Resolve(pack, backpack, Context).Calculation.Stats["umbra_shadow_stack_consumption"]);
        var raised = DummyWeaponSimulator.RunAgainstTargets(pack, backpack,
            Context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon").Add("enemy_target", "6").Add("enemy_difficulty", "4").Add("enemy_hit_rate", "50"),
            new() { Duration = 18, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, DriveSimpleBuffs = true, IncludeIncoming = true, CaptureFirstFightEvents = true, OpenSeconds = 4, CoverSeconds = 5 },
            cancellationToken: TestContext.Current.CancellationToken);
        var armor = BuildResolver.Resolve(pack, backpack, Context).Calculation.Stats["character_armor"];
        Assert.Equal([10, 11, 12, 13], raised.FirstFightEvents.Where(e => e.Kind == DummyEventKind.ArmorRepaired && Math.Abs(e.Damage - 0.16 * armor) < 1e-6).Select(e => e.Time));
        // The set's repair no longer steps aside in this fight.
        Assert.DoesNotContain(result.Limitations, note => note.Contains("Into the Light's stacks, built in the open", StringComparison.Ordinal));
    }
}
