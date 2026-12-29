using System.Collections.Immutable;
using System.Globalization;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0062's rows, from r229.candidate.1 (R229, on r227.candidate.1): Adaptive Instincts' head and body counts, each filling to a buff
/// that spends it, and Binary Trigger's pairs, its armed x6 shot and the explosion on the enemy hit. The fights reproduce ShadeTech's
/// figures (random mode, seed 1, one iteration, no enemy fire, target 5 at Normal, every shot hitting unless named, no headshots for the
/// Merciless), on builds as the CLI
/// makes them: the weapon as primary and 5.11 Tactical in the six gear slots.
/// </summary>
public sealed class HitCountShotsRowsTests : FightTests
{
    private static DummyFightResult R229Fight(string weapon, double duration, bool targets, int hitRate = 100, int headshots = 0, DummyFightOptions? options = null)
    {
        var context = Context.Add("enemy_target", "5").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0")
            .Add("practical_hit_rate", hitRate.ToString(CultureInfo.InvariantCulture)).Add("practical_headshot_share", headshots.ToString(CultureInfo.InvariantCulture));
        var fight = (options ?? new()) with
        {
            Duration = duration,
            Mode = SimulationMode.Random,
            Iterations = 1,
            Seed = 1,
            DriveSimpleBuffs = true,
            CaptureFirstFightEvents = true
        };
        var build = R227Build(weapon);
        return targets ? DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build, context, fight, cancellationToken: TestContext.Current.CancellationToken)
            : DummyWeaponSimulator.Run(CommittedPack(), build, context, fight, cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public void TheCommittedPackCarriesR229sRows()
    {
        var pack = CommittedPack().Pack;
        string[] talents = ["weapon_talent_adaptive_instincts", "weapon_talent_binary_trigger"];
        Assert.Equal(
        [
            // R268 (ADR 0074): the body counter, on torso and arm hits.
            "weapon_talent_adaptive_instincts chameleon_bodyshot_buff_active torso_hit buff 45 spends:chameleon_bodyshot_count full:True",
            "weapon_talent_adaptive_instincts chameleon_bodyshot_count torso_hit stacks 65 spends: full:False",
            "weapon_talent_adaptive_instincts chameleon_headshot_buff_active headshot buff 45 spends:chameleon_headshot_count full:True",
            "weapon_talent_adaptive_instincts chameleon_headshot_count headshot stacks 30 spends: full:False",
            // R266 (ADR 0074): the leg counter, on leg hits.
            "weapon_talent_adaptive_instincts chameleon_legshot_buff_active leg_hit buff 45 spends:chameleon_legshot_count full:True",
            "weapon_talent_adaptive_instincts chameleon_legshot_count leg_hit stacks 20 spends: full:False",
            "weapon_talent_binary_trigger binary_trigger_empowered_shot hit buff 0 spends: full:False",
            "weapon_talent_binary_trigger binary_trigger_pairs pair_hit stacks 7 spends: full:False",
        ],
            pack.Simulation.Triggers.Where(rule => talents.Contains(rule.Talent))
                .Select(rule => $"{rule.Talent} {rule.Key} {rule.On} {rule.Kind} {(rule.Kind == "stacks" ? rule.Max : rule.Duration)} spends:{rule.SpendsStacks} full:{rule.SpendsFull}")
                .Order(StringComparer.Ordinal));
        var armed = pack.Simulation.Triggers.Single(rule => rule.Key == "binary_trigger_empowered_shot");
        Assert.Equal(("binary_trigger_pairs", true, "hit", 2d, true, "binary_trigger_pairs", 0.5),
            (armed.WhileKey, armed.WhileFull, armed.ConsumeOn, armed.Every, armed.CooldownFromEnd, armed.ClearsOnConsume, armed.ClearPause));
        var blast = Assert.Single(pack.Simulation.Blasts, rule => rule.Talent == "weapon_talent_binary_trigger");
        Assert.Equal(("hit", "binary_trigger_explosion_damage", 7d, true), (blast.On, blast.Amount, blast.Within, blast.OnTarget));
        Assert.Equal(["binary_trigger_empowered_shot"], blast.WhileKeys);
        // The counts are numeric inputs, starting at 0.
        Assert.Equal([("binary_trigger_pairs", 7d, 0d), ("chameleon_bodyshot_count", 65d, 0d), ("chameleon_headshot_count", 30d, 0d)],
            pack.NumericContextInputs.Where(input => input.ID is "chameleon_headshot_count" or "chameleon_bodyshot_count" or "binary_trigger_pairs")
                .Select(input => (input.ID, input.Max, input.Default)).Order());
        Assert.All(new[] { "chameleon_headshot_buff_active", "chameleon_bodyshot_buff_active", "binary_trigger_empowered_shot" },
            id => Assert.Contains(pack.Selectors, selector => selector.ID == id));
        // The explosion's stat, as R229 gives it for the Merciless: 588,050. The empowered shot's x6 is the bullets' alone, so the setting leaves it (3,528,298 until exotic-bullets.candidate.1).
        var merciless = R227Build("primary_weapon_merciless");
        double Explosion(ImmutableDictionary<string, string> context) =>
            Math.Round(BuildResolver.Resolve(CommittedPack(), merciless, context).Calculation.Stats["binary_trigger_explosion_damage"]);
        Assert.Equal((588050d, 588050d), (Explosion(Context), Explosion(Context.Add("binary_trigger_empowered_shot", "true"))));
        Assert.All(talents, id => Assert.Equal("partial", pack.Talents.Single(talent => talent.ID == id).Coverage!.Status));
    }

    [Fact]
    public void AdaptiveInstinctsFillsAndSpendsItsCounts()
    {
        // R229: the Chameleon, 120 s. Each buff runs 45 s and then needs its count again: two runs, about 90 s on.
        (double Head, double Body, double Dps, double Kills) Figures(bool targets, int headshots)
        {
            var result = R229Fight("primary_weapon_chameleon", 120, targets, headshots: headshots);
            return (On(result, "chameleon_headshot_buff_active"), On(result, "chameleon_bodyshot_buff_active"), Math.Round(result.WeaponDps.Mean), result.Kills);
        }
        Assert.Equal((90, 92.73, 962500, 0), Figures(false, 30));
        Assert.Equal((89.53, 90, 810047, 27), Figures(true, 30));
        Assert.Equal((100.6, 90, 1040139, 0), Figures(false, 50));
        Assert.Equal((96.93, 90, 849505, 28), Figures(true, 50));
    }

    [Fact]
    public void BinaryTriggersExplosionLandsOncePerCycle()
    {
        // R229: the Merciless, 60 s. Against the dummy every 18.5 shots or so: shots 1 to 14 build 7 pairs, shot 15 arms, shot 16 takes the x6
        // and the explosion, at 2.25 s.
        (double Armed, double Pairs, int Blasts, double Weapon, double Talent, double Kills) Figures(DummyFightResult result) =>
            (On(result, "binary_trigger_empowered_shot"), On(result, "binary_trigger_pairs"), result.FirstFightEvents.Count(e => e.Kind == DummyEventKind.TalentBlast),
                Math.Round(result.WeaponDps.Mean), Math.Round(result.TalentDps?.Mean ?? 0), result.Kills);
        var dummy = R229Fight("primary_weapon_merciless", 60, targets: false);
        Assert.Equal((2.4, 45.04, 16, 786752d, 156813d, 0d), Figures(dummy));
        Assert.Equal(3.06, dummy.TimedTriggerUptime["binary_trigger_pairs"].MeanStacks!.Value, 2);
        var blasts = dummy.FirstFightEvents.Where(e => e.Kind == DummyEventKind.TalentBlast).ToArray();
        Assert.Equal(2.25, Math.Round(blasts[0].Time, 2));
        Assert.All(blasts, e => Assert.Equal(588050, Math.Round(e.Damage)));
        // A miss breaks a pair, so at 70% hits the explosions halve.
        var missing = R229Fight("primary_weapon_merciless", 60, targets: false, hitRate: 70);
        Assert.Equal((1.8, 47.83, 8, 507546d, 78407d, 0d), Figures(missing));
        Assert.Equal(2.77, missing.TimedTriggerUptime["binary_trigger_pairs"].MeanStacks!.Value, 2);
        // One at a time, and three at once 10 m apart (nobody else within 7 m), give the same; 3 m apart the explosions reach the others.
        var oneFight = R229Fight("primary_weapon_merciless", 60, targets: true);
        var one = Figures(oneFight);
        Assert.Equal((1.8, 38.84, 12, 604983d, 117610d, 12d), one);
        Assert.Equal(2.55, oneFight.TimedTriggerUptime["binary_trigger_pairs"].MeanStacks!.Value, 2);
        Assert.Equal(one, Figures(R229Fight("primary_weapon_merciless", 60, targets: true, options: new() { EnemiesAtOnce = 3, EnemySpacing = 10, IncludeIncoming = true })));
        var close = R229Fight("primary_weapon_merciless", 60, targets: true, options: new() { EnemiesAtOnce = 3, EnemySpacing = 3, IncludeIncoming = true });
        Assert.Equal((2.1, 42.26, 30, 602689d, 288713d, 14d), Figures(close));
        Assert.Equal(2.77, close.TimedTriggerUptime["binary_trigger_pairs"].MeanStacks!.Value, 2);
        var explosions = close.FirstFightEvents.Where(e => e.Kind == DummyEventKind.TalentBlast).Select(e => Math.Round(e.Time, 6)).ToHashSet();
        Assert.Equal(13, close.FirstFightEvents.Count(e => e.Kind == DummyEventKind.Kill && explosions.Contains(Math.Round(e.Time, 6))));
    }
}
