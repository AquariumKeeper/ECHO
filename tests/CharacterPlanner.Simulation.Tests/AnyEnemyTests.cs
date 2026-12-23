using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

// ADR 0076 stage 1: rules hearing their statuses and kills on every enemy.
public sealed class AnyEnemyTests : FightTests
{
    // The committed pack with these talents' rules on this event hearing any enemy, or not, changed further as asked.
    private static CompiledPackExpressions AnyEnemyPack(bool any, string talent, string on, Func<SimTriggerDefinition, SimTriggerDefinition>? change = null)
    {
        var pack = CommittedPack().Pack;
        var changed = pack with
        {
            Simulation = pack.Simulation with
            {
                Triggers = [.. pack.Simulation.Triggers.Select(rule => rule.Talent == talent && rule.On == on ? (change?.Invoke(rule) ?? rule) with { AnyEnemy = any } : rule)]
            }
        };
        Assert.DoesNotContain(PackValidator.Validate(changed).Diagnostics, diagnostic => diagnostic.Severity == "error");
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
    }

    // Three enemies 3 m apart: the one being shot at 30 m and the others at 10 m, so a rule reaching 20 m hears only the others.
    private static DummyFightResult NearOthersFight(CompiledPackExpressions pack, BuildSnapshot build, double duration, string target = "5") =>
        DummyWeaponSimulator.RunAgainstTargets(pack, build, Context.Add("enemy_target", target).Add("enemy_difficulty", target == "5" ? "4" : "1").Add("enemy_hit_rate", "0"),
            new()
            {
                Duration = duration,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeIncoming = true,
                IncludeSkills = true,
                EnemiesAtOnce = 3,
                EnemySpacing = 1,
                TargetDistances = [30, 10, 10],
                CaptureFirstFightEvents = true
            },
            cancellationToken: TestContext.Current.CancellationToken);

    private static BuildSnapshot WithGearTalent(BuildSnapshot build, string talent)
    {
        var item = CommittedPack().Pack.Items.First(entry => entry.Slot is "chest" or "backpack" && entry.TalentSlots.Any(slot => slot.Choices.Contains(talent)));
        return build.WithEquipment(item.Slot, item.ID).WithTalentSelection(item.Slot, item.TalentSlots.First(entry => entry.Choices.Contains(talent)).ID, talent);
    }

    private const string AnyEnemyNoteStart = "Talents reacting to every enemy, not only the one being shot";

    [Theory]
    [InlineData("gear_talent_galvanize", "galvanize_active")]
    [InlineData("gear_talent_wicked", "wicked_active")]
    public void AStatusNewlyOnAnotherEnemyIsHeardAtThatEnemysDistance(string talent, string key)
    {
        // A Shock Trap shocks all three. The enemy being shot is out of the rule's 20 m, and the others within it.
        var build = WithGearTalent(R266M4Bare(), talent).WithActiveSkillSelection("skill_slot_1", "skill_shock_trap");
        DummyFightResult Fight(bool any, double within) => NearOthersFight(AnyEnemyPack(any, talent, "status_applied", rule => rule with { Within = within }), build, 5);
        var heard = Fight(true, 20);
        Assert.True(heard.TimedTriggerUptime[key].Seconds > 0);
        Assert.Contains(heard.Limitations, note => note.StartsWith(AnyEnemyNoteStart, StringComparison.Ordinal));
        // Without the field the rule hears only the enemy being shot; with it, a range no enemy is in still shuts it out.
        var unheard = Fight(false, 20);
        Assert.Equal(0, unheard.TimedTriggerUptime[key].Seconds);
        Assert.DoesNotContain(unheard.Limitations, note => note.StartsWith(AnyEnemyNoteStart, StringComparison.Ordinal));
        Assert.Equal(0, Fight(true, 5).TimedTriggerUptime[key].Seconds);
    }

    [Fact]
    public void ASkillsKillOfAnotherEnemyIsHeardAsASkillKill()
    {
        // An Explosive Sticky Bomb kills all three weak enemies; only the others are within the rule's 20 m.
        var build = WithGearTalent(R266M4Bare(), "gear_talent_tech_support").WithActiveSkillSelection("skill_slot_1", "skill_explosive_sticky_bomb");
        DummyFightResult Fight(bool any) => NearOthersFight(AnyEnemyPack(any, "gear_talent_tech_support", "skill_kill", rule => rule with { Within = 20 }), build, 5, "1");
        var heard = Fight(true);
        Assert.Contains(heard.FirstFightEvents, entry => entry.Kind == DummyEventKind.SkillAreaHit);
        Assert.True(heard.TimedTriggerUptime["tech_support_active"].Seconds > 0);
        Assert.Equal(0, Fight(false).TimedTriggerUptime["tech_support_active"].Seconds);
    }

    [Theory]
    [InlineData("weapon_talent_preservation", "kill", true)]
    [InlineData("weapon_talent_preservation", "skill_kill", false)]
    [InlineData("weapon_talent_ignited", "kill", true)]
    public void AWeaponTalentHearsABleedsKillOnlyByItsKillRule(string talent, string on, bool moves)
    {
        // Trauma's bleed finishes some enemies. A kill rule hears those kills with the field; a skill_kill rule doesn't, since a tick
        // isn't a skill's kill. Ignited's is a status rule, counting kills toward its burn.
        var build = R266M4("chest", "gear_talent_trauma").WithTalentSelection("primary_weapon", "talent", talent);
        double Seconds(bool any)
        {
            var fight = DummyWeaponSimulator.RunAgainstTargets(AnyEnemyPack(any, talent, on), build, Context.Add("enemy_target", "1").Add("enemy_difficulty", "1"),
                new() { Duration = 120, Mode = SimulationMode.Random, Iterations = 40, Seed = 1, DriveSimpleBuffs = true }, cancellationToken: TestContext.Current.CancellationToken);
            return talent == "weapon_talent_ignited" ? fight.TargetStatusUptime["burning"].Seconds : fight.TimedTriggerUptime["preservation_repair"].Seconds;
        }
        var (plain, heard) = (Seconds(false), Seconds(true));
        Assert.True(plain > 0);
        Assert.True(moves ? heard > plain : heard == plain, $"{plain} to {heard}");
    }

    [Theory]
    [InlineData("skill_shock_trap")]
    [InlineData("skill_artillery_turret")]
    public void EachEnemysStatusIsHeardOnceAndNotAgainAsItsRefreshed(string skill)
    {
        // Stacks gained on a status show how often it's heard: once for each of the three enemies, the one being shot by its own event,
        // though the Artillery Turret's second and third shells put its bleed on again. Without the field, only that one's is.
        var build = WithGearTalent(R266M4Bare(), "gear_talent_bloodsucker").WithActiveSkillSelection("skill_slot_1", skill);
        double Stacks(bool any) => NearOthersFight(AnyEnemyPack(any, "gear_talent_bloodsucker", "kill", rule => rule with { On = "status_applied", Duration = 60 }), build, 5)
            .TimedTriggerUptime["bloodsucker_stacks"] is { Seconds: > 0 } uptime ? Math.Round(uptime.MeanStacks!.Value) : 0;
        Assert.Equal((1, 3), (Stacks(false), Stacks(true)));
    }

    [Fact]
    public void AWeaponTalentHearsASkillsKillOfAnotherEnemy()
    {
        // As Tech Support above, for the talents of the weapon in hand.
        var build = R266M4("primary_weapon", "weapon_talent_preservation").WithActiveSkillSelection("skill_slot_1", "skill_explosive_sticky_bomb");
        double Seconds(bool any) => NearOthersFight(AnyEnemyPack(any, "weapon_talent_preservation", "skill_kill", rule => rule with { Within = 20 }), build, 0.05, "1")
            .TimedTriggerUptime["preservation_repair"].Seconds;
        Assert.Equal(0, Seconds(false));
        Assert.True(Seconds(true) > 0);
    }

    [Fact]
    public void SalvageRefillsOnABleedsKill()
    {
        // Its refill reaches the magazine, so with the kills Trauma's bleed makes the weapon reloads less. At a chance of 1, no draw differs.
        var weapon = CommittedPack().Pack.Items.First(item => item.TalentSlots.Any(slot => slot.Choices.Contains("weapon_talent_salvage")));
        var build = R266M4("chest", "gear_talent_trauma").WithEquipment(weapon.Slot, weapon.ID)
            .WithTalentSelection(weapon.Slot, weapon.TalentSlots.First(slot => slot.Choices.Contains("weapon_talent_salvage")).ID, "weapon_talent_salvage");
        double Reloads(bool any) => DummyWeaponSimulator.RunAgainstTargets(AnyEnemyPack(any, "weapon_talent_salvage", "kill", rule => rule with { Chance = 1 }), build,
            Context.SetItem(GamePack.WeaponSlotSelector, weapon.Slot).Add("enemy_target", "1").Add("enemy_difficulty", "1"),
            new() { Duration = 120, Mode = SimulationMode.Random, Iterations = 40, Seed = 1, DriveSimpleBuffs = true }, cancellationToken: TestContext.Current.CancellationToken).Reloads;
        var (plain, heard) = (Reloads(false), Reloads(true));
        Assert.True(heard < plain, $"{plain} to {heard}");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AStatusRuleCountsAnEventForAnyEnemyOnlyWithTheField(bool any)
    {
        var pack = AnyEnemyPack(any, "weapon_talent_ignited", "kill");
        var statuses = new StatusTriggerState(pack, pack.Pack.Simulation.Triggers.Where(rule => rule.Talent == "weapon_talent_ignited")) { AnyEnemyOnly = true };
        for (var kill = 1; kill <= 4; kill++) { statuses.Fire("kill", kill); }
        statuses.AnyEnemyOnly = false;
        statuses.Fire("hit", 5);
        Assert.Equal(any, statuses.Active(5).Contains("burning"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARulesAlsoGainIsHeardOnAnyEnemyWithTheRulesField(bool any)
    {
        // Ignited's count gains on skill_kill through its `also`: with the field, another enemy's skill kills count as well (the owner's
        // call, 2026-12-22, already true since r272).
        var pack = AnyEnemyPack(any, "weapon_talent_ignited", "kill");
        var statuses = new StatusTriggerState(pack, pack.Pack.Simulation.Triggers.Where(rule => rule.Talent == "weapon_talent_ignited")) { AnyEnemyOnly = true };
        for (var kill = 1; kill <= 4; kill++) { statuses.Fire("skill_kill", kill); }
        statuses.AnyEnemyOnly = false;
        statuses.Fire("hit", 5);
        Assert.Equal(any, statuses.Active(5).Contains("burning"));
    }

    [Fact]
    public void AGearTalentsKillRuleHearsEachKillOnce()
    {
        // Gear hears every kill already, so the field adds nothing to a kill rule there, whose stacks would show a second gain.
        var build = WithGearTalent(R266M4("chest", "gear_talent_trauma"), "gear_talent_bloodsucker");
        DummyFightResult Fight(bool any) => DummyWeaponSimulator.RunAgainstTargets(AnyEnemyPack(any, "gear_talent_bloodsucker", "kill"), build,
            Context.Add("enemy_target", "1").Add("enemy_difficulty", "1"),
            new() { Duration = 60, Mode = SimulationMode.Random, Iterations = 20, Seed = 1, DriveSimpleBuffs = true }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(Fight(false).TimedTriggerUptime["bloodsucker_stacks"], Fight(true).TimedTriggerUptime["bloodsucker_stacks"]);
    }

    [Fact]
    public void AnyEnemyValidatesAndRoundTrips()
    {
        var pack = CommittedPack().Pack;
        var wicked = pack.Simulation.Triggers.First(rule => rule.Key == "wicked_active");
        GamePack With(SimTriggerDefinition rule) => pack with { Simulation = pack.Simulation with { Triggers = [.. pack.Simulation.Triggers.Select(entry => entry == wicked ? rule : entry)] } };
        var written = With(wicked with { AnyEnemy = true });
        Assert.True(Assert.IsType<GamePack>(PackReader.Read(PackWriter.Write(written)).Pack).Simulation.Triggers.First(rule => rule.Key == "wicked_active").AnyEnemy);
        foreach (var bad in new[]
        {
            wicked with { AnyEnemy = true, On = "headshot" }, wicked with { AnyEnemy = true, Kind = "ready" }, wicked with { AnyEnemy = true, WhileNewlyOn = "burning" },
            wicked with { AnyEnemy = true, ResetOn = "target_death" }, wicked with { AnyEnemy = true, ConsumeOn = "kill" }
        })
        { Assert.Contains(PackValidator.Validate(With(bad)).Diagnostics, entry => entry.Path.EndsWith(".anyEnemy", StringComparison.Ordinal)); }
    }

    // ADR 0076 stage 2: Ember Engine's four pieces on the mask, gloves, holster and kneepads, leaving the chest and backpack free.
    private static BuildSnapshot EmberEngineFour(BuildSnapshot build) =>
        new[] { ("mask", "mask_ember_engine_mask"), ("gloves", "gloves_ember_engine_gloves"), ("holster", "holster_ember_engine_holster"), ("knees", "knees_ember_engine_kneepads") }
            .Aggregate(build, (next, piece) => next.WithEquipment(piece.Item1, piece.Item2));

    // Spontaneous Combustion's roll; other talents' rules share its key.
    private static bool IsRoll(SimTriggerDefinition rule) => rule.Talent == "gear_talent_spontaneous_combustion" && rule.ApplyNow;

    // Spontaneous Combustion's roll made sure to draw, so fights with and without the field take the same chances, hearing any enemy or not.
    private static CompiledPackExpressions CombustionPack(bool any)
    {
        var pack = CommittedPack().Pack;
        var changed = pack with
        {
            Simulation = pack.Simulation with
            {
                Triggers = [.. pack.Simulation.Triggers.Select(rule => IsRoll(rule) ? rule with { ChanceStat = "", AnyEnemy = any } : rule)]
            }
        };
        Assert.DoesNotContain(PackValidator.Validate(changed).Diagnostics, diagnostic => diagnostic.Severity == "error");
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
    }

    // Weak enemies three at once, 1 m apart and 10 m away, so a kill's blast reaches the others.
    private static DummyFightResult WeakThreeFight(CompiledPackExpressions pack, BuildSnapshot build, double duration) =>
        DummyWeaponSimulator.RunAgainstTargets(pack, build, Context.Add("enemy_target", "1").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0"),
            new()
            {
                Duration = duration,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeIncoming = true,
                EnemiesAtOnce = 3,
                EnemySpacing = 1,
                Distance = 10,
                CaptureFirstFightEvents = true
            },
            cancellationToken: TestContext.Current.CancellationToken);

    [Fact]
    public void SpontaneousCombustionRollsForYourStatusOnAnotherEnemy()
    {
        // Trauma's bleed on the enemy being shot rolls there, with or without the field. Creeping Death spreads the bleed to the others with
        // no event of their own; with the field the roll burns them there too.
        var build = WithGearTalent(EmberEngineFour(R266M4("chest", "gear_talent_trauma")), "gear_talent_creeping_death");
        Assert.Equal("gear_talent_trauma", build.TalentSelections["chest"]["talent"]);
        var (plain, heard) = (WeakThreeFight(CombustionPack(false), build, 30), WeakThreeFight(CombustionPack(true), build, 30));
        int Burns(DummyFightResult fight) => fight.FirstFightEvents.Count(entry => entry.Kind == DummyEventKind.BurnTick);
        Assert.True(Burns(plain) > 0);
        Assert.True(Burns(heard) > Burns(plain), $"{Burns(plain)} to {Burns(heard)}");
        Assert.Contains(heard.Limitations, note => note.StartsWith(AnyEnemyNoteStart, StringComparison.Ordinal) && note.Contains("Spontaneous Combustion", StringComparison.Ordinal));
    }

    [Fact]
    public void ASkillsOwnStatusOnAnotherEnemyRollsNothing()
    {
        // ADR 0046's decision 1: a skill's own statuses don't roll. The Shock Trap shocks all three, and nothing burns, with the field or without.
        var build = EmberEngineFour(R266M4Bare()).WithActiveSkillSelection("skill_slot_1", "skill_shock_trap");
        foreach (var any in new[] { false, true })
        {
            var fight = NearOthersFight(CombustionPack(any), build, 5);
            Assert.True(fight.TargetStatusUptime["shocked"].Seconds > 0);
            Assert.DoesNotContain(fight.FirstFightEvents, entry => entry.Kind == DummyEventKind.BurnTick);
        }
    }

    [Fact]
    public void OnAnotherEnemyOnlyARollWithTheFieldDraws()
    {
        // Another enemy's event reaches only the rules hearing any enemy; a draw there holds the block too.
        foreach (var any in new[] { false, true })
        {
            var pack = CombustionPack(any);
            var state = new StatusTriggerState(pack, [pack.Pack.Simulation.Triggers.Single(IsRoll)]) { AnyEnemyOnly = true };
            Assert.Equal(any, state.RollsAnyEnemy);
            Assert.Equal(any, state.RollNewlyOn(["bleeding"], 1));
            Assert.Equal(any, state.Blocked("gear_talent_spontaneous_combustion", 1.2));
        }
    }

    [Fact]
    public void AnyEnemyFitsARollButNoOtherStatusRuleOnAStatus()
    {
        var pack = CommittedPack().Pack;
        var roll = pack.Simulation.Triggers.Single(IsRoll);
        GamePack With(SimTriggerDefinition rule) => pack with { Simulation = pack.Simulation with { Triggers = [.. pack.Simulation.Triggers.Select(entry => entry == roll ? rule : entry)] } };
        Assert.DoesNotContain(PackValidator.Validate(With(roll with { AnyEnemy = true })).Diagnostics, entry => entry.Severity == "error");
        var plain = roll with { AnyEnemy = true, ApplyNow = false, OnStatuses = [], ChanceStat = "", BlockFor = 0 };
        Assert.Contains(PackValidator.Validate(With(plain)).Diagnostics, entry => entry.Path.EndsWith(".anyEnemy", StringComparison.Ordinal));
    }

    // ADR 0076 stage 3: Veer Override's mark on every enemy a skill hits.
    [Fact]
    public void VeerOverrideMarksEveryEnemyASkillHits()
    {
        // R225's build (four Apex Protocol pieces) with an Explosive Sticky Bomb, three enemies 1 m apart: its blast hits all three. With the
        // field each one hit is marked, so the enemies shot next arrive marked, and the mark is on for longer. The mark here waits for no
        // stacks, so every hit marks.
        const string key = "veer_override_mark_active";
        var build = R227Build("primary_weapon_acr", "mask_zenith_mask", "chest_apogee_chest_plate", "gloves_pinnacle_gloves", "holster_acme_holster")
            .WithActiveSkillSelection("skill_slot_1", "skill_explosive_sticky_bomb");
        DummyFightResult Fight(bool any) => DummyWeaponSimulator.RunAgainstTargets(AnyEnemyPack(any, "gear_talent_veer_override", "skill_hit", rule => rule with { WhileKey = "", WhileFull = false }), build,
            Context.Add("enemy_target", "5").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0").Add("practical_headshot_share", "0"),
            new()
            {
                Duration = 120,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeSkills = true,
                IncludeIncoming = true,
                EnemiesAtOnce = 3,
                EnemySpacing = 1,
                CaptureFirstFightEvents = true
            },
            cancellationToken: TestContext.Current.CancellationToken);
        var (plain, heard) = (Fight(false), Fight(true));
        Assert.Contains(plain.FirstFightEvents, entry => entry.Kind == DummyEventKind.SkillAreaHit);
        Assert.True(On(plain, key) > 0);
        // 3.05 s to 16.62 s: a mark landing on the enemy being shot in place of the one hit gives about 4 s.
        Assert.True(On(heard, key) > 3 * On(plain, key), $"{On(plain, key)} to {On(heard, key)}");
        Assert.True(heard.WeaponDps.Mean > plain.WeaponDps.Mean);
    }

    [Fact]
    public void AnyEnemyFitsAMarkOnASkillHitButNoOtherRuleHeldOnEachEnemy()
    {
        var pack = CommittedPack().Pack;
        var veer = pack.Simulation.Triggers.Single(rule => rule.Talent == "gear_talent_veer_override" && rule.On == "skill_hit");
        GamePack With(SimTriggerDefinition rule) => pack with { Simulation = pack.Simulation with { Triggers = [.. pack.Simulation.Triggers.Select(entry => entry == veer ? rule : entry)] } };
        Assert.DoesNotContain(PackValidator.Validate(With(veer with { AnyEnemy = true })).Diagnostics, entry => entry.Severity == "error");
        foreach (var bad in new[]
        {
            veer with { AnyEnemy = true, On = "kill" }, veer with { AnyEnemy = true, On = "status_applied" }
        })
        { Assert.Contains(PackValidator.Validate(With(bad)).Diagnostics, entry => entry.Path.EndsWith(".anyEnemy", StringComparison.Ordinal)); }
        Assert.False(new SimTriggerDefinition { Kind = "status", On = "skill_hit", AnyEnemy = true }.AnyEnemyFits);
        // Only a reset or consume at the death holds a rule on each enemy; any other target_death would reach a gain from another enemy.
        Assert.False((veer with { AnyEnemy = true, ResetOn = "", CancelOn = "target_death" }).AnyEnemyFits);
        Assert.False((veer with { AnyEnemy = true, ResetOn = "", RefreshOn = "target_death" }).AnyEnemyFits);
        Assert.False((veer with { AnyEnemy = true, AlsoResetOn = "target_death" }).AnyEnemyFits);
    }

    // ADR 0076 stage 3: Afterburn's reload detonating every enemy's stacks.
    private static CompiledPackExpressions AfterburnPack(bool every)
    {
        var pack = CommittedPack().Pack;
        var changed = pack with
        {
            Simulation = pack.Simulation with
            {
                TalentDamage = [.. pack.Simulation.TalentDamage.Select(row => row.Talent == "gear_talent_afterburn" ? row with { EveryEnemy = every } : row)]
            }
        };
        Assert.DoesNotContain(PackValidator.Validate(changed).Diagnostics, diagnostic => diagnostic.Severity == "error");
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
    }

    [Fact]
    public void AfterburnsReloadDetonatesEveryEnemysStacks()
    {
        // Trauma bleeds the enemy being shot. Focus fire moves on every 2 s, so the enemies left behind keep their stacks. With the field a reload detonates theirs too, each from
        // its own; without it only the enemy being shot's.
        var gloves = CommittedPack().Pack.Items.First(item => item.TalentSlots.Any(slot => slot.Choices.Contains("gear_talent_afterburn")));
        var build = R266M4("chest", "gear_talent_trauma").WithEquipment(gloves.Slot, gloves.ID)
            .WithTalentSelection(gloves.Slot, gloves.TalentSlots.First(slot => slot.Choices.Contains("gear_talent_afterburn")).ID, "gear_talent_afterburn");
        DummyFightResult Fight(bool every) => DummyWeaponSimulator.RunAgainstTargets(AfterburnPack(every), build,
            Context.Add("enemy_target", "5").Add("enemy_difficulty", "4").Add("enemy_hit_rate", "0"),
            new()
            {
                Duration = 30,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeIncoming = true,
                EnemiesAtOnce = 3,
                FocusSeconds = 2,
                CaptureFirstFightEvents = true
            },
            cancellationToken: TestContext.Current.CancellationToken);
        var (plain, every) = (Fight(false), Fight(true));
        int Ticks(DummyFightResult fight) => fight.FirstFightEvents.Count(entry => entry.Kind == DummyEventKind.TalentTick && entry.Damage > 0);
        double Sum(DummyFightResult fight) => fight.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.TalentTick).Sum(entry => entry.Damage);
        // 5 detonations to 9, and 3,531,363 damage to 4,402,738. Read from the enemy being shot's stacks the others' would deal far less, and
        // left in place they'd detonate again at the next reload, more than doubling it.
        Assert.Equal((5, 9), (Ticks(plain), Ticks(every)));
        Assert.InRange(Sum(every), Sum(plain) * 1.1, Sum(plain) * 2);
        // Trauma's bleeds on the enemy being shot tick as before: the detonations elsewhere read nothing there.
        int Bleeds(DummyFightResult fight) => fight.FirstFightEvents.Count(entry => entry.Kind == DummyEventKind.BleedTick);
        Assert.Equal((16, 16), (Bleeds(plain), Bleeds(every)));
        Assert.Contains(every.Limitations, note => note.Contains("also detonates on every other living enemy", StringComparison.Ordinal));
        Assert.DoesNotContain(plain.Limitations, note => note.Contains("also detonates on every other living enemy", StringComparison.Ordinal));
    }

    [Fact]
    public void EveryEnemyNeedsStacksHeldOnEachEnemyThatItsEventResets()
    {
        var pack = CommittedPack().Pack;
        var row = pack.Simulation.TalentDamage.Single(entry => entry.Talent == "gear_talent_afterburn");
        GamePack With(SimTalentDamageDefinition changed) => pack with { Simulation = pack.Simulation with { TalentDamage = [.. pack.Simulation.TalentDamage.Select(entry => entry == row ? changed : entry)] } };
        var written = With(row with { EveryEnemy = true });
        Assert.DoesNotContain(PackValidator.Validate(written).Diagnostics, entry => entry.Severity == "error");
        Assert.True(Assert.IsType<GamePack>(PackReader.Read(PackWriter.Write(written)).Pack).Simulation.TalentDamage.Single(entry => entry.Talent == "gear_talent_afterburn").EveryEnemy);
        Assert.Contains(PackValidator.Validate(With(row with { EveryEnemy = true, On = "reload_end" })).Diagnostics, entry => entry.Path.EndsWith(".everyEnemy", StringComparison.Ordinal));
        var toxic = pack.Simulation.TalentDamage.First(entry => entry.Talent != "gear_talent_afterburn");
        Assert.Contains(PackValidator.Validate(pack with { Simulation = pack.Simulation with { TalentDamage = [.. pack.Simulation.TalentDamage.Select(entry => entry == toxic ? toxic with { EveryEnemy = true } : entry)] } }).Diagnostics,
            entry => entry.Path.EndsWith(".everyEnemy", StringComparison.Ordinal));
    }

    // ADR 0076 stage 3: Chemical Agent's stacks for each affected enemy in range.
    private static CompiledPackExpressions ChemicalAgentPack(double within, string[]? except = null)
    {
        var pack = CommittedPack().Pack;
        var changed = pack with
        {
            Simulation = pack.Simulation with
            {
                Triggers = [.. pack.Simulation.Triggers.Select(rule => IsCatalysis(rule) ? rule with { PerEnemyWithin = within, AnyStatusExcept = except is null ? rule.AnyStatusExcept : [.. except] } : rule)]
            }
        };
        Assert.DoesNotContain(PackValidator.Validate(changed).Diagnostics, diagnostic => diagnostic.Severity == "error");
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
    }

    // The enemy part: stacks a second while an enemy has a status, not the player part's.
    private static bool IsCatalysis(SimTriggerDefinition rule) => rule.Talent == "gear_talent_chemical_agent" && rule.Kind == "stacks" && rule.WhileStatus.Length > 0;

    // Three at once unless one at a time; no distances leaves every enemy's unknown.
    private static double? CatalysisStacks(double within, double[]? distances, bool oneAtATime = false, string[]? except = null)
    {
        // A Shock Trap shocks all three enemies, 1 m apart, so for a while each has a status.
        var item = CommittedPack().Pack.Items.First(entry => entry.TalentSlots.Any(slot => slot.Choices.Contains("gear_talent_chemical_agent")));
        var build = R266M4Bare().WithEquipment(item.Slot, item.ID)
            .WithTalentSelection(item.Slot, item.TalentSlots.First(slot => slot.Choices.Contains("gear_talent_chemical_agent")).ID, "gear_talent_chemical_agent")
            .WithActiveSkillSelection("skill_slot_1", "skill_shock_trap");
        var fight = DummyWeaponSimulator.RunAgainstTargets(ChemicalAgentPack(within, except), build,
            Context.Add("enemy_target", "5").Add("enemy_difficulty", "4").Add("enemy_hit_rate", "0"),
            new()
            {
                Duration = 10,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeIncoming = true,
                IncludeSkills = true,
                EnemiesAtOnce = oneAtATime ? null : 3,
                EnemySpacing = oneAtATime ? null : 1,
                TargetDistances = distances is null ? [] : [.. distances]
            },
            cancellationToken: TestContext.Current.CancellationToken);
        return fight.TimedTriggerUptime["catalysis_stacks"].MeanStacks;
    }

    [Fact]
    public void ChemicalAgentStacksForEachAffectedEnemyInRange()
    {
        // Without the field a second gains one stack while the enemy being shot has a status; with it one for each such enemy within range.
        var plain = CatalysisStacks(0, [10, 10, 10]);
        var near = CatalysisStacks(25, [10, 10, 10]);
        Assert.NotNull(plain);
        Assert.NotNull(near);
        // 0.6 stacks on average to 2.1: three enemies shocked at once gain three a second, and refreshed, they hold longer.
        Assert.InRange(near.Value, plain.Value * 3, plain.Value * 4);
        // The two others beyond the range count for nothing: the enemy being shot, within it, gains alone, as without the field.
        Assert.Equal(plain, CatalysisStacks(25, [10, 40, 40]));
        // None within: no stacks, though the enemy being shot is shocked.
        Assert.Equal(0, CatalysisStacks(25, [40, 40, 40]) ?? 0);
        // An enemy of unknown distance counts.
        Assert.Equal(near, CatalysisStacks(25, null));
        // A status the rule leaves out counts for nothing: the trap's shock, here.
        Assert.Equal(0, CatalysisStacks(25, [10, 10, 10], except: ["shocked"]) ?? 0);
        // One at a time the enemy being shot counts alone, as without the field, if within the range.
        var alone = CatalysisStacks(0, [10], oneAtATime: true);
        Assert.NotNull(alone);
        Assert.True(alone > 0);
        Assert.Equal(alone, CatalysisStacks(25, [10], oneAtATime: true));
        Assert.Equal(0, CatalysisStacks(25, [40], oneAtATime: true) ?? 0);
    }

    [Fact]
    public void PerEnemyWithinGoesOnAStacksRuleOnSecondWithWhileStatus()
    {
        var pack = CommittedPack().Pack;
        var rule = pack.Simulation.Triggers.Single(IsCatalysis);
        Assert.True((rule with { PerEnemyWithin = 25 }).PerEnemyWithinFits);
        Assert.False((rule with { PerEnemyWithin = 25, Kind = "buff" }).PerEnemyWithinFits);
        GamePack With(SimTriggerDefinition changed) => pack with { Simulation = pack.Simulation with { Triggers = [.. pack.Simulation.Triggers.Select(entry => entry == rule ? changed : entry)] } };
        var written = With(rule with { PerEnemyWithin = 25 });
        Assert.DoesNotContain(PackValidator.Validate(written).Diagnostics, entry => entry.Severity == "error");
        Assert.Equal(25, Assert.IsType<GamePack>(PackReader.Read(PackWriter.Write(written)).Pack).Simulation.Triggers.Single(IsCatalysis).PerEnemyWithin);
        foreach (var wrong in new[]
        {
            rule with { PerEnemyWithin = 25, On = "hit" },
            rule with { PerEnemyWithin = 25, WhileStatus = "", AnyStatusExcept = [] },
            rule with { PerEnemyWithin = 25, Within = 10 },
            rule with { PerEnemyWithin = 60 },
            rule with { PerEnemyWithin = -1 },
            rule with { PerEnemyWithin = double.NaN }
        })
        {
            Assert.False(wrong.PerEnemyWithinFits);
            Assert.Contains(PackValidator.Validate(With(wrong)).Diagnostics, entry => entry.Path.EndsWith(".perEnemyWithin", StringComparison.Ordinal));
        }
    }
}
