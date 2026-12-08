using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>ADR 0044: in a shield build the shield is the other slot, cooling while its cooldown after a break runs.</summary>
public sealed partial class IncomingFightTests
{
    [Fact]
    public void ASkillUseCountsTheShieldCoolingAsTheOtherSkill()
    {
        // A shield of 20 and a damage skill used each second, with a rule on the skill's use while the other skill cools. Under fire the shield breaks
        // and cools for 2 s, and uses in that time fire the rule; a shield that never breaks never cools, so the rule never fires.
        DummyFightResult Fight(string capacity)
        {
            var (shieldPack, _) = ShieldFixture(capacity: capacity, rule: Buff("skill_use") with { Duration = 0.5, WhileOtherSkillCooling = true });
            var (skillPack, _) = IncomingSkillFixture(impact: "1", cooldown: "1");
            var rules = shieldPack.Pack with
            {
                ActiveSkills = [.. shieldPack.Pack.ActiveSkills, .. skillPack.Pack.ActiveSkills],
                ActiveSkillSlots = [.. shieldPack.Pack.ActiveSkillSlots, .. skillPack.Pack.ActiveSkillSlots],
                Simulation = shieldPack.Pack.Simulation with { Skills = [.. shieldPack.Pack.Simulation.Skills, .. skillPack.Pack.Simulation.Skills] }
            };
            var fixture = Recompile(rules);
            fixture = (fixture.Pack, fixture.Build.WithActiveSkillSelection("shield_slot", "shield").WithActiveSkillSelection("damage_slot", "damage"));
            return Run(fixture, Options with { Duration = 6.5, IncludeShield = true, IncludeSkills = true, DriveSimpleBuffs = true });
        }
        var breaking = Fight("20");
        Assert.Contains(breaking.FirstFightEvents, e => e.Kind == DummyEventKind.ShieldBreak);
        Assert.True(breaking.TimedTriggerUptime["buff"].Seconds > 0);
        var holding = Fight("1000000");
        Assert.DoesNotContain(holding.FirstFightEvents, e => e.Kind == DummyEventKind.ShieldBreak);
        Assert.Equal(0, holding.TimedTriggerUptime.GetValueOrDefault("buff")?.Seconds ?? 0);
    }
}
