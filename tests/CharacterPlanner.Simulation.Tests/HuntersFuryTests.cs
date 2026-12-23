using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    private protected static System.Collections.Immutable.ImmutableDictionary<string, string> Empty0 => System.Collections.Immutable.ImmutableDictionary<string, string>.Empty;
}

/// <summary>
/// ADR 0039: Hunter's Fury on the committed rows (R175) and changes of them: its range read from the fight's distance or left to the user, kill
/// stacks whose time a stat gives, and a disorient whose reach a stat gives.
/// </summary>
public sealed class HuntersFuryTests : FightTests
{
    private const string FurySet = "gear_set_hunter_s_fury";
    private const string FuryTalent = "gear_talent_apex_predator";
    private const string FuryRange = "hunter_fury_target_within_15m";
    private const string FuryStacks = "apex_predator_stacks";

    // The committed pack with the set's rows changed: no assumption without a distance, a changed blast, or Status Effects on the set.
    private static CompiledPackExpressions FuryPack(bool assume = true, Func<SimBlastDefinition, SimBlastDefinition>? blast = null, double statusEffects = 0)
    {
        var pack = CommittedPack().Pack;
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with
        {
            Sets = [.. pack.Sets.Select(set => set.ID != FurySet ? set : set with
            {
                Bonuses = [.. set.Bonuses.Select(bonus => bonus.Pieces != 4 ? bonus : bonus with
                { Modifiers = bonus.Modifiers.Add(new() { Stat = "status_effects", Op = ModifierOps.Flat, Value = new(statusEffects) }) })]
            })],
            Simulation = pack.Simulation with
            {
                Triggers = [.. pack.Simulation.Triggers.Select(rule => rule.Talent == FuryTalent ? rule with { AssumeWithoutDistance = assume } : rule)],
                Blasts = [.. pack.Simulation.Blasts.Select(rule => rule.Talent == FuryTalent && blast is not null ? blast(rule) : rule)]
            }
        }).Compiled);
    }

    [Fact]
    public void TheCommittedHuntersFuryRowsAreR175s()
    {
        var pack = CommittedPack().Pack;
        Assert.Equal([
            new SimTriggerDefinition { Talent = FuryTalent, Key = FuryRange, Kind = "distance", Within = 15, AssumeWithoutDistance = true },
            new SimTriggerDefinition { Talent = FuryTalent, Key = FuryStacks, On = "kill", Kind = "stacks", Max = 5, Within = 15, Refresh = true, DurationStat = "apex_predator_stack_duration", AssumeWithoutDistance = true }],
            pack.Simulation.Triggers.Where(rule => rule.Talent == FuryTalent).Select(rule => rule with { WeaponTags = [] }));
        Assert.Equal(["weapon_type_assault_rifle", "weapon_type_smg", "weapon_type_lmg", "weapon_type_rifle", "weapon_type_marksman_rifle", "weapon_type_shotgun", "weapon_type_pistol"],
            pack.Simulation.Triggers.Single(rule => rule.Key == FuryStacks).WeaponTags);
        Assert.Equal(new SimBlastDefinition
        {
            Talent = FuryTalent,
            On = "kill",
            WithinStat = "apex_predator_disorient_radius",
            Status = "disoriented",
            StatusDuration = 3,
            FixedDuration = true,
            TargetWithin = 15,
            WeaponOnly = true
        }, pack.Simulation.Blasts.Single(blast => blast.Talent == FuryTalent));
        // Each stack is a 5% multiplier of its own, for bullets only.
        var modifiers = pack.Sets.Single(set => set.ID == FurySet).Bonuses.Single(bonus => bonus.Pieces == 4).Modifiers.Where(modifier => modifier.Stat == "projectile_weapon_damage_multiplier").ToArray();
        Assert.Equal(6, modifiers.Length);
        Assert.All(modifiers, modifier => Assert.Equal(ModifierOps.Mult, modifier.Op));
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }.Select(count => ($"context_value('{FuryStacks}') >= {count}", new ModifierValue(0.05))),
            modifiers.Where(modifier => modifier.When.Length > 0).Select(modifier => (modifier.When, modifier.Value)));
        Assert.Equal("partial", pack.Talents.Single(talent => talent.ID == FuryTalent).Coverage!.Status);
    }

    [Fact]
    public void OnlyWeaponsKillsGainHuntersFurysStacks()
    {
        // No shot lands, so a sticky bomb makes every kill in range: none gains a stack (the owner's call).
        var pack = CommittedPack();
        var bomb = SetBuild(pack.Pack, FurySet, 4).WithActiveSkillSelection("skill_slot_1", "skill_explosive_sticky_bomb");
        var skill = FuryFight(pack, bomb, 10, hits: 0, skills: true);
        Assert.Contains(skill.FirstFightEvents, entry => entry.Kind == DummyEventKind.Kill);
        Assert.Equal(0, skill.TimedTriggerUptime[FuryStacks].MeanStacks);
        Assert.True(FuryFight(pack, bomb, 10, skills: true).TimedTriggerUptime[FuryStacks].MeanStacks > 1);
    }

    [Fact]
    public void AGrenadesKillGainsHuntersFuryNothing()
    {
        // R271, asked again with R273: a grenade is no weapon on the set's list, so its kills give no stack, with a listed weapon in hand.
        var pack = CommittedPack();
        var build = SetBuild(pack.Pack, FurySet, 4);
        var thrown = FuryFight(pack, build, 10, hits: 0, spacing: 3, grenade: "grenade_concussion");
        Assert.Contains(thrown.FirstFightEvents, entry => entry.Kind == DummyEventKind.Kill);
        Assert.Equal(0, thrown.TimedTriggerUptime[FuryStacks].MeanStacks);
        // Nor does its blast disorient the others, as a gun's kill does.
        Assert.Equal(0, Disoriented(thrown));
        var shot = FuryFight(pack, build, 10, spacing: 3);
        Assert.True(shot.TimedTriggerUptime[FuryStacks].MeanStacks > 1);
        Assert.True(Disoriented(shot) > 0);
    }

    private static DummyFightResult FuryFight(CompiledPackExpressions pack, BuildSnapshot build, double? distance, string setting = "false", int stacks = 0, double? spacing = null, string target = "1",
        double[]? distances = null, int hits = 100, bool skills = false, string? grenade = null) =>
        DummyWeaponSimulator.RunAgainstTargets(pack, build, Context.Add("enemy_target", target).Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0").Add("practical_hit_rate", $"{hits}").Add(FuryRange, setting).Add(FuryStacks, $"{stacks}"), new()
        {
            Duration = 60,
            Mode = SimulationMode.Random,
            Iterations = 1,
            Seed = 1,
            DriveSimpleBuffs = true,
            IncludeIncoming = spacing is not null || skills,
            IncludeSkills = skills,
            EnemiesAtOnce = spacing is null ? null : 3,
            EnemySpacing = spacing,
            Distance = distance,
            TargetDistances = distances is null ? [] : [.. distances],
            Grenade = grenade,
            CaptureFirstFightEvents = true
        }, cancellationToken: TestContext.Current.CancellationToken);

    private static string Fury(DummyFightResult result) => result.Limitations.SingleOrDefault(note => note.StartsWith("This fight has no distance, so these read your setting", StringComparison.Ordinal)) ?? "";

    [Fact]
    public void ARangeThatMayAssumeReadsTheDistanceOrTheUsersSetting()
    {
        var pack = FuryPack();
        Assert.Empty(PackValidator.Validate(pack.Pack).Diagnostics);
        var build = SetBuild(pack.Pack, FurySet, 4);
        // At a distance the fight decides, whatever the user set: in range it has the bonus and gains the stacks, beyond it neither.
        var (near, far) = (FuryFight(pack, build, 10), FuryFight(pack, build, 20));
        foreach (var fight in new[] { near, far }) { Assert.Equal("", Fury(fight)); }
        Assert.Equal(near.WeaponDps.Mean, FuryFight(pack, build, 10, "false", 5).WeaponDps.Mean);
        Assert.Equal(far.WeaponDps.Mean, FuryFight(pack, build, 20, "true", 5).WeaponDps.Mean);
        Assert.True(near.TimedTriggerUptime[FuryStacks].MeanStacks > 3);
        Assert.Equal(0, far.TimedTriggerUptime[FuryStacks].MeanStacks);
        // Right at 15 m is in range.
        Assert.True(FuryFight(pack, build, 15).TimedTriggerUptime[FuryStacks].MeanStacks > 3);
        Assert.Equal(0, FuryFight(pack, build, 15.01).TimedTriggerUptime[FuryStacks].MeanStacks);
        // Without one both rules step aside: the settings hold, the stacks don't move, and the result says so.
        var unset = FuryFight(pack, build, null);
        Assert.EndsWith(": Apex Predator", Fury(unset), StringComparison.Ordinal);
        Assert.DoesNotContain(FuryStacks, unset.TimedTriggerUptime.Keys);
        Assert.True(FuryFight(pack, build, null, "true").WeaponDps.Mean > unset.WeaponDps.Mean);
        Assert.True(FuryFight(pack, build, null, "true", 5).WeaponDps.Mean > FuryFight(pack, build, null, "true").WeaponDps.Mean);
        // One that may not assume refuses a fight without a distance, and takes an event's range as met.
        var strict = FuryPack(assume: false);
        Assert.Equal("distance-required", Assert.Throws<SimulationException>(() => FuryFight(strict, build, null)).Code);
        Assert.Equal(near.WeaponDps.Mean, FuryFight(strict, build, 10).WeaponDps.Mean);
        // An event's rule alone steps aside and is named too.
        var alone = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack.Pack with
        { Simulation = pack.Pack.Simulation with { Triggers = [.. pack.Pack.Simulation.Triggers.Where(rule => rule.Key != FuryRange)] } }).Compiled);
        Assert.EndsWith(": Apex Predator", Fury(FuryFight(alone, build, null)), StringComparison.Ordinal);
        Assert.Equal("", Fury(FuryFight(alone, build, 10)));
        // Targets at their own distances are a distance: some in range, some not.
        var placed = FuryFight(pack, build, null, distances: [10, 20]);
        Assert.Equal("", Fury(placed));
        Assert.InRange(placed.TimedTriggerUptime[FuryStacks].MeanStacks!.Value, 0.5, near.TimedTriggerUptime[FuryStacks].MeanStacks!.Value);
        // Neither key is driven without one, so the gear set note names both.
        Assert.Contains(unset.Limitations, note => note.StartsWith(SetNote, StringComparison.Ordinal) && note.Contains("Hunter's Fury target within 15 m: off", StringComparison.Ordinal) &&
            note.Contains("Apex Predator Stacks: 0", StringComparison.Ordinal));
        Assert.DoesNotContain(near.Limitations, note => note.StartsWith(SetNote, StringComparison.Ordinal));
        // Without the set nothing of it runs.
        Assert.Equal("", Fury(FuryFight(pack, SetBuild(pack.Pack, FurySet, 3), null)));
    }

    [Fact]
    public void AStacksDurationCanComeFromAStat()
    {
        // 10 s, or 30 s with Endless Hunger. Every kill restarts them all; against target 6 a kill takes longer than 10 s.
        var pack = FuryPack();
        foreach (var (build, seconds) in new[] { (SetBuild(pack.Pack, FurySet, 4), 10.0), (WithTalent(pack.Pack, SetBuild(pack.Pack, FurySet, 6), "gear_talent_endless_hunger"), 30) })
        {
            var fight = FuryFight(pack, build, 10, target: "6");
            var kills = fight.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.Kill).Select(entry => entry.Time).Append(fight.Duration).ToArray();
            var gaps = kills.Zip(kills.Skip(1), (first, second) => second - first).ToArray();
            Assert.Contains(gaps, gap => gap > 10.5);
            Assert.Equal(gaps.Sum(gap => Math.Min(seconds, gap)), fight.TimedTriggerUptime[FuryStacks].Seconds, 6);
        }
        // One kill's stack, alone.
        var state = new TimedBuffState([pack.Pack.Simulation.Triggers.Single(rule => rule.Key == FuryStacks) with { AssumeWithoutDistance = false }],
            durations: new Dictionary<string, double> { ["apex_predator_stack_duration"] = 30 });
        state.Fire("kill", 1, weaponTags: new HashSet<string> { "weapon_type_rifle" }, distance: 10);
        Assert.Equal(["1", "1", "0"], new[] { 1, 30.9, 31 }.Select(time => state.Context(Empty0, time)[FuryStacks]));
        Assert.Throws<SimulationException>(() => new TimedBuffState([pack.Pack.Simulation.Triggers.Single(rule => rule.Key == FuryStacks)], durations: new Dictionary<string, double> { ["apex_predator_stack_duration"] = 0 }));
    }

    [Fact]
    public void ABlastsReachCanComeFromAStat()
    {
        // 10 m, or 20 m with Overwhelming Force (build 6644249; 5 m and 10 m before): enemies 12 m apart are disoriented by a neighbour's
        // death only with it.
        var pack = FuryPack();
        double Disoriented(BuildSnapshot build, double spacing) => FuryFight(pack, build, 10, spacing: spacing).TargetStatusUptime.GetValueOrDefault("disoriented")?.Seconds ?? 0;
        var plain = SetBuild(pack.Pack, FurySet, 4);
        var force = WithTalent(pack.Pack, SetBuild(pack.Pack, FurySet, 6), "gear_talent_overwhelming_force");
        Assert.True(Disoriented(plain, 4) > 0);
        Assert.Equal(0, Disoriented(plain, 12));
        Assert.True(Disoriented(force, 12) > 0);
        Assert.Equal(0, Disoriented(force, 22));
        var stat = pack.Pack.Simulation.Blasts.Single(blast => blast.Talent == FuryTalent).WithinStat;
        var wide = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack.Pack with
        {
            Sets = [.. pack.Pack.Sets.Select(set => set.ID != FurySet ? set : set with
            { Bonuses = [.. set.Bonuses.Select(bonus => bonus.Pieces != 4 ? bonus : bonus with { Modifiers = [.. bonus.Modifiers.Select(modifier => modifier.Stat == stat ? modifier with { Value = new(51) } : modifier)] })] })]
        }).Compiled);
        Assert.Equal("trigger-unsupported", Assert.Throws<SimulationException>(() => FuryFight(wide, plain, 10, spacing: 4)).Code);
        // Only a fight where a blast can reach someone reads it.
        Assert.True(FuryFight(wide, plain, 10).WeaponDps.Mean > 0);
    }

    private static double Disoriented(DummyFightResult fight) => fight.TargetStatusUptime.GetValueOrDefault("disoriented")?.Seconds ?? 0;

    [Fact]
    public void ABlastCanNeedItsEnemyNearThePlayer()
    {
        // Kills at 10 m and at 15 m disorient, one further off doesn't; with enemies at their own distances only the near ones' do.
        var pack = FuryPack();
        var build = SetBuild(pack.Pack, FurySet, 4);
        Assert.True(Disoriented(FuryFight(pack, build, 10, spacing: 4)) > 0);
        Assert.True(Disoriented(FuryFight(pack, build, 15, spacing: 4)) > 0);
        Assert.Equal(0, Disoriented(FuryFight(pack, build, 15.01, spacing: 4)));
        // Enemies at their own distances: only the near ones' deaths do, so less than with any distance.
        var any = FuryPack(blast: rule => rule with { TargetWithin = 0 });
        var (some, all) = (Disoriented(FuryFight(pack, build, null, spacing: 4, distances: [20, 10])), Disoriented(FuryFight(any, build, null, spacing: 4, distances: [20, 10])));
        Assert.True(some > 0 && some < all, $"{some} of {all}");
        // Without a distance it never goes off, and the result says so where it could have reached someone; one for any enemy does.
        static string? Off(DummyFightResult fight) => fight.Limitations.SingleOrDefault(note => note.StartsWith("This fight has no distance, so these effects", StringComparison.Ordinal));
        var unset = FuryFight(pack, build, null, spacing: 4);
        Assert.Equal(0, Disoriented(unset));
        Assert.EndsWith(": Apex Predator", Off(unset), StringComparison.Ordinal);
        Assert.Null(Off(FuryFight(pack, build, 10, spacing: 4)));
        Assert.Null(Off(FuryFight(pack, build, null)));
        Assert.Null(Off(FuryFight(any, build, null, spacing: 4)));
        Assert.True(Disoriented(FuryFight(any, build, null, spacing: 4)) > 0);
        // It reads no setting, so alone it isn't among the talents that do.
        var alone = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack.Pack with
        { Simulation = pack.Pack.Simulation with { Triggers = [.. pack.Pack.Simulation.Triggers.Where(rule => rule.Talent != FuryTalent)] } }).Compiled);
        Assert.Equal("", Fury(FuryFight(alone, build, null, spacing: 4)));
        Assert.NotNull(Off(FuryFight(alone, build, null, spacing: 4)));
    }

    [Fact]
    public void ABlastCanNeedAWeaponsKill()
    {
        // No shot lands, so a sticky bomb makes every kill: none disorients, where a blast of any kill's would.
        var bomb = SetBuild(CommittedPack().Pack, FurySet, 4).WithActiveSkillSelection("skill_slot_1", "skill_explosive_sticky_bomb");
        DummyFightResult Fight(bool weaponOnly, int hits) => FuryFight(FuryPack(blast: rule => rule with { WeaponOnly = weaponOnly }), bomb, 10, spacing: 4, hits: hits, skills: true);
        Assert.Contains(Fight(true, 0).FirstFightEvents, entry => entry.Kind == DummyEventKind.Kill);
        Assert.Equal(0, Disoriented(Fight(true, 0)));
        Assert.True(Disoriented(Fight(false, 0)) > 0);
        Assert.True(Disoriented(Fight(true, 100)) > 0);
    }

    [Fact]
    public void AnotherBlastsKillIsNoWeapons()
    {
        // Three enemies 6 m apart: a headshot kill of the first, and Regicide's blast kills the second. The third is 12 m from the first,
        // beyond the disorient's 10 m (build 6644249), and 6 m from the second, whose death, with no weapon behind it, doesn't disorient it.
        var pack = CommittedPack().Pack;
        var build = WithTalent(pack, SetBuild(pack, FurySet, 4), "weapon_talent_regicide");
        double Third(bool weaponOnly)
        {
            // Its blast made deadly, and reaching 8 m (5 m in the pack) so it gets to the second but not the third.
            var fury = FuryPack(blast: rule => rule with { WeaponOnly = weaponOnly }).Pack;
            var deadly = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(fury with
            {
                Stats = [.. fury.Stats.Select(stat => stat.ID == "regicide_blast_damage" ? stat with { Formula = "1000000000" } : stat)],
                Simulation = fury.Simulation with { Blasts = [.. fury.Simulation.Blasts.Select(rule => rule.Talent == "weapon_talent_regicide" ? rule with { Within = 8 } : rule)] }
            }).Compiled);
            var fight = DummyWeaponSimulator.RunAgainstTargets(deadly, build,
                Context.Add("enemy_target", "6").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0").Add("practical_hit_rate", "100").Add("practical_headshot_share", "100")
                    .SetItem(GamePack.WeaponSlotSelector, pack.Items.First(item => item.TalentSlots.Any(slot => slot.Choices.Contains("weapon_talent_regicide"))).Slot), new()
                    {
                        Duration = 60,
                        Mode = SimulationMode.Random,
                        Iterations = 1,
                        Seed = 1,
                        DriveSimpleBuffs = true,
                        IncludeIncoming = true,
                        EnemiesAtOnce = 3,
                        EnemySpacing = 6,
                        EnemiesShrink = true,
                        ClearKills = 3,
                        Distance = 10,
                        CaptureFirstFightEvents = true
                    }, cancellationToken: TestContext.Current.CancellationToken);
            Assert.Contains(fight.FirstFightEvents, entry => entry.Kind == DummyEventKind.TalentBlast);
            return Disoriented(fight);
        }
        Assert.Equal(0, Third(true));
        Assert.True(Third(false) > 0);
    }

    [Fact]
    public void ABlastsStatusCanLastAFixedTime()
    {
        // Status Effects lengthen a blast's status, but not a fixed one's 3 s.
        var build = SetBuild(CommittedPack().Pack, FurySet, 4);
        double Held(bool isFixed, double statusEffects) =>
            Disoriented(FuryFight(FuryPack(blast: rule => rule with { FixedDuration = isFixed }, statusEffects: statusEffects), build, 10, spacing: 4, target: "6"));
        Assert.True(Held(true, 0) > 0);
        Assert.Equal(Held(true, 0), Held(true, 1));
        Assert.Equal(Held(true, 0), Held(false, 0));
        Assert.True(Held(false, 1) > Held(false, 0));
    }
}
