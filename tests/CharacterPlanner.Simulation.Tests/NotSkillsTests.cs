using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

// Rules that pass over some skill kills and hits: of skills damaging through an agent the player owns (Outsider, Preservation, Ignited), or by a skill's own
// status ticks (Skilled, Tech Support).
public sealed class NotSkillsTests : FightTests
{
    private const string Preservation = "weapon_talent_preservation";
    private const string Ignited = "weapon_talent_ignited";

    // The committed pack with this talent left only the skill_kill half of its rules, changed as asked, passing over these skills.
    private static CompiledPackExpressions Pack(string talent, Func<SimTriggerDefinition, SimTriggerDefinition> change, params string[] not)
    {
        var pack = CommittedPack().Pack;
        var changed = pack with
        {
            Simulation = pack.Simulation with
            {
                Triggers = [.. pack.Simulation.Triggers.Where(rule => rule.Talent != talent || rule.On == "skill_kill" || rule.Also.Any(gain => gain.On == "skill_kill"))
                    .Select(rule => rule.Talent == talent ? change(rule) with { NotSkills = [.. not] } : rule)]
            }
        };
        Assert.DoesNotContain(PackValidator.Validate(changed).Diagnostics, diagnostic => diagnostic.Severity == "error");
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
    }

    // Weak enemies, all the kills the rule can hear being the skill's. With a spacing there are three, the one being shot at 30 m.
    private static DummyFightResult Fight(CompiledPackExpressions pack, string talent, string skill, double duration, bool others = false) =>
        Fight(pack, R266M4("primary_weapon", talent).WithActiveSkillSelection("skill_slot_1", skill), duration, others);

    private static DummyFightResult Fight(CompiledPackExpressions pack, BuildSnapshot build, double duration, bool others = false) =>
        DummyWeaponSimulator.RunAgainstTargets(pack, build,
            Context.Add("enemy_target", "1").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0"),
            new()
            {
                Duration = duration,
                Mode = SimulationMode.Random,
                Iterations = 4,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeIncoming = true,
                IncludeSkills = true,
                EnemiesAtOnce = others ? 3 : null,
                EnemySpacing = others ? 1 : null,
                TargetDistances = others ? [30, 10, 10] : []
            },
            cancellationToken: TestContext.Current.CancellationToken);

    private static BuildSnapshot OnGear(string talent)
    {
        var item = CommittedPack().Pack.Items.First(entry => entry.Slot is "chest" or "backpack" && entry.TalentSlots.Any(slot => slot.Choices.Contains(talent)));
        return R266M4Bare().WithEquipment(item.Slot, item.ID).WithTalentSelection(item.Slot, item.TalentSlots.First(slot => slot.Choices.Contains(talent)).ID, talent);
    }

    [Theory]
    [InlineData("skill_assault_turret")]
    [InlineData("skill_explosive_sticky_bomb")]
    public void ASkillsKillOfTheEnemyBeingShotIsPassedOverOnlyForASkillNamed(string skill)
    {
        double Repair(params string[] not) => Fight(Pack(Preservation, rule => rule, not), Preservation, skill, 60).TimedTriggerUptime["preservation_repair"].Seconds;
        var other = skill == "skill_assault_turret" ? "skill_explosive_sticky_bomb" : "skill_assault_turret";
        var plain = Repair();
        Assert.True(plain > 0);
        Assert.Equal(plain, Repair(other));
        Assert.Equal(0, Repair(skill));
        Assert.Equal(0, Repair(other, skill));
    }

    [Fact]
    public void ASkillsKillOfAnotherEnemyIsPassedOverToo()
    {
        // Only the two other enemies are within the rule's 20 m, so these kills aren't the enemy being shot's.
        double Repair(params string[] not) =>
            Fight(Pack(Preservation, rule => rule with { Within = 20 }, not), Preservation, "skill_explosive_seeker_mine", 10, others: true).TimedTriggerUptime["preservation_repair"].Seconds;
        var plain = Repair();
        Assert.True(plain > 0);
        Assert.Equal(plain, Repair("skill_assault_turret"));
        Assert.Equal(0, Repair("skill_explosive_seeker_mine"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStatusRulesCountPassesThemOver(bool others)
    {
        // Ignited counting two skill kills, no weapon kills.
        double Burning(params string[] not) => Fight(Pack(Ignited, rule => rule with { On = "skill_kill", Also = [], Count = 2, Within = others ? 20 : 0 }, not), Ignited,
            "skill_explosive_seeker_mine", 90, others).TargetStatusUptime["burning"].Seconds;
        var plain = Burning();
        Assert.True(plain > 0);
        Assert.Equal(plain, Burning("skill_assault_turret"));
        Assert.Equal(0, Burning("skill_explosive_seeker_mine"));
    }

    [Fact]
    public void AnAlsoGainPassesThemOverAndTheRulesOwnEventStays()
    {
        // Ignited counts four kills of either kind. Three weapon kills and a turret's don't light the next hit; a fourth weapon kill does.
        var pack = Pack(Ignited, rule => rule, "skill_assault_turret");
        var statuses = new StatusTriggerState(pack, pack.Pack.Simulation.Triggers.Where(rule => rule.Talent == Ignited));
        for (var kill = 1; kill <= 3; kill++) { statuses.Fire("kill", kill); }
        statuses.BySkill = new("skill_assault_turret", false);
        statuses.Fire("skill_kill", 4);
        statuses.BySkill = null;
        statuses.Fire("hit", 5);
        Assert.DoesNotContain("burning", statuses.Active(5));
        statuses.BySkill = new("skill_explosive_sticky_bomb", false);
        statuses.Fire("skill_kill", 6);
        statuses.Fire("hit", 7);
        Assert.Contains("burning", statuses.Active(7));
    }

    [Theory]
    [InlineData("gear_talent_spark", 238_825, 222_484)]
    [InlineData("weapon_talent_in_sync", 235_233, 228_963)]
    [InlineData("gear_talent_tag_team", 227_737, 222_484)]
    public void ASkillsHitsArePassedOverToo(string talent, double heard, double passed)
    {
        // SKILL_LISTS_SOURCE_REVIEW.md section 4: the Oxidizer's cloud, heard and, as the committed rows have it since R286, passed over, which gives the fight without the rule.
        var build = (talent.StartsWith("weapon", StringComparison.Ordinal) ? R266M4("primary_weapon", talent) : OnGear(talent)).WithActiveSkillSelection("skill_slot_1", "skill_oxidizer_chem_launcher");
        double Total(bool committed)
        {
            var pack = CommittedPack().Pack;
            var all = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with
            {
                Simulation = pack.Simulation with
                { Triggers = [.. pack.Simulation.Triggers.Select(rule => rule.Talent == talent && rule.On == "skill_hit" ? rule with { NotSkills = [] } : rule)] }
            }).Compiled);
            return DummyWeaponSimulator.RunAgainstTargets(committed ? CommittedPack() : all, build,
                Context.Add("enemy_target", "1").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0"),
                new() { Duration = 120, Mode = SimulationMode.Random, Iterations = 100, Seed = 1, DriveSimpleBuffs = true, IncludeIncoming = true, IncludeSkills = true, EnemiesAtOnce = 3, EnemySpacing = 4 },
                cancellationToken: TestContext.Current.CancellationToken).TotalDps!.Mean;
        }
        Assert.Equal(heard, Total(committed: false), 0.5);
        Assert.Equal(passed, Total(committed: true), 0.5);
    }

    [Fact]
    public void EachSkillsHitOnAnotherEnemyIsHeardApart()
    {
        // A seeker lands on the two enemies within 20 m, neither the one being shot, and a shell 1 s later. Passing over either one leaves the other's hit.
        const string talent = "gear_talent_spark";
        string[] skills = ["skill_explosive_seeker_mine", "skill_artillery_turret"];
        double Active(params string[] not)
        {
            var pack = CommittedPack().Pack;
            var changed = pack with
            {
                Simulation = pack.Simulation with
                { Triggers = [.. pack.Simulation.Triggers.Select(rule => rule.Talent == talent ? rule with { AnyEnemy = true, Within = 20, NotSkills = [.. not] } : rule)] }
            };
            var build = OnGear(talent).WithActiveSkillSelection("skill_slot_1", skills[0]).WithActiveSkillSelection("skill_slot_2", skills[1]);
            return Fight(Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled), build, 5, others: true).TimedTriggerUptime["spark_active"].Seconds;
        }
        Assert.Equal(5, Active());
        Assert.Equal(4, Active(skills[0]));
        Assert.Equal(5, Active(skills[1]));
        Assert.Equal(0, Active(skills));
    }

    [Fact]
    public void AKillPassedOverStartsNoCooldown()
    {
        // Outsider's 10 s cooldown: a turret's kill at 1 s leaves the sticky bomb's at 2 s free to start it.
        const string talent = "weapon_talent_outsider";
        var pack = Pack(talent, rule => rule, "skill_assault_turret");
        var buffs = new TimedBuffState(pack.Pack.Simulation.Triggers.Where(rule => rule.Talent == talent)) { BySkill = new("skill_assault_turret", false) };
        buffs.Fire("skill_kill", 1);
        Assert.False(buffs.Gates(1.5).Open("outsider_active", false));
        buffs.BySkill = new("skill_explosive_sticky_bomb", false);
        buffs.Fire("skill_kill", 2);
        Assert.True(buffs.Gates(2.5).Open("outsider_active", false));
    }

    [Theory]
    [InlineData("skill_firestarter_chem_launcher", true)]
    [InlineData("skill_explosive_sticky_bomb", false)]
    public void ATicksKillIsPassedOverForASkillNamed(string skill, bool ticks)
    {
        // Tech Support hears skills' kills. The Firestarter's burn makes some of its kills; an Explosive Sticky Bomb has no status.
        const string talent = "gear_talent_tech_support";
        var build = OnGear(talent).WithActiveSkillSelection("skill_slot_1", skill);
        (double Active, double Kills) Read(bool not)
        {
            var fight = Fight(Pack(talent, rule => rule with { NotTicksOf = not ? ["skill_firestarter_chem_launcher"] : [] }), build, 120);
            return (fight.TimedTriggerUptime["tech_support_active"].Seconds, fight.Kills);
        }
        var (plain, passed) = (Read(false), Read(true));
        Assert.True(passed.Active > 0);
        Assert.True(ticks ? passed.Active < plain.Active : passed == plain, $"{plain} to {passed}");
    }

    [Fact]
    public void NotTicksOfPassesOverThatSkillsTicksAlone()
    {
        const string talent = "gear_talent_tech_support";
        var pack = Pack(talent, rule => rule with { NotTicksOf = ["skill_firestarter_chem_launcher"] });
        var buffs = new TimedBuffState(pack.Pack.Simulation.Triggers.Where(rule => rule.Talent == talent)) { BySkill = new("skill_firestarter_chem_launcher", true) };
        buffs.Fire("skill_kill", 1);
        Assert.False(buffs.Gates(1.5).Open("tech_support_active", false));
        buffs.BySkill = new("skill_firestarter_chem_launcher", false);
        buffs.Fire("skill_kill", 2);
        Assert.True(buffs.Gates(2.5).Open("tech_support_active", false));
        // Another skill's tick isn't named, so it renews the 20 s buff.
        buffs.BySkill = new("skill_incinerator_turret", true);
        buffs.Fire("skill_kill", 10);
        Assert.True(buffs.Gates(29).Open("tech_support_active", false));
        // A status rule's count too: Ignited's four kills, three of the weapon's and one of a tick's, then the skill's own.
        pack = Pack(Ignited, rule => rule with { NotTicksOf = ["skill_firestarter_chem_launcher"] });
        var statuses = new StatusTriggerState(pack, pack.Pack.Simulation.Triggers.Where(rule => rule.Talent == Ignited));
        for (var kill = 1; kill <= 3; kill++) { statuses.Fire("kill", kill); }
        foreach (var (tick, burns, at) in new[] { (true, false, 4), (false, true, 6) })
        {
            statuses.BySkill = new("skill_firestarter_chem_launcher", tick);
            statuses.Fire("skill_kill", at);
            statuses.BySkill = null;
            statuses.Fire("hit", at + 1);
            Assert.Equal(burns, statuses.Active(at + 1).Contains("burning"));
        }
    }

    [Fact]
    public void TheCommittedRowsListTheSkillsReadFromTheSource()
    {
        // R284: the nine skills whose damage names their own agent. R285: the five whose status names the player.
        string[] agents =
        [
            "skill_assault_turret", "skill_incinerator_turret", "skill_sniper_turret", "skill_striker_drone", "skill_bombardier_drone",
            "skill_explosive_seeker_mine", "skill_airburst_seeker_mine", "skill_cluster_seeker_mine", "skill_blackout_seeker"
        ];
        string[] ticks = ["skill_burn_sticky_bomb", "skill_firestarter_chem_launcher", "skill_stinger_hive", "skill_artillery_turret", "skill_gas_bomber_drone"];
        var rules = CommittedPack().Pack.Simulation.Triggers;
        string[] Talents(string slot, params string[] names) => [.. names.SelectMany(name => new[] { $"{slot}_talent_{name}", $"{slot}_talent_perfect_{name}" }).Order()];
        var passing = rules.Where(rule => !rule.NotSkills.IsEmpty && rule.NotTicksOf.IsEmpty && rule.On != "skill_hit").ToArray();
        Assert.Equal(Talents("weapon", "outsider", "preservation", "ignited"), passing.Select(rule => rule.Talent).Order());
        Assert.All(passing, rule => Assert.Equal(agents, rule.NotSkills));
        var ticking = rules.Where(rule => !rule.NotTicksOf.IsEmpty).ToArray();
        Assert.Equal(Talents("gear", "skilled", "tech_support"), ticking.Select(rule => rule.Talent).Order());
        Assert.All(ticking, rule => Assert.Equal(ticks, rule.NotTicksOf));
        // These two leave out the clouds' kills as well: a talent rule deals their damage, no skill's script (SKILL_LISTS_HANDOFF.md).
        string[] clouds = ["skill_oxidizer_chem_launcher", "skill_corrosive_trap"];
        Assert.All(ticking, rule => Assert.Equal(clouds, rule.NotSkills));
        // Nor do the clouds' hits set off the talents that hear a skill's (R286).
        var hearing = rules.Where(rule => rule.On == "skill_hit").ToArray();
        Assert.Equal(Talents("gear", "spark", "tag_team").Concat(Talents("weapon", "in_sync")).Append("gear_talent_veer_override").Order(), hearing.Select(rule => rule.Talent).Order());
        Assert.All(hearing, rule => Assert.Equal(clouds, rule.NotSkills));
    }

    [Theory]
    [InlineData(Ignited, "skill_assault_turret", 258_139, 0)]
    [InlineData("gear_talent_tech_support", "skill_firestarter_chem_launcher", 0, 16.9)]
    [InlineData("gear_talent_tech_support", "skill_oxidizer_chem_launcher", 222_484, 0, 100)]
    public void TheCommittedRowsGiveShadeTechsFigures(string talent, string skill, double total, double active, int fights = 200)
    {
        // R285_HANDOFF.md and SKILL_LISTS_HANDOFF.md: 120 s, three enemies 4 m apart. Without the rows, 259,806, 34.7 s, and 222,687 with 48.0 s.
        var build = (talent == Ignited ? R266M4("primary_weapon", talent) : OnGear(talent)).WithActiveSkillSelection("skill_slot_1", skill);
        var fight = DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build, Context.Add("enemy_target", "1").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0"),
            new() { Duration = 120, Mode = SimulationMode.Random, Iterations = fights, Seed = 1, DriveSimpleBuffs = true, IncludeIncoming = true, IncludeSkills = true, EnemiesAtOnce = 3, EnemySpacing = 4 },
            cancellationToken: TestContext.Current.CancellationToken);
        if (total > 0) { Assert.Equal(total, fight.TotalDps!.Mean, 0.5); }
        if (talent != Ignited) { Assert.Equal(active, fight.TimedTriggerUptime["tech_support_active"].Seconds, 0.05); }
    }

    [Fact]
    public void ItValidatesAndRoundTrips()
    {
        var pack = CommittedPack().Pack;
        var index = pack.Simulation.Triggers.IndexOf(pack.Simulation.Triggers.First(rule => rule.Talent == Preservation && rule.On == "skill_kill"));
        var row = pack.Simulation.Triggers[index];
        GamePack With(SimTriggerDefinition rule) => pack with { Simulation = pack.Simulation with { Triggers = pack.Simulation.Triggers.SetItem(index, rule) } };
        string[] skills = ["skill_assault_turret", "skill_striker_drone"];
        var written = With(row with { NotSkills = [.. skills], NotTicksOf = ["skill_firestarter_chem_launcher"] });
        Assert.DoesNotContain(PackValidator.Validate(written).Diagnostics, entry => entry.Severity == "error");
        var read = Assert.IsType<GamePack>(PackReader.Read(PackWriter.Write(written)).Pack).Simulation.Triggers[index];
        Assert.Equal(skills, read.NotSkills);
        Assert.Equal(["skill_firestarter_chem_launcher"], read.NotTicksOf);
        // On hits too, but a tick is no hit.
        Assert.DoesNotContain(PackValidator.Validate(With(row with { On = "skill_hit" })).Diagnostics, entry => entry.Path == $"simulation.triggers[{index}].notSkills");
        Assert.Contains(PackValidator.Validate(With(row with { On = "skill_hit", NotTicksOf = ["skill_firestarter_chem_launcher"] })).Diagnostics,
            entry => entry.Path == $"simulation.triggers[{index}].notTicksOf");
        // A skill without a ticking status, one named twice or in both lists, and a rule on another event.
        foreach (var bad in new[]
        {
            row with { NotTicksOf = ["skill_explosive_sticky_bomb"] }, row with { NotTicksOf = ["skill_firestarter_chem_launcher", "skill_firestarter_chem_launcher"] },
            row with { NotTicksOf = ["skill_firestarter_chem_launcher"], NotSkills = ["skill_firestarter_chem_launcher"] }, row with { NotTicksOf = ["skill_firestarter_chem_launcher"], On = "kill" }
        })
        { Assert.Contains(PackValidator.Validate(With(bad)).Diagnostics, entry => entry.Path == $"simulation.triggers[{index}].notTicksOf"); }
        foreach (var bad in new[]
        {
            row with { NotSkills = [.. skills], On = "hit" }, row with { NotSkills = ["nope"] }, row with { NotSkills = ["skill_assault_turret", "skill_assault_turret"] },
            row with { NotSkills = [.. skills], On = "kill" }
        })
        { Assert.Contains(PackValidator.Validate(With(bad)).Diagnostics, entry => entry.Path == $"simulation.triggers[{index}].notSkills"); }
    }
}
