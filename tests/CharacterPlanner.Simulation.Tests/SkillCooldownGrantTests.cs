using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>ADR 0053, stage 3b: a cooldown grant naming one skill (In Plain Sight's Decoy reset). It cuts that skill's running cooldown;
/// with the skill out or ready it's held, once, and lands as its cooldown next starts; under a rotation it's dropped as its weapon leaves the
/// hand.</summary>
public sealed class SkillCooldownGrantTests : FightTests
{
    private const string PlainSight = "weapon_talent_in_plain_sight";

    // The committed pack with a reset rule for In Plain Sight on an event in place of its own on headshot kills (R208's), naming the Decoy
    // or not, and the Decoy's health set: spent within a second, or past spending.
    private static CompiledPackExpressions ResetPack(string on, bool named = true, string health = "100000")
    {
        var pack = CommittedPack().Pack;
        var rule = new SimTriggerDefinition
        {
            Talent = PlainSight,
            Key = "skilled_reset",
            On = on,
            Kind = "buff",
            Duration = 0.1,
            Grant = "skill_cooldown",
            GrantAmount = 1,
            GrantSkill = named ? "skill_decoy" : ""
        };
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with
        {
            ActiveSkills = [.. pack.ActiveSkills.Select(entry => entry.ID != "skill_decoy" ? entry : entry with
            {
                PreviewOutputs = [.. entry.PreviewOutputs.Select(output => output.ID == "skill_health" ? output with { Formula = health } : output)]
            })],
            Simulation = pack.Simulation with { Triggers = [.. pack.Simulation.Triggers.Where(trigger => trigger.Key != "in_plain_sight_decoy_reset"), rule] }
        }).Compiled);
    }

    private static DummyFightResult ResetFight(CompiledPackExpressions pack, bool rotation = false, string? second = null, bool talent = true, string hitRate = "100")
    {
        var context = Context.Add("enemy_target", "6").Add("enemy_difficulty", "1").Add("enemy_hit_rate", hitRate).SetItem(DummyFightOptions.AttackersInput, "3");
        var build = BuildSnapshot.Create(pack.Pack).WithEquipment("primary_weapon", "primary_weapon_mantis").WithActiveSkillSelection("skill_slot_1", "skill_decoy");
        if (talent) { build = WithTalent(pack.Pack, build, PlainSight); }
        if (rotation) { build = build.WithEquipment("secondary_weapon", "secondary_weapon_converted_smg_9"); }
        if (second is not null) { build = build.WithActiveSkillSelection("skill_slot_2", second); }
        return DummyWeaponSimulator.RunAgainstTargets(pack, build, context, new()
        {
            Duration = 60,
            Mode = SimulationMode.Random,
            Iterations = 1,
            Seed = 1,
            IncludeIncoming = true,
            IncludeSkills = true,
            DriveSimpleBuffs = true,
            CaptureFirstFightEvents = true,
            Rotation = rotation ? new("secondary_weapon") : null,
            SkillUse = second is null ? ImmutableDictionary<string, SkillUseCondition>.Empty
                : ImmutableDictionary<string, SkillUseCondition>.Empty.Add("skill_slot_2", new() { When = SkillUseCondition.Ready })
        }, cancellationToken: TestContext.Current.CancellationToken);
    }

    private static double[] DrawnTimes(DummyFightResult result) =>
        [.. result.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.EnemyShotDrawn).Select(entry => entry.Time)];

    [Fact]
    public void TheMantisCarriesInPlainSight()
    {
        var pack = CommittedPack().Pack;
        Assert.Equal("primary_weapon_mantis", WithTalent(pack, BuildSnapshot.Create(pack), PlainSight).Equipment["primary_weapon"]);
        // R208's reset: a weapon headshot kill clears the Decoy's cooldown, or holds one reset for its next start.
        var reset = Assert.Single(pack.Simulation.Triggers, rule => rule.GrantSkill.Length > 0);
        Assert.Equal((PlainSight, "in_plain_sight_decoy_reset", "headshot_kill", "buff", 0.1, "skill_cooldown", 1d, "skill_decoy", 0d),
            (reset.Talent, reset.Key, reset.On, reset.Kind, reset.Duration, reset.Grant, reset.GrantAmount, reset.GrantSkill, reset.GrantHoldDelay));
    }

    [Fact]
    public void AHeldResetLandsAsTheDecoysCooldownStarts()
    {
        // The Decoy's own use fires the rule while it's out, so the reset is held and lands as its cooldown starts, at its end: it's ready
        // at once and used again, so the Decoy draws the fire back to back. Without the talent its cooldown runs.
        var reset = DrawnTimes(ResetFight(ResetPack("skill_use", health: "1000000000000")));
        var plain = DrawnTimes(ResetFight(ResetPack("skill_use", health: "1000000000000"), talent: false));
        var length = plain.Where(time => time < 30).Max();
        Assert.InRange(length, 10, 30);
        Assert.Contains(reset, time => time > length + 0.5 && time < length + 2);
        Assert.DoesNotContain(plain, time => time > length + 0.5 && time < length + 20);
        // Back to back: no gap longer than the enemy fire leaves between draws, up to the third use.
        var early = reset.Where(time => time < 2.5 * length).ToArray();
        Assert.True(early.Zip(early.Skip(1), (first, next) => next - first).Max() < 0.5, "a gap between uses");
    }

    [Fact]
    public void AnUnnamedGrantWithoutAHoldDoesNothingWhileTheDecoyIsOut()
    {
        // The same rule with no skill named and no hold: it cuts running cooldowns only, and none runs while the Decoy is out.
        var plain = DrawnTimes(ResetFight(ResetPack("skill_use", named: false, health: "1000000000000")));
        var length = plain.Where(time => time < 30).Max();
        Assert.DoesNotContain(plain, time => time > length + 0.5 && time < length + 20);
    }

    [Fact]
    public void AResetCutsTheDecoysRunningCooldownOnly()
    {
        // The Decoy spent by its first hit, its cooldown running: the first reload clears it, and it's used again long before its cooldown would end.
        // The other slot's sticky bomb, used whenever ready, its cooldown running from its use, keeps its cooldown.
        const string Sticky = "skill_explosive_sticky_bomb";
        var reset = ResetFight(ResetPack("reload", health: "1"), second: Sticky, hitRate: "5");
        var plain = ResetFight(ResetPack("reload", health: "1"), second: Sticky, talent: false, hitRate: "5");
        Assert.Equal(DrawnTimes(plain).Max(), DrawnTimes(reset).Where(time => time < 6).Max());
        var spent = DrawnTimes(plain).Max();
        var reload = plain.FirstFightEvents.First(entry => entry.Kind == DummyEventKind.ReloadStarted).Time;
        Assert.True(spent < reload, "the Decoy wasn't spent before the first reload");
        Assert.Contains(DrawnTimes(reset), time => time > reload && time < reload + 2);
        // Its impacts match until the player first goes down in either fight (the Decoy back keeps the player up longer).
        var down = new[] { plain, reset }.SelectMany(result => result.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.Downed).Select(entry => entry.Time)).DefaultIfEmpty(60).Min();
        double[] Sticks(DummyFightResult result) =>
            [.. result.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.SkillImpact && entry.WeaponSlot == "skill_slot_2" && entry.Time < down).Select(entry => entry.Time)];
        // Its cooldown runs at the reload: used before it, not again soon after.
        Assert.True(down > reload + 2, "the player went down too soon");
        Assert.Contains(Sticks(plain), time => time < reload);
        Assert.DoesNotContain(Sticks(plain), time => time >= reload && time < reload + 2);
        Assert.Equal(Sticks(plain), Sticks(reset));
    }

    [Fact]
    public void AHeldResetIsDroppedAsTheMantisLeavesTheHand()
    {
        // Under a rotation the Mantis is put away within the Decoy's use, so the reset held at its use is gone by its end: its cooldown runs.
        var rotated = ResetFight(ResetPack("skill_use", health: "1000000000000"), rotation: true);
        var drawn = DrawnTimes(rotated);
        var length = drawn.Where(time => time < 30).Max();
        Assert.Contains(rotated.FirstFightEvents, entry => entry.Kind == DummyEventKind.SwapStarted && entry.Time < length);
        Assert.DoesNotContain(drawn, time => time > length + 0.5 && time < length + 20);
    }
}
