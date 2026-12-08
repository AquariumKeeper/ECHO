using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public sealed partial class StatusDamageTests
{
    // ADR 0046: a burn's factor of 1.25 while an enemy holds a mark: the first hit marks its enemy for 20 s, and the mark's 100 s cooldown keeps any
    // other enemy from getting one.
    private static (CompiledPackExpressions Pack, BuildSnapshot Build) FactoredBurning(bool debuff)
    {
        var (original, build) = Burning("1000000");
        var rules = original.Pack with
        {
            Selectors = [.. original.Pack.Selectors, new() { ID = "combustion", Name = "Combustion", Values = ["true"] }],
            Stats = [.. original.Pack.Stats, new() { ID = "burn_factor", Formula = "1.25" }],
            Simulation = original.Pack.Simulation with
            {
                Triggers = [.. original.Pack.Simulation.Triggers, .. debuff
                    ? new SimTriggerDefinition[] { new() { Talent = "test", Key = "combustion", Kind = "buff", On = "hit", Duration = 20, Every = 100, ResetOn = "target_death" } }
                    : []],
                StatusDamage = [.. original.Pack.Simulation.StatusDamage.Select(damage => damage.Status == "burning" ? damage with { TakenFactor = new() { Key = "combustion", Stat = "burn_factor" } } : damage)]
            }
        };
        return (Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(rules).Compiled), build);
    }

    [Fact]
    public void AnEnemyYouLeftTakesTheFactorFromItsOwnDebuff()
    {
        // The player shoots the first enemy, marked, until 3 s, then the second, which is never marked, then the first again from 6 s. Both keep
        // burning: the first's ticks take 1.25 while the player is on the second, and the second's don't while the player is back on the first.
        var result = Run(FactoredBurning(debuff: true), Moving(8.5, 3), delay: 0);
        var ticks = result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.BurnTick).ToArray();
        // Before 3 s only the first burns: every tick 125.
        Assert.All(ticks.Where(tick => tick.Time < 3), tick => Assert.Equal(125, tick.Damage, 9));
        // Later both burn: at each time one tick of 125 (the first) and one of 100 (the second), whoever is being shot.
        foreach (var at in new[] { 5.0, 7.0 })
        { Assert.Equal(new[] { 100.0, 125 }, ticks.Where(tick => tick.Time == at).Select(tick => tick.Damage).Order()); }
        // Without the debuff's rule nothing holds the key: every tick is 100.
        Assert.All(Run(FactoredBurning(debuff: false), Moving(8.5, 3), delay: 0).FirstFightEvents.Where(e => e.Kind == DummyEventKind.BurnTick),
            tick => Assert.Equal(100, tick.Damage, 9));
    }
}
