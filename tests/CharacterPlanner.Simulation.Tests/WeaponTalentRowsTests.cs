using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// The other four ADR 0071 talents' rows, from r256.candidate.1 (R256 to R259): the Electromagnetic Accelerator's charged shot, Rule Them
/// All's copied status, Geri and Freki's primers and Disruptor Rounds' stacks. The fights take ShadeTech's setups: seed 1, one 120 s fight,
/// driven, every shot of the player's hitting, no headshots, the weapon in primary_weapon, built as the CLI builds it.
/// </summary>
public sealed class WeaponTalentRowsTests : FightTests
{
    private static DummyFightResult R256Fight(BuildSnapshot build, string target, string difficulty = "1", string hits = "0", bool skills = false,
        int enemies = 1, double? spacing = null, CompiledPackExpressions? pack = null) =>
        DummyWeaponSimulator.RunAgainstTargets(pack ?? CommittedPack(), build, Context.Add("enemy_target", target).Add("enemy_difficulty", difficulty)
            .Add("enemy_hit_rate", hits).Add("practical_headshot_share", "0").Add("practical_hit_rate", "100"),
            new()
            {
                Duration = 120,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeSkills = skills,
                IncludeIncoming = hits != "0",
                EnemiesAtOnce = enemies > 1 ? enemies : null,
                EnemySpacing = spacing
            }, cancellationToken: TestContext.Current.CancellationToken);

    // On the dummy, as R255's fights: nothing fires back.
    private static DummyFightResult R256Dummy(BuildSnapshot build) =>
        DummyWeaponSimulator.Run(CommittedPack(), build, Context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon").Add("enemy_target", "1")
            .Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0").Add("practical_headshot_share", "0").Add("practical_hit_rate", "100"),
            new() { Duration = 120, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, DriveSimpleBuffs = true },
            cancellationToken: TestContext.Current.CancellationToken);

    // The weapon alone, as the CLI equips it; without its talent, the talent slot cleared.
    private static BuildSnapshot R256Weapon(string weapon, bool talent = true)
    {
        var build = CliEquip(BuildSnapshot.Create(CommittedPack().Pack), weapon);
        return talent ? build : build.WithTalentSelection("primary_weapon", "talent", "");
    }

    // The weapon with six Overlord Armaments pieces.
    private static BuildSnapshot R256Overlord(string weapon, bool talent = true) =>
        new[] { "mask_overlord_armaments_mask", "chest_overlord_armaments_chest", "backpack_overlord_armaments_backpack", "gloves_overlord_armaments_gloves",
            "holster_overlord_armaments_holster", "knees_overlord_armaments_kneepads" }.Aggregate(R256Weapon(weapon, talent), CliEquip);

    [Fact]
    public void TheCommittedPackCarriesR256sRows()
    {
        var simulation = CommittedPack().Pack.Simulation;
        Assert.Equal(new SimChargedShot { Talent = "weapon_talent_electromagnetic_accelerator", Bonus = "electromagnetic_accelerator_charge_bonus", Seconds = 2 },
            Assert.Single(simulation.ChargedShots));
        var copy = Assert.Single(simulation.StatusCopies);
        Assert.Equal(("weapon_talent_rule_them_all", "rule_them_all_magazine_share", 2d), (copy.Talent, copy.Share, copy.Seconds));
        Assert.Equal(["bleeding", "blinded", "burning", "disoriented", "disrupted", "ensnared", "poisoned", "shocked"], copy.Statuses);
        var primer = Assert.Single(simulation.Primers);
        Assert.Equal(("weapon_talent_geri_and_freki", 10, 10, 5d), (primer.Talent, primer.Max, primer.DoubleAt, primer.Seconds));
        var stacks = Assert.Single(simulation.MarkStacks);
        Assert.Equal(("weapon_talent_disruptor_rounds", "disruptor_rounds_active", 50, 5d, 50, 10d), (stacks.Talent, stacks.Active, stacks.Max, stacks.Seconds, stacks.ReachAt, stacks.Within));
        Assert.Equal([(11, "disrupted"), (26, "disoriented")], stacks.Tiers.Select(tier => (tier.From, tier.Status)));
    }

    [Theory]
    [InlineData("primary_weapon_nemesis", true, 33, 6, 594702, 71364216)]
    [InlineData("primary_weapon_nemesis", false, 72, 14, 648766, 77851872)]
    [InlineData("primary_weapon_hunting_m44", true, 63, 12, 252182, 30261785)]
    public void TheChargedShotFiresAsShadeTechFound(string weapon, bool talent, double shots, double reloads, double dps, double total)
    {
        var fight = R256Dummy(R256Weapon(weapon, talent));
        Assert.Equal((shots, reloads, dps, total), (fight.ShotsFired, fight.Reloads, Math.Round(fight.WeaponDps.Mean), Math.Round(fight.TotalDps!.Mean * 120)));
    }

    [Theory]
    [InlineData(true, 376, 12, 524524, 77257d, 72213663)]
    [InlineData(false, 376, 12, 524524, null, 62942823)]
    public void GeriAndFrekisPrimersDetonateAsShadeTechFound(bool talent, double shots, double reloads, double dps, double? primers, double total)
    {
        var fight = R256Dummy(R256Weapon("primary_weapon_the_ravenous", talent));
        Assert.Equal((shots, reloads, dps, primers, total), (fight.ShotsFired, fight.Reloads, Math.Round(fight.WeaponDps.Mean),
            fight.TalentDps is { } talentDps ? Math.Round(talentDps.Mean) : (double?)null, Math.Round(fight.TotalDps!.Mean * 120)));
    }

    [Theory]
    // ShadeTech's 6.49 s reproduces without #642, where the copied bleed dealt nothing; now that it ticks, it lasts 6.06 s.
    [InlineData("primary_weapon_ouroboros", true, 6.06, 5, 32)]
    [InlineData("primary_weapon_ouroboros", false, 0, 5, 32)]
    public void RuleThemAllCopiesTheBleedAsShadeTechFound(string weapon, bool talent, double bleeding, double kills, double down)
    {
        // The figures are from before enemies resisted statuses (R269).
        var fight = R256Fight(R256Overlord(weapon, talent), "5", hits: "10", pack: UnresistedPack.Value);
        Assert.Equal((bleeding, kills, down), (Math.Round(fight.TargetStatusUptime.GetValueOrDefault("bleeding")?.Seconds ?? 0, 2), fight.Kills,
            Math.Round(fight.Incoming!.TimeToDown!.Mean, 1)));
        // R257: the copied bleed ticks (#642), so status damage counts where ShadeTech's figures had none.
        Assert.Equal(talent, fight.StatusDps is { Mean: > 0 });
    }

    [Theory]
    [InlineData("3", "1", 1, null, 0, 0, 63)]
    [InlineData("5", "1", 1, null, 0, 0, 13)]
    // Its disorient stops the elite's fire (R276), so the player no longer goes down first and both last their 5 s less the 25% it resists.
    [InlineData("5", "5", 1, null, 3.75, 3.75, 1)]
    [InlineData("3", "5", 4, 5d, 4, 4, 1)]
    public void DisruptorRoundsSpendsAtTheDeployAsShadeTechFound(string target, string difficulty, int enemies, double? spacing, double disrupted, double disoriented, double kills)
    {
        var build = R256Overlord("primary_weapon_bluescreen").WithActiveSkillSelection("skill_slot_1", "skill_explosive_sticky_bomb");
        var fight = R256Fight(build, target, difficulty, hits: "5", skills: true, enemies: enemies, spacing: spacing);
        double Uptime(string status) => Math.Round(fight.TargetStatusUptime.GetValueOrDefault(status)?.Seconds ?? 0, 2);
        Assert.Equal((disrupted, disoriented, kills), (Uptime("disrupted"), Uptime("disoriented"), fight.Kills));
    }
}
