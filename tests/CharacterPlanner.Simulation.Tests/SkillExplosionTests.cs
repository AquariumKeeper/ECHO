using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    private protected static (double Time, double Damage)[] Explosions(DummyFightResult result) =>
        [.. result.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.TalentBlast).Select(entry => (Math.Round(entry.Time, 6), Math.Round(entry.Damage, 3)))];
}

/// <summary>ADR 0067: explosions from the skills the player throws (Explosive Delivery), in driven fights with skills, on a row of their own.</summary>
public sealed class SkillExplosionTests : FightTests
{
    private const string ExplosiveDelivery = "gear_talent_explosive_delivery";
    private const string AssaultTurret = "skill_assault_turret";

    // R239's values, on a turret out 12 s, for 100,000 an explosion; the committed pack has no rows yet.
    private static SimSkillExplosion ExplosionRow(double every = 0) => new()
    {
        Talent = ExplosiveDelivery,
        Agents = [new() { Skill = AssaultTurret, Seconds = 12 }],
        Amount = "test_explosion",
        Delay = 1.5,
        Within = 5,
        Full = 1,
        Edge = 0.5,
        Beyond = 3,
        Every = every
    };

    private static CompiledPackExpressions ExplosionPack(SimSkillExplosion? row, string amount = "100000")
    {
        var pack = CommittedPack().Pack;
        pack = pack with
        {
            Stats = [.. pack.Stats, new StatDefinition { ID = "test_explosion", Name = "Test Explosion", Formula = amount }],
            Simulation = pack.Simulation with { SkillExplosions = row is null ? [] : [row] }
        };
        Assert.DoesNotContain(PackValidator.Validate(pack).Diagnostics, d => d.Severity == "error");
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack).Compiled);
    }

    // A build with the talent and a skill, no shot hitting, an enemy that lasts, unless changed.
    private static DummyFightResult ExplosionFight(CompiledPackExpressions pack, string skill = AssaultTurret, DummyFightOptions? options = null, string target = "6", bool withSkills = true)
    {
        var build = WithTalent(pack.Pack, Equip(pack.Pack, "primary_weapon_acr"), ExplosiveDelivery).WithActiveSkillSelection("skill_slot_1", skill);
        return DummyWeaponSimulator.RunAgainstTargets(pack, build, Context.Add("enemy_target", target).Add("enemy_difficulty", "4").Add("practical_hit_rate", "0").Add("enemy_hit_rate", "0"),
            (options ?? new() { DriveSimpleBuffs = true, IncludeIncoming = true, Duration = 20 }) with { Mode = SimulationMode.Random, Iterations = 1, Seed = 1, IncludeSkills = withSkills, CaptureFirstFightEvents = true },
            cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public void AThrownSkillExplodesOnceItsDelayIsUp()
    {
        var result = ExplosionFight(ExplosionPack(ExplosionRow()));
        Assert.Equal([(1.5, 100000d)], Explosions(result));
        Assert.Equal(100000d / 20, result.TalentDps!.Mean, 6);
        Assert.Contains("Explosive Delivery explodes 1.5 s after each use of Assault Turret, around the enemy being shot then (assumed thrown at it), dealing its damage there and its share to " +
            "others within 5 m; not with that enemy within 3 m of you as it's used (with no distance set, it's farther). It's your own damage, not a skill's hit, and with nobody being shot it hits nobody", result.Limitations);
        // Without the row the talent does nothing, and everything else is the same.
        var plain = ExplosionFight(ExplosionPack(null));
        Assert.Empty(Explosions(plain));
        Assert.Equal(plain.SkillDps!.Total.Mean, result.SkillDps!.Total.Mean, 6);
    }

    [Fact]
    public void ARepeatingExplosionGoesOnWhileItsSkillIsOut()
    {
        // The turret lives 12 s here, so its explosions at 1.5, 6.5 and 11.5 s are its last.
        Assert.Equal([1.5, 6.5, 11.5], Explosions(ExplosionFight(ExplosionPack(ExplosionRow(every: 5)))).Select(entry => entry.Time));
        // One out no longer than the delay explodes once.
        Assert.Equal([1.5], Explosions(ExplosionFight(ExplosionPack(ExplosionRow(every: 5) with { Agents = [new() { Skill = AssaultTurret, Seconds = 1.5 }] }))).Select(entry => entry.Time));
        // With no life of its own the use's window is it: the turret stays out past this fight.
        Assert.Equal([1.5, 6.5, 11.5, 16.5], Explosions(ExplosionFight(ExplosionPack(ExplosionRow(every: 5) with { Agents = [new() { Skill = AssaultTurret }] }))).Select(entry => entry.Time));
    }

    [Fact]
    public void AnExplosionReachesTheOthersNearItForLess()
    {
        DummyFightOptions Group(double? spacing) => new() { DriveSimpleBuffs = true, IncludeIncoming = true, Duration = 5, EnemiesAtOnce = 4, EnemySpacing = spacing };
        // Neighbours 2 m apart: the one being shot in full, then 87.5% at 2 m and 62.5% at 4 m; the fourth is out of reach.
        Assert.Equal([100000d, 87500, 62500], Explosions(ExplosionFight(ExplosionPack(ExplosionRow()), options: Group(2))).Select(entry => entry.Damage));
        Assert.Equal([100000d, 100000], Explosions(ExplosionFight(ExplosionPack(ExplosionRow() with { Within = 1 }), options: Group(1))).Select(entry => entry.Damage));
        Assert.Equal([100000d, 50000], Explosions(ExplosionFight(ExplosionPack(ExplosionRow()), options: Group(5))).Select(entry => entry.Damage));
        Assert.Equal([100000d], Explosions(ExplosionFight(ExplosionPack(ExplosionRow()), options: Group(null))).Select(entry => entry.Damage));
    }

    [Theory]
    [InlineData(3, 0)]
    [InlineData(3.5, 1)]
    public void ASkillThrownTooNearThePlayerSetsOffNothing(double distance, int count) =>
        Assert.Equal(count, Explosions(ExplosionFight(ExplosionPack(ExplosionRow(every: 0)), options: new() { DriveSimpleBuffs = true, IncludeIncoming = true, Duration = 5, Distance = distance })).Length);

    [Fact]
    public void ALockoutHoldsTheUsesAfter()
    {
        // The seeker's uses come a cooldown apart, so a 60 s lockout leaves only some of them.
        var row = ExplosionRow() with { Agents = [new() { Skill = "skill_explosive_seeker_mine" }] };
        DummyFightOptions options = new() { DriveSimpleBuffs = true, IncludeIncoming = true, Duration = 100 };
        var every = Explosions(ExplosionFight(ExplosionPack(row), "skill_explosive_seeker_mine", options));
        var locked = Explosions(ExplosionFight(ExplosionPack(row with { LockoutSkills = ["skill_explosive_seeker_mine"], Lockout = 60 }), "skill_explosive_seeker_mine", options));
        Assert.True(every.Length > 2);
        Assert.InRange(locked.Length, 1, every.Length - 1);
        Assert.All(locked.Zip(locked.Skip(1)), pair => Assert.True(pair.Second.Time >= pair.First.Time + 60));
    }

    [Fact]
    public void AnExplosionsKillIsAKillLikeAStatuss()
    {
        // Nothing else hurts them: no shot hits, and a Decoy, which no enemy hits, deals nothing. The second use comes after the fight.
        var decoy = ExplosionRow(every: 5) with { Agents = [new() { Skill = "skill_decoy", Seconds = 30 }] };
        DummyFightOptions Fight(int? atOnce) => new() { DriveSimpleBuffs = true, IncludeIncoming = true, Duration = 20, EnemiesAtOnce = atOnce, EnemySpacing = atOnce is null ? null : 1 };
        var alone = ExplosionFight(ExplosionPack(decoy, amount: "100000000"), "skill_decoy", Fight(null), target: "1");
        Assert.Equal(4, alone.Kills);
        Assert.Equal([1.5, 6.5, 11.5, 16.5], alone.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.Kill).Select(entry => Math.Round(entry.Time, 6)));
        // Three standing 1 m apart all die at once, each time; the hit is cut to the health each had.
        var group = ExplosionFight(ExplosionPack(decoy, amount: "100000000"), "skill_decoy", Fight(3), target: "1");
        Assert.Equal(12, group.Kills);
        Assert.Equal(group.TotalDps!.Mean, group.TalentDps!.Mean, 6);
    }

    [Fact]
    public void TwoExplosionsAtOnceSettleOneAfterTheOther()
    {
        // Two skills used as the fight starts: the first explosion kills all three, and the second finds whoever has come by then.
        var pack = ExplosionPack(ExplosionRow() with { Agents = [new() { Skill = "skill_decoy" }, new() { Skill = "skill_booster_hive" }] }, amount: "100000000");
        var build = WithTalent(pack.Pack, Equip(pack.Pack, "primary_weapon_acr"), ExplosiveDelivery).WithActiveSkillSelection("skill_slot_1", "skill_decoy")
            .WithActiveSkillSelection("skill_slot_2", "skill_booster_hive");
        var context = Context.Add("enemy_target", "1").Add("enemy_difficulty", "4").Add("practical_hit_rate", "0").Add("enemy_hit_rate", "0");
        DummyFightOptions options = new() { DriveSimpleBuffs = true, IncludeIncoming = true, IncludeSkills = true, Duration = 5, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, EnemiesAtOnce = 3, EnemySpacing = 1 };
        DummyFightResult Fight(double retarget) => DummyWeaponSimulator.RunAgainstTargets(pack, build, context, options, retarget, TestContext.Current.CancellationToken);
        Assert.Equal(6, Fight(0).Kills);
        Assert.Equal(3, Fight(1).Kills);
    }

    [Fact]
    public void ExplosionsNeedTalentTriggersAndASkillThatIsThrown()
    {
        var pack = ExplosionPack(ExplosionRow());
        var undriven = ExplosionFight(pack, options: new() { Duration = 20, IncludeIncoming = true });
        Assert.Empty(Explosions(undriven));
        Assert.Contains("Explosive Delivery's explosions come only in fights with skills and talent triggers, under enemy fire", undriven.Limitations);
        Assert.Contains("Explosive Delivery's explosions come only in fights with skills and talent triggers, under enemy fire", ExplosionFight(pack, withSkills: false).Limitations);
        var other = ExplosionFight(pack, "skill_explosive_sticky_bomb");
        Assert.Empty(Explosions(other));
        Assert.Contains("Explosive Delivery explodes at no skill in this fight", other.Limitations);
    }

    [Fact]
    public void ExplosionsLandDuringReloadsAndChangeNoShot()
    {
        // Through an empty magazine's reloads, the same shots at the same times with the explosions and without.
        DummyFightOptions options = new() { DriveSimpleBuffs = true, IncludeIncoming = true, Duration = 60 };
        var row = ExplosionRow(every: 0.5) with { Agents = [new() { Skill = AssaultTurret }] };
        var result = ExplosionFight(ExplosionPack(row), options: options);
        var plain = ExplosionFight(ExplosionPack(null), options: options);
        Assert.True(Explosions(result).Length > 50);
        Assert.True(result.Reloads > 2);
        static (DummyEventKind, double)[] Weapon(DummyFightResult fight) => [.. fight.FirstFightEvents.Where(entry => entry.Kind is DummyEventKind.Shot or DummyEventKind.ReloadStarted or DummyEventKind.ReloadCompleted)
            .Select(entry => (entry.Kind, Math.Round(entry.Time, 9)))];
        Assert.Equal(Weapon(plain), Weapon(result));
        Assert.Equal(result.FirstFightEvents.Select(entry => entry.Time).Order(), result.FirstFightEvents.Select(entry => entry.Time));
    }

    [Fact]
    public void SkillExplosionRowsValidateAndRoundTrip()
    {
        var row = ExplosionRow(every: 5) with { LockoutSkills = [AssaultTurret], Lockout = 5 };
        var pack = ExplosionPack(row).Pack;
        Assert.Equivalent(row, Assert.Single(PackValidator.Load(PackWriter.Write(pack)).Compiled!.Pack.Simulation.SkillExplosions), strict: true);
        // A row with only what it must have.
        var bare = new SimSkillExplosion { Talent = ExplosiveDelivery, Agents = [new() { Skill = AssaultTurret }], Amount = "test_explosion", Delay = 1, Within = 5 };
        Assert.Equivalent(bare, Assert.Single(PackValidator.Load(PackWriter.Write(ExplosionPack(bare).Pack)).Compiled!.Pack.Simulation.SkillExplosions), strict: true);
        string[] Errors(params SimSkillExplosion[] rows) => [.. PackValidator.Validate(pack with { Simulation = pack.Simulation with { SkillExplosions = [.. rows] } }).Diagnostics
            .Where(d => d.Severity == "error").Select(d => d.Path.Replace("simulation.skillExplosions", "", StringComparison.Ordinal))];
        Assert.Empty(Errors(row, row with { Talent = "gear_talent_perfect_explosive_delivery" }));
        Assert.Equal(["[0].talent"], Errors(row with { Talent = "nobody" }));
        Assert.Equal(["[1].talent"], Errors(row, row));
        Assert.Equal(["[0].amount"], Errors(row with { Amount = "nothing" }));
        Assert.Equal(["[0].agents"], Errors(bare with { Agents = [] }));
        Assert.Equal(["[0].agents[0].skill"], Errors(bare with { Agents = [new() { Skill = "nothing" }] }));
        Assert.Equal(["[0].agents[0].seconds"], Errors(bare with { Agents = [new() { Skill = AssaultTurret, Seconds = 0 }] }));
        Assert.Equal(["[0].delay"], Errors(row with { Delay = -1 }));
        Assert.Equal(["[0].within"], Errors(bare with { Within = 0 }));
        Assert.Equal(["[0].full"], Errors(row with { Full = 6 }));
        Assert.Equal(["[0].edge"], Errors(row with { Edge = 1.1 }));
        Assert.Equal(["[0].beyond"], Errors(row with { Beyond = double.NaN }));
        Assert.Equal(["[0].every"], Errors(row with { Every = 0.1 }));
        Assert.Equal(["[0].lockout"], Errors(row with { Lockout = 0 }));
        Assert.Equal(["[0].lockout"], Errors(row with { LockoutSkills = [] }));
        Assert.Equal(["[0].lockoutSkills[0]"], Errors(row with { LockoutSkills = ["skill_shock_trap"] }));
    }
}
