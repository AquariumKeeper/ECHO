using System.Collections.Immutable;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0078 call 1: blind and disorient stop any enemy's fire, and burn a normal or veteran enemy's, whatever put them on, by a pack stat each
/// read per firing enemy's profile as disrupt's is (ADR 0035).
/// </summary>
public sealed class StatusStopsFireTests : FightTests
{
    // Our own stops-fire stats in place of the committed pack's (R276; GrenadeRowsTests tests those), with one no-damage grenade putting these
    // statuses on.
    private static CompiledPackExpressions StopsFirePack(string[] statuses, bool stops = true, string blind = "1")
    {
        var pack = StatusGrenadePack(HarmlessGrenade("ensnared", 7), "1").Pack;
        var without = pack.Stats.Where(stat => stat.ID is not ("enemy_blind_stops_fire" or "enemy_disorient_stops_fire" or "enemy_burn_stops_fire")).ToImmutableArray();
        StatDefinition Stat(string id, string formula) => new() { ID = id, Name = id, Formula = formula };
        pack = pack with
        {
            Stats = !stops ? without : [.. without, Stat("enemy_blind_stops_fire", blind), Stat("enemy_disorient_stops_fire", "1"),
                Stat("enemy_burn_stops_fire", "context_value('enemy_target') <= 4 ? 1 : 0")],
            Simulation = pack.Simulation with
            {
                Grenades = [HarmlessGrenade("ensnared", 7) with { Statuses = [.. statuses.Select(status => new SimHitStatusEntry { Status = status, Duration = 7 })] }]
            }
        };
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack).Compiled);
    }

    // An ACR whose shots all miss against an enemy whose shots all land unless told otherwise, the grenade bursting at 2.75 s, or a skill used at 0 s instead.
    private static DummyFightResult StopsFireFight(CompiledPackExpressions pack, string target, string? skill = null, string attackers = "1", string hitRate = "100")
    {
        var build = Equip(pack.Pack, "primary_weapon_acr", "mask_badger_tuff_mask", "chest_badger_tuff_chest", "backpack_badger_tuff_backpack",
            "gloves_badger_tuff_gloves", "holster_badger_tuff_holster", "knees_badger_tuff_kneepads");
        if (skill is not null) { build = build.WithActiveSkillSelection("skill_slot_1", skill); }
        return DummyWeaponSimulator.RunAgainstTargets(pack, build, Context.Add("practical_hit_rate", "0").Add("enemy_target", target).Add("enemy_difficulty", "1")
            .Add("enemy_hit_rate", hitRate).Add(DummyFightOptions.AttackersInput, attackers), new()
            {
                Duration = 15,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = 1,
                IncludeIncoming = true,
                IncludeSkills = skill is not null,
                DriveSimpleBuffs = true,
                CaptureFirstFightEvents = true,
                Grenade = skill is null ? "test_concussion" : null
            }, cancellationToken: TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("blinded", "1", true)]
    [InlineData("blinded", "6", true)]
    [InlineData("disoriented", "1", true)]
    [InlineData("disoriented", "6", true)]
    [InlineData("burning", "1", true)]
    [InlineData("burning", "4", true)]
    [InlineData("burning", "5", false)]
    [InlineData("burning", "6", false)]
    [InlineData("ensnared", "1", false)]
    [InlineData("bleeding", "1", false)]
    public void AStatusStopsTheFireOfTheEnemiesItsStatNames(string status, string target, bool stops)
    {
        var result = StopsFireFight(StopsFirePack([status]), target);
        // The enemy's resistance shortens it (ADR 0075).
        var until = 2.75 + result.TargetStatusUptime[status].Seconds;
        Assert.InRange(until, 4, 9.75 + 1e-9);
        var (blocked, hits) = (EventTimes(result, DummyEventKind.EnemyShotBlocked), EventTimes(result, DummyEventKind.EnemyHit));
        bool During(double at) => at >= 2.75 && at < until - 1e-9;
        Assert.Contains(hits, at => at < 2.75);
        Assert.Contains(hits, at => at >= until);
        Assert.Equal(!stops, hits.Any(During));
        Assert.Equal(stops, blocked.Length > 0);
        Assert.All(blocked, at => Assert.True(During(at), $"{at}"));
        Assert.Contains(result.Limitations, note => note.StartsWith("A shocked enemy's own fire stops, and so does one's that is blinded", StringComparison.Ordinal));
        // A pack without the stats stops none of it, and says nothing.
        var before = StopsFireFight(StopsFirePack([status], stops: false), target);
        Assert.Empty(EventTimes(before, DummyEventKind.EnemyShotBlocked));
        Assert.DoesNotContain(before.Limitations, note => note.StartsWith("A shocked enemy's own fire stops", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("skill_blinder_firefly", "6", true)]
    [InlineData("skill_banshee_pulse", "6", true)]
    // A skill's own burn, dealing the skill's damage, is a burn on the enemy too.
    [InlineData("skill_firestarter_chem_launcher", "1", true)]
    [InlineData("skill_firestarter_chem_launcher", "6", false)]
    public void ASkillsStatusStopsItToo(string skill, string target, bool stops)
    {
        Assert.Equal(stops, StopsFireFight(StopsFirePack([]), target, skill).Incoming!.BlockedShots > 0);
        Assert.Equal(0, StopsFireFight(StopsFirePack([], stops: false), target, skill).Incoming!.BlockedShots);
    }

    [Fact]
    public void SeveralStatusesAtOnceStopOneAttackersShare()
    {
        // Three attackers aggregated: one share stops, as many as with one status, however many hold it.
        double[] Blocked(params string[] statuses)
        {
            var result = StopsFireFight(StopsFirePack(statuses), "1", attackers: "3", hitRate: "10");
            // Two of the three keep firing meanwhile.
            Assert.Contains(EventTimes(result, DummyEventKind.EnemyHit), at => at > 4 && at < 9);
            return EventTimes(result, DummyEventKind.EnemyShotBlocked);
        }
        var one = Blocked("blinded");
        Assert.NotEmpty(one);
        Assert.Equal(one, Blocked("blinded", "disoriented", "burning"));
    }

    // Several enemies, or one, under a skill, with an ACR whose shots all miss.
    private static DummyFightResult StopsFireSkillFight(string skill, bool driven = true, int? enemies = null, double? focus = null)
    {
        var pack = StopsFirePack([]);
        var build = Equip(pack.Pack, "primary_weapon_acr").WithActiveSkillSelection("skill_slot_1", skill);
        return DummyWeaponSimulator.RunAgainstTargets(pack, build, Context.Add("practical_hit_rate", "0").Add("enemy_target", "1").Add("enemy_difficulty", "1")
            .Add("enemy_hit_rate", "1").Add(DummyFightOptions.AttackersInput, "1"), new()
            {
                Duration = 14,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = 1,
                IncludeIncoming = true,
                IncludeSkills = true,
                DriveSimpleBuffs = driven,
                CaptureFirstFightEvents = true,
                EnemiesAtOnce = enemies,
                FocusSeconds = focus
            }, cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public void ATurretsBurnStopsAnEnemyThePlayerLeftForOneApplicationMore()
    {
        // The turret burns whoever is shot, 4 s at a time, for longer than this. The player goes round three enemies, 2 s or so on each and 1 s
        // between, so each is stopped until 4 s after the player left it, and not to the end of the turret's use.
        var result = StopsFireSkillFight("skill_incinerator_turret", enemies: 3, focus: 2);
        var arrivals = EventTimes(result, DummyEventKind.TargetArrived);
        Assert.Empty(EventTimes(result, DummyEventKind.Kill));
        // The three fire in turn.
        var attempts = EventTimes(result, DummyEventKind.EnemyShot);
        var blocked = EventTimes(result, DummyEventKind.EnemyShotBlocked).ToHashSet();
        foreach (var place in new[] { 0, 1 })
        {
            var (from, left, back) = (place == 0 ? 0 : arrivals[0], arrivals[place] - 1, arrivals[place + 2]);
            Assert.True(left + 4 < back, $"{left} and {back}");
            var own = attempts.Where((at, index) => index % 3 == place && at > from + 0.1 && at < back).ToArray();
            Assert.Contains(own, at => at > left + 4);
            Assert.All(own, at => Assert.Equal(at < left + 4, blocked.Contains(at)));
        }
    }

    [Theory]
    [InlineData("skill_incinerator_turret")]
    [InlineData("skill_firestarter_chem_launcher")]
    [InlineData("skill_blinder_firefly")]
    public void WithoutTalentTriggersNoStatusStopsFire(string skill)
    {
        Assert.True(StopsFireSkillFight(skill).Incoming!.BlockedShots > 0);
        Assert.Equal(0, StopsFireSkillFight(skill, driven: false).Incoming!.BlockedShots);
    }

    [Fact]
    public void AStopsFireStatOtherThanZeroOrOneIsRefused() =>
        Assert.Equal("incoming-stat-invalid", Assert.Throws<SimulationException>(() => StopsFireFight(StopsFirePack(["blinded"], blind: "0.5"), "1")).Code);
}
