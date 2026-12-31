using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// Talents and specialization nodes that react to being hit or to armor breaking, in fights without enemy fire: neither ever comes, so they never
/// react, and the result names them. Such fights were refused. And the keys a skill can wait for in a fight.
/// </summary>
public sealed class NoEnemyFireTests : FightTests
{
    private const string Vigilance = "gear_talent_vigilance";

    private static BuildSnapshot With(string owner)
    {
        var pack = CommittedPack().Pack;
        var build = FixedBuild("primary_weapon_acr");
        if (pack.Specializations.Any(specialization => specialization.Nodes.Any(node => node.ID == owner))) { return WithNode(pack, build, owner); }
        var item = pack.Items.First(entry => entry.TalentSlots.Any(slot => slot.Choices.Contains(owner)));
        return build.WithEquipment(item.Slot, item.ID).WithTalentSelection(item.Slot, item.TalentSlots.First(slot => slot.Choices.Contains(owner)).ID, owner);
    }

    private static DummyFightResult Fight(BuildSnapshot build, bool fire = false, params (string Key, string Value)[] settings)
    {
        var context = Context.SetItem("enemy_target", "6").SetItem("enemy_difficulty", "1").SetItem("enemy_hit_rate", "30");
        foreach (var (key, value) in settings) { context = context.SetItem(key, value); }
        return DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build, context, new()
        {
            Duration = 40,
            Mode = SimulationMode.Random,
            Iterations = 5,
            Seed = 1,
            DriveSimpleBuffs = true,
            IncludeIncoming = fire
        }, cancellationToken: TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(Vigilance, "Vigilance")]
    [InlineData("gear_talent_perfect_vigilance", "Perfect Vigilance")]
    [InlineData("gear_talent_unbreakable", "Unbreakable")]
    [InlineData("gear_talent_perfect_unbreakable", "Perfect Unbreakable")]
    [InlineData("gear_talent_ablative_nano_plating", "Ablative Nano-Plating")]
    [InlineData("gear_talent_rebalance", "Rebalance")]
    [InlineData("gear_talent_vicious_cycle", "Vicious Cycle")]
    [InlineData("demolitionist_crisis_response_tier_1", "Crisis Response")]
    [InlineData("firewall_fiery_response_tier_1", "Fiery Response")]
    public void AFightWithoutEnemyFireRunsAndNamesIt(string owner, string name)
    {
        var fight = Fight(With(owner));
        Assert.True(fight.ShotsFired > 0);
        Assert.Contains(fight.Limitations, note => note.StartsWith("This fight has no enemy fire, so you're never hit", StringComparison.Ordinal) && note.Contains(name, StringComparison.Ordinal));
        Assert.DoesNotContain(Fight(With(owner), fire: true).Limitations, note => note.Contains("you're never hit", StringComparison.Ordinal));
    }

    /// <summary>Every rule and row of the pack that hears one of these events is a talent or node tested above.</summary>
    [Fact]
    public void NoOtherRuleHearsThem()
    {
        var simulation = CommittedPack().Pack.Simulation;
        static bool Hurt(string name) => name is "damaged" or "armor_break" or "depletion_repair";
        var owners = simulation.Triggers.Where(rule => Hurt(rule.On) || rule.Also.Any(gain => Hurt(gain.On)) || rule.OtherEvents.Any(Hurt)).Select(rule => rule.Talent)
            .Concat(simulation.Blasts.Where(rule => Hurt(rule.On)).Select(rule => rule.Talent)).Concat(simulation.TalentDamage.Where(rule => Hurt(rule.On)).Select(rule => rule.Talent));
        Assert.Equal(9, owners.Distinct(StringComparer.Ordinal).Count());
    }

    /// <summary>Never hit, the player keeps Vigilance's bonus for the whole fight: what the talent's setting on gives in a fight that reads it.</summary>
    [Fact]
    public void VigilanceIsNeverLost()
    {
        var build = With(Vigilance);
        var fight = Fight(build);
        Assert.Equal(40, fight.TimedTriggerUptime["vigilance_active"].Seconds, 9);
        Assert.True(fight.WeaponDps.Mean > Fight(build.WithTalentSelection("backpack", "talent", "")).WeaponDps.Mean);
        Assert.True(Fight(build, fire: true).TimedTriggerUptime["vigilance_active"].Seconds < 40);
        // The user's setting doesn't stand in for it, as in any fight that drives the talent.
        Assert.Equal(fight.WeaponDps, Fight(build, false, ("vigilance_active", "")).WeaponDps);
    }

    /// <summary>A key is offered only in a fight whose rules drive it: these gain only from kits, swaps or a distance.</summary>
    [Theory]
    [InlineData("gunner_hardened_armor_kits_tier_1", "hardened_armor_kits_active", "kits")]
    [InlineData("gear_talent_gunslinger", "gunslinger_active", "swaps")]
    [InlineData("gear_talent_versatile", "versatile_active", "swaps")]
    [InlineData("gear_talent_intimidate", "intimidate_active", "distance")]
    public void AKeyIsOfferedOnlyWhereItsRuleRuns(string owner, string key, string needs)
    {
        var pack = CommittedPack();
        var build = With(owner).WithEquipment("secondary_weapon", "secondary_weapon_acr_ss");
        var plain = new DummyFightOptions { Mode = SimulationMode.Random, DriveSimpleBuffs = true, IncludeIncoming = true, IncludeSkills = true };
        var able = needs switch
        {
            "kits" => plain with { ArmorKits = 3, ArmorKitAtPercent = 50 },
            "swaps" => plain with { Rotation = new("secondary_weapon") },
            _ => plain with { Distance = 10 }
        };
        string[] Keys(DummyFightOptions options) => [.. DummyWeaponSimulator.WaitableKeys(pack, build, Context, options).Select(entry => entry.Key)];
        Assert.DoesNotContain(key, Keys(plain));
        Assert.Contains(key, Keys(able));
        Assert.Empty(Keys(able with { DriveSimpleBuffs = false }));
    }
}
