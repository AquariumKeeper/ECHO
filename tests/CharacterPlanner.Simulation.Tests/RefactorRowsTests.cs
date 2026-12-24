using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0066's row, from r238.candidate.1 (R238): Return to Sender's armor repair from the damage the player's skills deal. The fights
/// reproduce ShadeTech's figures (random mode, seed 1, 60 s, driven, with skills and enemy fire, at Normal, Elites landing 10% of their
/// shots, every shot of the player's hitting, no headshots), on the ACR, Refactor's four pieces and 5.11 Tactical's chest and backpack, or
/// Refactor's, with a Skill Tier core in all six.
/// </summary>
public sealed class RefactorRowsTests : FightTests
{
    private static BuildSnapshot R238Build(string skill, bool cores, params string[] more)
    {
        var build = R227Build(["primary_weapon_acr", .. RefactorFour, .. more]).WithActiveSkillSelection("skill_slot_1", skill);
        return cores ? new[] { "mask", "chest", "backpack", "gloves", "holster", "knees" }.Aggregate(build,
            (next, slot) => next.WithAttributeRoll(slot, "core_1", new AttributeRoll("skill_tier_gear_core", 1))) : build;
    }

    private static DummyFightResult R238Fight(BuildSnapshot build, int iterations, string hits = "10", CompiledPackExpressions? pack = null) => DummyWeaponSimulator.RunAgainstTargets(pack ?? CommittedPack(), build,
        Context.Add("enemy_target", "5").Add("enemy_difficulty", "1").Add("enemy_hit_rate", hits).Add("practical_hit_rate", "100").Add("practical_headshot_share", "0"),
        new()
        {
            Duration = 60,
            Mode = SimulationMode.Random,
            Iterations = iterations,
            Seed = 1,
            DriveSimpleBuffs = true,
            IncludeSkills = true,
            IncludeIncoming = true,
            CaptureFirstFightEvents = true
        }, cancellationToken: TestContext.Current.CancellationToken);

    [Fact]
    public void TheCommittedPackCarriesR238sRow()
    {
        var pack = CommittedPack().Pack;
        var row = Assert.Single(pack.Simulation.SkillDamageRepairs);
        Assert.Equal((RefactorTalent, "return_to_sender_self_share", 0.5, "return_to_sender_bonus_armor_cap"), (row.Talent, row.Share, row.Every, row.BonusArmorCap));
        Assert.Equal(["skill_oxidizer_chem_launcher", "skill_corrosive_trap"], row.Except);
        foreach (var id in new[] { RefactorTalent, "gear_talent_increased_interest", "gear_talent_over_engineered" })
        { Assert.Equal("partial", pack.Talents.Single(talent => talent.ID == id).Coverage!.Status); }
    }

    [Theory]
    [InlineData(766831, 0.565)]
    [InlineData(1715846, 0.04, "chest_refactor_chest")]
    [InlineData(473386, 0.03, "chest_refactor_chest", "backpack_refactor_backpack")]
    public void RefactorsTurretFightsReproduceShadeTechsFigures(double repaired, double deaths, params string[] more)
    {
        var fight = R238Fight(R238Build("skill_assault_turret", cores: true, more), 200);
        Assert.Equal((repaired, deaths), (Math.Round(fight.Incoming!.ArmorRepaired), Math.Round(fight.Incoming.DownedFraction, 3)));
    }

    [Fact]
    public void RefactorsBonusArmorStopsAtItsCap()
    {
        var fight = R238Fight(R238Build("skill_assault_turret", cores: true, "chest_refactor_chest", "backpack_refactor_backpack"), 1, hits: "0");
        Assert.Equal(528000, fight.FirstFightEvents.Where(e => e.Kind == DummyEventKind.BonusArmorGranted).Sum(e => e.Damage), 3);
        Assert.Equal(0, fight.Incoming!.ArmorRepaired);
    }

    [Theory]
    [InlineData("skill_oxidizer_chem_launcher", 0)]
    [InlineData("skill_corrosive_trap", 0)]
    [InlineData("skill_gas_bomber_drone", 0)]
    [InlineData("skill_incinerator_turret", 0)]
    [InlineData("skill_firestarter_chem_launcher", 125998)]
    public void RefactorRepairsOnlyFromSkillsHits(string skill, double repaired)
    {
        var fight = R238Fight(R238Build(skill, cores: true), 50);
        Assert.Equal(repaired, Math.Round(fight.Incoming!.ArmorRepaired));
        if (repaired > 0) { return; }
        var without = R238Fight(R238Build(skill, cores: true), 50, pack: RefactorPack(row: false));
        Assert.Equal((without.WeaponDps, without.Incoming!.DownedFraction), (fight.WeaponDps, fight.Incoming.DownedFraction));
    }
}
