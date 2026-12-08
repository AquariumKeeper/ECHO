using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public sealed partial class IncomingFightTests
{
    // ADR 0046: a Burn Sticky Bomb's shape (its burn 4 a second for 3 s) beside a buff held on each enemy, gained by each shot (a second apart) for
    // `held` seconds, whose key a burn's factor of 1.25 reads.
    private static double FactoredSkillBurn(double held)
    {
        var (original, build) = IncomingSkillFixture(impact: "5", cooldown: "20", changes: LongFight);
        var mark = new SimTriggerDefinition { Talent = "test", Key = "burning_key", Kind = "buff", On = "shot", Duration = held, ResetOn = "target_death" };
        var pack = WithSkillStatus(original, rule => rule with { Rate = "", Window = "", Status = "burning", StatusRate = "status_rate", StatusWindow = "status_window" }, mark);
        var rules = pack.Pack with
        {
            Stats = [.. pack.Pack.Stats, new() { ID = "burn_factor", Formula = "1.25" }],
            Simulation = pack.Pack.Simulation with
            {
                StatusDamage = [.. pack.Pack.Simulation.StatusDamage.Select(damage => damage with { TakenFactor = new() { Key = "burning_key", Stat = "burn_factor" } })]
            }
        };
        var factored = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(rules).Compiled);
        return SkillTicks(factored, build.WithTalentSelection("primary_weapon", "talent", "test"), 10);
    }

    [Fact]
    public void ASkillsOwnBurnTakesTheFactorWhileTheEnemyHoldsTheKey()
    {
        // Held all along (each shot renews it): all 3 s of the burn take 1.25.
        Assert.Equal(4 * 3 * 1.25, FactoredSkillBurn(1), 6);
        // Held half of each second: half the burn does.
        Assert.Equal(4 * 3 * (1 + 0.25 * 0.5), FactoredSkillBurn(0.5), 6);
    }
}
