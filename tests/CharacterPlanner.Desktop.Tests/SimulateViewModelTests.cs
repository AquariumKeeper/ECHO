using System.Collections.Immutable;
using System.Globalization;
using CharacterPlanner.Desktop.ViewModels;
using CharacterPlanner.Application.Commands;
using CharacterPlanner.Application.Sessions;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Simulation;

namespace CharacterPlanner.Desktop.Tests;

/// <summary>Session-bound form defaults and validation.</summary>
public sealed class SimulateViewModelTests
{
    private static SimulateViewModel Create() => new(new PlannerSession(Division,
        PlannerState.Of(BuildSnapshot.Create(Division.Pack)), new OperationApplier(Division)), new QueueDispatcher());

    [Fact]
    public void TheSessionBoundFormKeepsDefaults()
    {
        using var simulate = Create();
        Assert.Equal(("60", "500", SimulateViewModel.NoSwaps, "1", ""), (simulate.FightLength, simulate.Fights, simulate.Swaps, simulate.SwapTime, simulate.Distance));
        Assert.Equal([SimulateViewModel.NoSwaps, SimulateViewModel.SwapWhenEmpty, SimulateViewModel.SwapAfterKill], simulate.SwapOptions);
        Assert.True(simulate.RandomFights);
        Assert.False(simulate.AverageFight);
        Assert.False(simulate.Incoming);
        Assert.Null(simulate.Problem);
        Assert.Equal(SimulateViewModel.Intro, simulate.Status);
        Assert.True(simulate.RunCommand.CanExecute(null));

        simulate.AverageFight = true;
        Assert.False(simulate.RandomFights);
        simulate.RandomFights = true;
        Assert.False(simulate.AverageFight);
    }

    private static SimulateViewModel Skilled(params string[] skills)
    {
        var build = BuildSnapshot.Create(Division.Pack).WithEquipment("primary_weapon", "primary_weapon_acr");
        foreach (var (skill, index) in skills.Select((skill, index) => (skill, index))) { build = build.WithActiveSkillSelection($"skill_slot_{index + 1}", skill); }
        return new(new PlannerSession(Division, PlannerState.Of(build), new OperationApplier(Division)), new QueueDispatcher()) { FightLength = "3", Fights = "1", IncludeSkills = true, Incoming = true };
    }

    /// <summary>A skill that sits fights out is never used, so its row doesn't stop the fight, however little of it is filled in.</summary>
    [Theory]
    [InlineData(SkillUseViewModel.AfterTime)]
    [InlineData(SkillUseViewModel.WhileEnemies)]
    [InlineData(SkillUseViewModel.WhileKey)]
    public void AnUnfinishedRowOfASkillSittingTheFightOutIsLeftOut(string when)
    {
        using var simulate = Skilled("skill_scanner_pulse");
        simulate.SkillUses[0].When = when;
        Assert.Null(simulate.Problem);
        Assert.Empty(simulate.Options().SkillUse);
        // Filled in, it goes with the fight, whose result says it was dropped.
        if (when != SkillUseViewModel.AfterTime) { return; }
        simulate.SkillUses[0].Value = "2";
        Assert.Equal(2, simulate.Options().SkillUse["skill_slot_1"].Seconds);
    }

    [Fact]
    public void AShieldHasNoUseToHold()
    {
        using var simulate = Skilled("skill_striker_shield");
        simulate.IncludeShield = true;
        simulate.SkillUses[0].When = SkillUseViewModel.AfterTime;
        simulate.SkillUses[0].Value = "2";
        Assert.Equal($"{simulate.SkillUses[0].Name} has no damaging skill to hold", simulate.Problem);
    }

    [Fact]
    public void ASkillIsntOfferedItsOwnBuffToWaitFor()
    {
        using var simulate = Skilled("skill_defender_drone", "skill_assault_turret");
        Assert.DoesNotContain(simulate.SkillUses[0].Keys, key => key.Id == "defender_drone_active");
        Assert.Contains(simulate.SkillUses[1].Keys, key => key.Id == "defender_drone_active");
    }

    [Theory]
    [InlineData("0", "500", "1", "", "Fight length must be a number of seconds from 1 to 600")]
    [InlineData("601", "500", "1", "", "Fight length must be a number of seconds from 1 to 600")]
    [InlineData("sixty", "500", "1", "", "Fight length must be a number of seconds from 1 to 600")]
    [InlineData("60", "0", "1", "", "Fights must be a whole number from 1 to 10,000")]
    [InlineData("60", "10001", "1", "", "Fights must be a whole number from 1 to 10,000")]
    [InlineData("60", "2.5", "1", "", "Fights must be a whole number from 1 to 10,000")]
    [InlineData("60", "500", "0", "", "Swap time must be a number of seconds above 0 and up to 10")]
    [InlineData("60", "500", "10.5", "", "Swap time must be a number of seconds above 0 and up to 10")]
    [InlineData("60", "500", "1", "0", "Target distance must be a number of meters above 0 and up to 100, or empty for none")]
    [InlineData("60", "500", "1", "101", "Target distance must be a number of meters above 0 and up to 100, or empty for none")]
    [InlineData(" 600 ", "10000", "10", "100", null)]
    [InlineData("0.5", "1", "0.1", " ", null)]
    public void ValuesAreCheckedAsGoCheckedThem(string length, string fights, string swap, string distance, string? expected) =>
        Assert.Equal(expected, SimulateViewModel.Validate(length, fights, swap, distance, CultureInfo.InvariantCulture));

    [Theory]
    [InlineData("-1", "100", "Trophy pickup delay must be a number of seconds from 0 to 60")]
    [InlineData("61", "100", "Trophy pickup delay must be a number of seconds from 0 to 60")]
    [InlineData("2", "101", "Trophies collected must be a percentage from 0 to 100")]
    [InlineData("2", "some", "Trophies collected must be a percentage from 0 to 100")]
    [InlineData("0", "0", null)]
    [InlineData("60", "100", null)]
    public void PickupAssumptionsAreChecked(string delay, string chance, string? expected) =>
        Assert.Equal(expected, SimulateViewModel.Validate("60", "500", "1", "", CultureInfo.InvariantCulture, delay, chance));

    [Theory]
    [InlineData("", null)]
    [InlineData("3", null)]
    [InlineData("10000", null)]
    [InlineData("10,000", null)]
    [InlineData("0", "Targets to clear must be a whole number from 1 to 10,000, or empty for none")]
    [InlineData("2.5", "Targets to clear must be a whole number from 1 to 10,000, or empty for none")]
    [InlineData("10001", "Targets to clear must be a whole number from 1 to 10,000, or empty for none")]
    public void TargetsToClearIsChecked(string targets, string? expected) =>
        Assert.Equal(expected, SimulateViewModel.Validate("60", "500", "1", "", CultureInfo.InvariantCulture, clearKills: targets));

    [Theory]
    [InlineData("", "", "", null)]
    [InlineData("2", "1", "25", null)]
    [InlineData("0.1", "60", "0", null)]
    [InlineData("60", "0.1", "100", null)]
    [InlineData("0.05", "1", "25", "Peek time must be a number of seconds from 0.1 to 60, or empty for none")]
    [InlineData("soon", "1", "25", "Peek time must be a number of seconds from 0.1 to 60, or empty for none")]
    [InlineData("2", "61", "25", "Cover time must be a number of seconds from 0.1 to 60, or empty for none")]
    [InlineData("2", "1", "101", "Hit chance while peeking must be a percentage from 0 to 100, or empty for none")]
    [InlineData("2", "1", "", null)]
    [InlineData("2", "", "25", "A cover cycle needs the peek time and the cover time")]
    [InlineData("", "1", "25", "A cover cycle needs the peek time and the cover time")]
    [InlineData("", "", "25", "The hit chance while peeking needs a cover cycle: set the peek time and the cover time")]
    public void CoverCycleSettingsAreChecked(string peek, string cover, string hit, string? expected) =>
        Assert.Equal(expected, SimulateViewModel.Validate("60", "500", "1", "", CultureInfo.InvariantCulture,
            peekSeconds: peek, coverSeconds: cover, peekHitPercent: hit));

    [Fact]
    public void LeavingCoverNeedsACycleAndNoHitChance()
    {
        Assert.Equal("Leaving cover to shoot needs a cover cycle: set the peek time (here, the time in the open) and the cover time",
            SimulateViewModel.Validate("60", "500", "1", "", CultureInfo.InvariantCulture, leaveCover: true));
        Assert.Null(SimulateViewModel.Validate("60", "500", "1", "", CultureInfo.InvariantCulture, peekSeconds: "2", coverSeconds: "1", incoming: true, leaveCover: true));
        // A hit chance set anyway is accepted; the engine notes it isn't used.
        Assert.Null(SimulateViewModel.Validate("60", "500", "1", "", CultureInfo.InvariantCulture, peekSeconds: "2", coverSeconds: "1", peekHitPercent: "25", incoming: true, leaveCover: true));
    }

    [Fact]
    public async Task LeavingCoverRunsTheOpenCycle()
    {
        // ADR 0049: the peek time is the time in the open, and the fight starts behind cover.
        var build = BuildSnapshot.Create(Division.Pack).WithEquipment("primary_weapon", "primary_weapon_acr");
        var state = PlannerState.Of(build) with { Assumptions = PlannerState.Of(build).Assumptions.Add("weapon_slot", "primary_weapon") };
        var dispatcher = new QueueDispatcher();
        using var simulate = new SimulateViewModel(new PlannerSession(Division, state, new OperationApplier(Division)), dispatcher);
        simulate.FightLength = "5";
        simulate.Fights = "2";
        simulate.PeekSeconds = "3";
        simulate.CoverSeconds = "1";
        simulate.LeaveCover = true;
        simulate.Incoming = true;
        Assert.Null(simulate.Problem);
        // Holding reloads needs the cycle too, whichever kind it is.
        simulate.HoldReload = true;
        simulate.LeaveCover = false;
        (simulate.PeekSeconds, simulate.CoverSeconds) = ("", "");
        Assert.Equal("Holding reloads until empty needs a cover cycle: set the peek time and the cover time", simulate.Problem);
        (simulate.PeekSeconds, simulate.CoverSeconds, simulate.LeaveCover) = ("3", "1", true);
        Assert.Null(simulate.Problem);
        // Like any cover cycle, it needs random driven fights.
        simulate.Incoming = false;
        simulate.DriveBuffs = false;
        simulate.AverageFight = true;
        Assert.Equal("A cover cycle requires random fights", simulate.Problem);
        simulate.RandomFights = true;
        simulate.DriveBuffs = true;
        simulate.Incoming = true;
        Assert.Null(simulate.Problem);
        simulate.RunCommand.Execute(null);
        await simulate.Running;
        dispatcher.RunPending();
        Assert.Contains(simulate.Result!.Limitations, note => note.StartsWith("Assumed cover cycle, leaving cover to shoot: 1 s behind cover, then 3 s in the open", StringComparison.Ordinal) &&
            note.Contains("a magazine is kept until it's empty before it reloads", StringComparison.Ordinal));
    }

    [Fact]
    public void TheHitChanceIsNeededOnlyWithIncomingFire() =>
        Assert.Equal("A cover cycle under incoming fire needs the hit chance while peeking", SimulateViewModel.Validate("60", "500", "1", "",
            CultureInfo.InvariantCulture, peekSeconds: "2", coverSeconds: "1", incoming: true));

    [Fact]
    public void CoverMessagesFollowTheFormsCulture() =>
        Assert.Equal("Peek time must be a number of seconds from 0,1 to 60, or empty for none",
            SimulateViewModel.Validate("60", "500", "1", "", CultureInfo.GetCultureInfo("de-DE"), peekSeconds: "0,05", coverSeconds: "1", peekHitPercent: "25"));

    [Fact]
    public void ACoverCycleIsCheckedLikeTheEngine()
    {
        // ADR 0009: talent triggers, as the engine does; an average fight names the cycle.
        using var simulate = Create();
        simulate.PeekSeconds = "2";
        Assert.Equal("A cover cycle needs the peek time and the cover time", simulate.Problem);
        simulate.CoverSeconds = "1";
        Assert.Null(simulate.Problem);
        // Turning incoming fire on asks for the hit chance, and turning it off again doesn't.
        simulate.Incoming = true;
        Assert.Equal("A cover cycle under incoming fire needs the hit chance while peeking", simulate.Problem);
        simulate.Incoming = false;
        Assert.Null(simulate.Problem);
        simulate.DriveBuffs = false;
        Assert.Equal("A cover cycle requires talent triggers", simulate.Problem);
        simulate.AverageFight = true;
        Assert.Equal("A cover cycle requires random fights", simulate.Problem);
        simulate.RandomFights = true;
        simulate.DriveBuffs = true;
        // Swaps combine with a cycle: only the ordinary swap checks speak (here, no second weapon is equipped).
        simulate.Swaps = SimulateViewModel.SwapWhenEmpty;
        Assert.Equal("Equip and choose another weapon for swaps", simulate.Problem);
        simulate.Swaps = SimulateViewModel.NoSwaps;
        Assert.Null(simulate.Problem);
    }

    [Fact]
    public async Task ACoverCycleRunPassesItsSettingsToTheEngine()
    {
        var build = BuildSnapshot.Create(Division.Pack).WithEquipment("primary_weapon", "primary_weapon_acr");
        var state = PlannerState.Of(build) with { Assumptions = PlannerState.Of(build).Assumptions.Add("weapon_slot", "primary_weapon") };
        var dispatcher = new QueueDispatcher();
        using var simulate = new SimulateViewModel(new PlannerSession(Division, state, new OperationApplier(Division)), dispatcher);
        simulate.FightLength = "5";
        simulate.Fights = "2";
        // Trailing no-break spaces, as pasted: the form trims them, so the run must too.
        simulate.PeekSeconds = "3\u00A0";
        simulate.CoverSeconds = "1\u00A0";
        simulate.PeekHitPercent = "12\u00A0";
        simulate.Distance = "20\u00A0";
        simulate.Incoming = true;
        simulate.RunCommand.Execute(null);
        await simulate.Running;
        dispatcher.RunPending();
        Assert.Contains(simulate.Result!.Limitations, note => note.StartsWith("Assumed cover cycle: 3 s peeking from cover, then 1 s behind it (20% of this fight)", StringComparison.Ordinal) &&
            note.Contains("enemies land 12% of their normal hit chance", StringComparison.Ordinal));
        // The form says which assumption the cycle chose, in the limitations shown beside the result.
        Assert.Contains("Set by the cover cycle, not chosen: In cover.", simulate.Limitations, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("", null)]
    [InlineData("2", null)]
    [InlineData("10", null)]
    [InlineData("1", "Enemies at once must be a whole number from 2 to 10, or empty for one at a time")]
    [InlineData("11", "Enemies at once must be a whole number from 2 to 10, or empty for one at a time")]
    [InlineData("2.5", "Enemies at once must be a whole number from 2 to 10, or empty for one at a time")]
    [InlineData("-3", "Enemies at once must be a whole number from 2 to 10, or empty for one at a time")]
    [InlineData("many", "Enemies at once must be a whole number from 2 to 10, or empty for one at a time")]
    public void EnemiesAtOnceIsChecked(string enemies, string? expected) =>
        Assert.Equal(expected, SimulateViewModel.Validate("60", "500", "1", "", CultureInfo.InvariantCulture, enemiesAtOnce: enemies));

    [Theory]
    [InlineData("", null)]
    [InlineData("0.1", null)]
    [InlineData("60", null)]
    [InlineData("0.05", "Time on each enemy must be a number of seconds from 0.1 to 60, or empty to shoot each until it dies")]
    [InlineData("61", "Time on each enemy must be a number of seconds from 0.1 to 60, or empty to shoot each until it dies")]
    [InlineData("Infinity", "Time on each enemy must be a number of seconds from 0.1 to 60, or empty to shoot each until it dies")]
    [InlineData("NaN", "Time on each enemy must be a number of seconds from 0.1 to 60, or empty to shoot each until it dies")]
    [InlineData("soon", "Time on each enemy must be a number of seconds from 0.1 to 60, or empty to shoot each until it dies")]
    public void TimeOnEachEnemyIsChecked(string focus, string? expected) =>
        Assert.Equal(expected, SimulateViewModel.Validate("60", "500", "1", "", CultureInfo.InvariantCulture, focusSeconds: focus));

    [Fact]
    public void TimeOnEachEnemyReadsTheUsersDecimals() =>
        Assert.Null(SimulateViewModel.Validate("60", "500", "1", "", CultureInfo.GetCultureInfo("de-DE"), focusSeconds: "2,5"));

    [Fact]
    public void TimeOnEachEnemyNeedsSeveralEnemies()
    {
        using var simulate = Create();
        simulate.FocusSeconds = "2";
        Assert.Equal("Time on each enemy needs several enemies at once", simulate.Problem);
        simulate.Incoming = true;
        simulate.EnemiesAtOnce = "3";
        Assert.Null(simulate.Problem);
    }

    [Fact]
    public async Task ARunTakesItsTimeOnEachEnemy()
    {
        var build = BuildSnapshot.Create(Division.Pack).WithEquipment("primary_weapon", "primary_weapon_acr");
        var state = PlannerState.Of(build) with { Assumptions = PlannerState.Of(build).Assumptions.Add("weapon_slot", "primary_weapon").Add("enemy_target", "1") };
        var dispatcher = new QueueDispatcher();
        using var simulate = new SimulateViewModel(new PlannerSession(Division, state, new OperationApplier(Division)), dispatcher);
        simulate.FightLength = "5";
        simulate.Fights = "2";
        simulate.Incoming = true;
        simulate.EnemiesAtOnce = "3";
        simulate.FocusSeconds = " 2\u00A0";
        Assert.Null(simulate.Problem);
        simulate.RunCommand.Execute(null);
        await simulate.Running;
        dispatcher.RunPending();
        Assert.Contains(simulate.Result!.Limitations, note => note.StartsWith("Assumed shooting pattern: 2 s on an enemy", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("", null)]
    [InlineData("0.5", null)]
    [InlineData("50", null)]
    [InlineData("0.4", "Enemy spacing must be a number of meters from 0.5 to 50, or empty for none")]
    [InlineData("51", "Enemy spacing must be a number of meters from 0.5 to 50, or empty for none")]
    [InlineData("NaN", "Enemy spacing must be a number of meters from 0.5 to 50, or empty for none")]
    [InlineData("close", "Enemy spacing must be a number of meters from 0.5 to 50, or empty for none")]
    public void EnemySpacingIsChecked(string spacing, string? expected) =>
        Assert.Equal(expected, SimulateViewModel.Validate("60", "500", "1", "", CultureInfo.InvariantCulture, enemySpacing: spacing));

    [Fact]
    public void EnemySpacingReadsTheUsersDecimals() =>
        Assert.Null(SimulateViewModel.Validate("60", "500", "1", "", CultureInfo.GetCultureInfo("de-DE"), enemySpacing: "2,5"));

    [Fact]
    public void EnemySpacingNeedsSeveralEnemies()
    {
        using var simulate = Create();
        simulate.EnemySpacing = "3";
        Assert.Equal("Enemy spacing needs several enemies at once", simulate.Problem);
        simulate.Incoming = true;
        simulate.EnemiesAtOnce = "3";
        Assert.Null(simulate.Problem);
    }

    [Fact]
    public async Task ARunPlacesItsEnemiesAtTheSpacing()
    {
        var build = BuildSnapshot.Create(Division.Pack).WithEquipment("primary_weapon", "primary_weapon_acr");
        var state = PlannerState.Of(build) with { Assumptions = PlannerState.Of(build).Assumptions.Add("weapon_slot", "primary_weapon").Add("enemy_target", "1") };
        var dispatcher = new QueueDispatcher();
        using var simulate = new SimulateViewModel(new PlannerSession(Division, state, new OperationApplier(Division)), dispatcher);
        simulate.FightLength = "5";
        simulate.Fights = "2";
        simulate.Incoming = true;
        simulate.EnemiesAtOnce = "3";
        simulate.EnemySpacing = " 4\u00A0";
        Assert.Null(simulate.Problem);
        simulate.RunCommand.Execute(null);
        await simulate.Running;
        dispatcher.RunPending();
        Assert.Contains(simulate.Result!.Limitations, note => note.StartsWith("Assumed enemy spacing: 4 m", StringComparison.Ordinal));
    }

    // ADR 0014: an ACR with Ignited, whose rule drives target_burning, and an Explosive Seeker Mine in the first skill slot.
    private static SimulateViewModel SkillUseForm(QueueDispatcher dispatcher)
    {
        var build = BuildSnapshot.Create(Division.Pack).WithEquipment("primary_weapon", "primary_weapon_acr")
            .WithTalentSelection("primary_weapon", "talent", "weapon_talent_ignited").WithActiveSkillSelection("skill_slot_1", "skill_explosive_seeker_mine");
        var state = PlannerState.Of(build) with { Assumptions = PlannerState.Of(build).Assumptions.Add("weapon_slot", "primary_weapon").Add("enemy_target", "1") };
        return new SimulateViewModel(new PlannerSession(Division, state, new OperationApplier(Division)), dispatcher);
    }

    [Fact]
    public void ASkillUseRowOnASkillThatStepsAsideIsDropped()
    {
        // ADR 0022: the engine drops a use condition on a slot whose skill steps aside, so the form doesn't refuse it.
        var rules = Division.Pack with
        {
            Simulation = Division.Pack.Simulation with { SkillsAside = [new() { Skill = "skill_striker_drone", Why = "it waits on a rate" }] }
        };
        var pack = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(rules).Compiled);
        var build = BuildSnapshot.Create(rules).WithEquipment("primary_weapon", "primary_weapon_acr").WithActiveSkillSelection("skill_slot_1", "skill_striker_drone");
        var state = PlannerState.Of(build) with { Assumptions = PlannerState.Of(build).Assumptions.Add("weapon_slot", "primary_weapon").Add("enemy_target", "1") };
        using var simulate = new SimulateViewModel(new PlannerSession(pack, state, new OperationApplier(pack)), new QueueDispatcher());
        simulate.IncludeSkills = true;
        simulate.Incoming = true;
        var row = simulate.SkillUses.Single(use => use.Slot == "skill_slot_1");
        row.When = SkillUseViewModel.AfterTime;
        row.Value = "1";
        Assert.Null(simulate.Problem);
    }

    [Fact]
    public void ASkillUseRowOnAGatedSkillIsDroppedWhileItsSettingIsOff()
    {
        // ADR 0027: a skill whose gate the settings don't hold steps aside, so the form drops its row as the engine does.
        var rules = Division.Pack with
        {
            Selectors = [.. Division.Pack.Selectors, new() { ID = "target_has_weakpoint", Name = "Target has a weakpoint", Values = ["true"], Section = "Enemy target" }],
            Simulation = Division.Pack.Simulation with
            {
                Skills = [.. Division.Pack.Simulation.Skills.Select(rule => rule.Skill != "skill_explosive_sticky_bomb" ? rule :
                    rule with { RequiresContext = ImmutableDictionary<string, string>.Empty.Add("target_has_weakpoint", "true") })]
            }
        };
        var build = BuildSnapshot.Create(rules).WithEquipment("primary_weapon", "primary_weapon_acr").WithActiveSkillSelection("skill_slot_1", "skill_explosive_sticky_bomb");
        var state = PlannerState.Of(build) with { Assumptions = PlannerState.Of(build).Assumptions.Add("weapon_slot", "primary_weapon").Add("enemy_target", "1") };
        string? Problem(GamePack fighting, PlannerState at)
        {
            var pack = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(fighting).Compiled);
            using var simulate = new SimulateViewModel(new PlannerSession(pack, at, new OperationApplier(pack)), new QueueDispatcher());
            simulate.IncludeSkills = true;
            simulate.Incoming = true;
            var row = simulate.SkillUses.Single(use => use.Slot == "skill_slot_1");
            // Waiting for enemies needs several at once, which this fight doesn't have, so the row is refused wherever the skill fights.
            row.When = SkillUseViewModel.WhileEnemies;
            row.Value = "3";
            return simulate.Problem;
        }
        Assert.Null(Problem(rules, state));
        Assert.NotNull(Problem(rules, state with { Assumptions = state.Assumptions.Add("target_has_weakpoint", "true") }));
        Assert.NotNull(Problem(Division.Pack, state));
        // A selector's default holds when it's unset, as in the engine.
        Assert.NotNull(Problem(rules with { Selectors = [.. rules.Selectors.Select(selector => selector.ID != "target_has_weakpoint" ? selector : selector with { Default = "true" })] }, state));
    }

    [Fact]
    public void ASkillUseRowOnASelfReviveIsDroppedWithoutEnemyFire()
    {
        // ADR 0037, on the committed rows: with no enemy fire nothing downs the player, so a skill reviving its user steps aside, and the
        // engine drops its row.
        var build = BuildSnapshot.Create(Division.Pack).WithEquipment("primary_weapon", "primary_weapon_acr").WithActiveSkillSelection("skill_slot_1", "skill_reviver_hive");
        var state = PlannerState.Of(build) with { Assumptions = PlannerState.Of(build).Assumptions.Add("weapon_slot", "primary_weapon").Add("enemy_target", "1") };
        string? Problem(bool incoming)
        {
            using var simulate = new SimulateViewModel(new PlannerSession(Division, state, new OperationApplier(Division)), new QueueDispatcher());
            simulate.IncludeSkills = true;
            simulate.Incoming = incoming;
            simulate.DriveBuffs = incoming;
            var row = simulate.SkillUses.Single(use => use.Slot == "skill_slot_1");
            row.When = SkillUseViewModel.AfterTime;
            row.Value = "601";
            return simulate.Problem;
        }
        Assert.Null(Problem(incoming: false));
        Assert.NotNull(Problem(incoming: true));
    }

    [Fact]
    public void AMarksKeyIsOfferedWithTalentTriggersOn()
    {
        // ADR 0036, on the committed rows: the Achilles Pulse's mark sets a key in a driven fight, so another skill may wait for it.
        IEnumerable<string> Keys(string skill, bool drive)
        {
            var build = BuildSnapshot.Create(Division.Pack).WithEquipment("primary_weapon", "primary_weapon_acr").WithActiveSkillSelection("skill_slot_1", "skill_explosive_sticky_bomb")
                .WithActiveSkillSelection("skill_slot_2", skill);
            var state = PlannerState.Of(build) with { Assumptions = PlannerState.Of(build).Assumptions.Add("weapon_slot", "primary_weapon").Add("enemy_target", "1") };
            using var simulate = new SimulateViewModel(new PlannerSession(Division, state, new OperationApplier(Division)), new QueueDispatcher());
            simulate.IncludeSkills = true;
            simulate.Incoming = true;
            simulate.DriveBuffs = drive;
            return [.. simulate.SkillUses.Single(use => use.Slot == "skill_slot_1").Keys.Select(choice => $"{choice.Id}: {choice.Name}")];
        }
        Assert.Equal(["target_pulsed: Achilles Pulse: target_pulsed"], Keys("skill_achilles_pulse", drive: true));
        Assert.Empty(Keys("skill_achilles_pulse", drive: false));
        Assert.DoesNotContain(Keys("skill_jammer_pulse", drive: true), key => key.StartsWith("target_pulsed", StringComparison.Ordinal));
    }

    [Fact]
    public void SkillUseRowsAreCheckedAsTheEngineChecksThem()
    {
        using var simulate = SkillUseForm(new QueueDispatcher());
        var first = simulate.SkillUses[0];
        var second = simulate.SkillUses[1];
        // The talent rules offered are the build's own.
        Assert.Equal(["target_burning"], first.Keys.Select(choice => choice.Id));
        first.When = SkillUseViewModel.AfterTime;
        // With skills left out the rows are hidden and play no part.
        Assert.Null(simulate.Problem);
        simulate.IncludeSkills = true;
        simulate.Incoming = true;
        Assert.Equal($"{first.Name}'s time must be a number of seconds above 0 up to 600", simulate.Problem);
        first.Value = "601";
        Assert.Equal($"{first.Name}'s time must be a number of seconds above 0 up to 600", simulate.Problem);
        first.Value = "2.5";
        Assert.Null(simulate.Problem);
        // The second slot has no skill to hold.
        second.When = SkillUseViewModel.AfterTime;
        second.Value = "1";
        Assert.Equal($"{second.Name} has no damaging skill to hold", simulate.Problem);
        second.When = SkillUseViewModel.WhenReady;
        Assert.Null(simulate.Problem);
        // Enemies need Enemies at once, and no more than it. The count is kept apart from the time.
        first.When = SkillUseViewModel.WhileEnemies;
        Assert.Equal("", first.Value);
        first.Value = "3";
        Assert.Equal($"{first.Name} waiting for enemies needs Enemies at once", simulate.Problem);
        simulate.EnemiesAtOnce = "2";
        Assert.Equal($"{first.Name} can't wait for more enemies than Enemies at once", simulate.Problem);
        simulate.EnemiesAtOnce = "3";
        Assert.Null(simulate.Problem);
        first.When = SkillUseViewModel.AfterTime;
        Assert.Equal("2.5", first.Value);
        // A talent rule needs talent triggers.
        first.When = SkillUseViewModel.WhileKey;
        Assert.Equal("target_burning", first.Key.Id);
        Assert.Null(simulate.Problem);
        simulate.EnemiesAtOnce = "";
        simulate.DriveBuffs = false;
        Assert.Equal($"{first.Name} waiting for a talent rule needs talent triggers", simulate.Problem);
    }

    /// <summary>A skill or talent chosen on the Build tab answers the form's problem at once, with nothing on the form touched.</summary>
    [Fact]
    public void ASkillOrTalentChosenLaterClearsTheFormsProblem()
    {
        var dispatcher = new QueueDispatcher();
        var session = new PlannerSession(Division, PlannerState.Of(BuildSnapshot.Create(Division.Pack).WithEquipment("primary_weapon", "primary_weapon_acr")), new OperationApplier(Division));
        using var simulate = new SimulateViewModel(session, dispatcher) { IncludeSkills = true, Incoming = true };
        var first = simulate.SkillUses[0];
        void Edit(BuildOperation operation)
        {
            Assert.True(session.Apply([operation], session.Snapshot.Revision, EditOrigin.Desktop).Succeeded);
            dispatcher.RunPending();
        }
        Edit(new ContextOperation("weapon_slot", Text: "primary_weapon"));
        first.When = SkillUseViewModel.AfterTime;
        first.Value = "2";
        Assert.Equal($"{first.Name} has no damaging skill to hold", simulate.Problem);
        Edit(new ActiveSkillOperation("skill_slot_1", "skill_explosive_seeker_mine"));
        Assert.Null(simulate.Problem);
        Assert.True(simulate.RunCommand.CanExecute(null));

        first.When = SkillUseViewModel.WhileKey;
        Assert.Equal($"Choose the talent rule {first.Name} waits for", simulate.Problem);
        Edit(new TalentOperation("primary_weapon", "talent", "weapon_talent_ignited"));
        Assert.Equal("target_burning", first.Key.Id);
        Assert.Null(simulate.Problem);
        Edit(ActiveSkillOperation.Cleared("skill_slot_1"));
        Assert.Equal($"{first.Name} has no damaging skill to hold", simulate.Problem);
    }

    [Fact]
    public void ATalentRuleThatLeavesTheBuildIsNotSwappedForAnother()
    {
        // The rule chosen goes when its talent does: the row clears and asks again, rather than waiting on whatever is left.
        var dispatcher = new QueueDispatcher();
        var build = BuildSnapshot.Create(Division.Pack).WithEquipment("primary_weapon", "primary_weapon_acr")
            .WithTalentSelection("primary_weapon", "talent", "weapon_talent_ignited").WithActiveSkillSelection("skill_slot_1", "skill_explosive_seeker_mine");
        var state = PlannerState.Of(build) with { Assumptions = PlannerState.Of(build).Assumptions.Add("weapon_slot", "primary_weapon").Add("enemy_target", "1") };
        var session = new PlannerSession(Division, state, new OperationApplier(Division));
        using var simulate = new SimulateViewModel(session, dispatcher);
        simulate.IncludeSkills = true;
        simulate.Incoming = true;
        var first = simulate.SkillUses[0];
        first.When = SkillUseViewModel.WhileKey;
        Assert.Equal("target_burning", first.Key.Id);
        Assert.True(session.Apply([TalentOperation.Cleared("primary_weapon", "talent")], session.Snapshot.Revision, EditOrigin.Desktop).Succeeded);
        dispatcher.RunPending();
        simulate.FightLength = "61";
        Assert.Equal(Choice.None, first.Key);
        Assert.Equal($"Choose the talent rule {first.Name} waits for", simulate.Problem);
    }

    [Fact]
    public async Task ARunHoldsASkillAsItsRowSays()
    {
        var dispatcher = new QueueDispatcher();
        using var simulate = SkillUseForm(dispatcher);
        simulate.FightLength = "10";
        simulate.Fights = "2";
        simulate.Incoming = true;
        simulate.IncludeSkills = true;
        simulate.SkillUses[0].When = SkillUseViewModel.AfterTime;
        simulate.SkillUses[0].Value = "3";
        Assert.Null(simulate.Problem);
        simulate.RunCommand.Execute(null);
        await simulate.Running;
        dispatcher.RunPending();
        Assert.Contains(simulate.Result!.Limitations, note => note.StartsWith("Assumed skill use: skill_slot_1 after 3 s", StringComparison.Ordinal));
        Assert.Equal(3, simulate.Result.SkillUses["skill_slot_1"].HeldSeconds, 9);
        // The summary names the slot and shows its uses and held time.
        var use = simulate.Result.SkillUses["skill_slot_1"];
        Assert.Contains($"{simulate.SkillUses[0].Name} uses/fight: {use.Uses:N2} · Held while ready: {3d:N1} s/fight", simulate.ResultText, StringComparison.Ordinal);
        Assert.DoesNotContain("\n" + simulate.SkillUses[1].Name + " uses/fight", simulate.ResultText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("", "", null)]
    [InlineData("1", "50", null)]
    [InlineData("10", "100", null)]
    [InlineData("3", "1", null)]
    [InlineData("3", "", "Armor kits need the number of kits and the armor percentage")]
    [InlineData("", "50", "Armor kits need the number of kits and the armor percentage")]
    [InlineData("0", "50", "Armor kits must be a whole number from 1 to 10, or empty for none")]
    [InlineData("11", "50", "Armor kits must be a whole number from 1 to 10, or empty for none")]
    [InlineData("2.5", "50", "Armor kits must be a whole number from 1 to 10, or empty for none")]
    [InlineData("3", "0.5", "Use a kit below must be a percentage from 1 to 100, or empty for none")]
    [InlineData("3", "101", "Use a kit below must be a percentage from 1 to 100, or empty for none")]
    [InlineData("3", "NaN", "Use a kit below must be a percentage from 1 to 100, or empty for none")]
    [InlineData("3", "half", "Use a kit below must be a percentage from 1 to 100, or empty for none")]
    public void ArmorKitsAreChecked(string kits, string percent, string? expected) =>
        Assert.Equal(expected, SimulateViewModel.Validate("60", "500", "1", "", CultureInfo.InvariantCulture, armorKits: kits, armorKitAtPercent: percent));

    [Fact]
    public void ArmorKitsAreCheckedLikeTheEngine()
    {
        using var simulate = Create();
        simulate.ArmorKits = "3";
        simulate.ArmorKitAtPercent = "50";
        Assert.Equal("Armor kits require incoming fire", simulate.Problem);
        simulate.Incoming = true;
        Assert.Null(simulate.Problem);
        simulate.DriveBuffs = false;
        Assert.Equal("Armor kits require talent triggers", simulate.Problem);
        simulate.AverageFight = true;
        Assert.Equal("Armor kits require random fights", simulate.Problem);
    }

    [Fact]
    public async Task ARunTakesItsArmorKitsAndReportsThem()
    {
        var build = BuildSnapshot.Create(Division.Pack).WithEquipment("primary_weapon", "primary_weapon_acr").WithEquipment("chest", "chest_badger_tuff_chest")
            .WithEquipment("mask", "mask_badger_tuff_mask").WithEquipment("gloves", "gloves_badger_tuff_gloves")
            .WithEquipment("holster", "holster_badger_tuff_holster").WithEquipment("knees", "knees_badger_tuff_kneepads");
        var state = PlannerState.Of(build) with { Assumptions = PlannerState.Of(build).Assumptions.Add("weapon_slot", "primary_weapon").Add("enemy_target", "1").Add("enemy_difficulty", "1") };
        var dispatcher = new QueueDispatcher();
        using var simulate = new SimulateViewModel(new PlannerSession(Division, state, new OperationApplier(Division)), dispatcher);
        simulate.FightLength = "120";
        simulate.Fights = "5";
        simulate.Incoming = true;
        // Both are read trimmed, as the check reads them.
        simulate.ArmorKits = " 3\u00A0";
        simulate.ArmorKitAtPercent = "50\u00A0";
        Assert.Null(simulate.Problem);
        simulate.RunCommand.Execute(null);
        await simulate.Running;
        dispatcher.RunPending();
        Assert.Contains(simulate.Result!.Limitations, note => note.Contains("Assumed armor kits: 3 carried, each used if armor is below 50%", StringComparison.Ordinal));
        Assert.True(simulate.Result.Incoming!.ArmorKitsUsed > 0);
        Assert.Contains("Armor kits/fight:", SimulationPresentation.Summary(simulate.Result), StringComparison.Ordinal);
        // The same kits, used as instant ones; without a number of kits the form says what's missing.
        simulate.InstantKits = true;
        Assert.Null(simulate.Problem);
        simulate.RunCommand.Execute(null);
        await simulate.Running;
        dispatcher.RunPending();
        Assert.Contains(simulate.Result!.Limitations, note => note.StartsWith("Assumed instant armor kits: 3 carried", StringComparison.Ordinal));
        simulate.ArmorKits = simulate.ArmorKitAtPercent = "";
        Assert.Equal("Instant kits need the number of armor kits and the armor percentage", simulate.Problem);
    }

    // ADR 0077: the committed pack with one test grenade in place of its own, for 100,000 a burst.
    private static CompiledPackExpressions GrenadePack()
    {
        var rules = Division.Pack with
        {
            Stats = [.. Division.Pack.Stats, new StatDefinition { ID = "test_grenade", Name = "Test Grenade", Formula = "100000" }],
            Simulation = Division.Pack.Simulation with
            {
                Grenades = [new() { Id = "test_concussion", Name = "Test Grenade", Damage = "test_grenade", Within = 3, Full = 1, Edge = 0.6, Fuse = 2, Throw = 0.75, Ready = 1.9, Capacity = 3 }],
                GrenadeFireworks = []
            }
        };
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(rules).Compiled);
    }

    [Fact]
    public void TheGrenadePickerShowsThePacksGrenadesAndChecksTheThrow()
    {
        // The committed pack has seven grenades (r276.candidate.1), and none is chosen; a pack with none hides the picker.
        using (var plain = Create())
        {
            Assert.True(plain.HasGrenades);
            Assert.Equal(["", "grenade_concussion", "grenade_fragmentation", "grenade_cluster", "grenade_riot_foam", "grenade_flashbang", "grenade_incendiary", "grenade_emp"], plain.GrenadeChoices.Select(choice => choice.Id));
            Assert.False(plain.ThrowsGrenade);
        }
        var bare = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(Division.Pack with
        { Simulation = Division.Pack.Simulation with { Grenades = [], GrenadeFireworks = [] } }).Compiled);
        using (var none = new SimulateViewModel(new PlannerSession(bare, PlannerState.Of(BuildSnapshot.Create(bare.Pack)), new OperationApplier(bare)), new QueueDispatcher()))
        { Assert.False(none.HasGrenades); }
        var pack = GrenadePack();
        using var simulate = new SimulateViewModel(new PlannerSession(pack, PlannerState.Of(BuildSnapshot.Create(pack.Pack)), new OperationApplier(pack)), new QueueDispatcher());
        Assert.True(simulate.HasGrenades);
        Assert.Equal(["", "test_concussion"], simulate.GrenadeChoices.Select(choice => choice.Id));
        Assert.False(simulate.ThrowsGrenade);
        // A throw can't wait for a talent rule yet.
        Assert.DoesNotContain(SkillUseViewModel.WhileKey, simulate.GrenadeUse.WhenChoices);
        simulate.Grenade = simulate.GrenadeChoices[1];
        Assert.True(simulate.ThrowsGrenade);
        Assert.Null(simulate.Problem);
        simulate.GrenadeUse.When = SkillUseViewModel.AfterTime;
        Assert.Equal("The grenade's time must be a number of seconds above 0 up to 600", simulate.Problem);
        simulate.GrenadeUse.Value = "5";
        Assert.Null(simulate.Problem);
        simulate.GrenadeUse.When = SkillUseViewModel.WhileEnemies;
        simulate.GrenadeUse.Value = "2";
        Assert.Equal("The grenade waiting for enemies needs Enemies at once", simulate.Problem);
        simulate.GrenadeUse.When = SkillUseViewModel.WhenReady;
        simulate.DriveBuffs = false;
        Assert.Equal("Grenades require talent triggers", simulate.Problem);
        simulate.DriveBuffs = true;
        simulate.Incoming = true;
        simulate.IncludeShield = true;
        Assert.Equal("Grenades aren't thrown with a ballistic shield out", simulate.Problem);
        // Back to none, nothing's asked of the throw.
        simulate.IncludeShield = false;
        simulate.GrenadeUse.When = SkillUseViewModel.AfterTime;
        simulate.GrenadeUse.Value = "";
        simulate.Grenade = Choice.None;
        Assert.Null(simulate.Problem);
    }

    [Fact]
    public async Task ARunThrowsTheChosenGrenadeAndReportsIt()
    {
        var pack = GrenadePack();
        var build = BuildSnapshot.Create(pack.Pack).WithEquipment("primary_weapon", "primary_weapon_acr");
        var state = PlannerState.Of(build) with { Assumptions = PlannerState.Of(build).Assumptions.Add("weapon_slot", "primary_weapon").Add("enemy_target", "6") };
        var dispatcher = new QueueDispatcher();
        using var simulate = new SimulateViewModel(new PlannerSession(pack, state, new OperationApplier(pack)), dispatcher);
        simulate.FightLength = "20";
        simulate.Fights = "2";
        simulate.Grenade = simulate.GrenadeChoices[1];
        Assert.Null(simulate.Problem);
        simulate.RunCommand.Execute(null);
        await simulate.Running;
        dispatcher.RunPending();
        Assert.Equal(3, simulate.Result!.GrenadeThrows);
        Assert.Contains("Grenade DPS:", SimulationPresentation.Summary(simulate.Result), StringComparison.Ordinal);
        Assert.Contains(simulate.Result.Limitations, note => note.StartsWith("Test Grenade: 3 carried", StringComparison.Ordinal));
    }

    // Survivalist's kit fights since R294; a pack that says the specialization replaces it still has the run refused, and the tab says so.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ABuildThatReplacesTheKitIsRefusedWhenItRuns(bool replaced)
    {
        var simulation = Division.Pack.Simulation;
        var pack = !replaced ? Division : Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(Division.Pack with
        { Simulation = simulation with { ArmorKit = simulation.ArmorKit! with { ReplacedBySpecializations = ["survivalist"], OverTime = [] } } }).Compiled);
        var build = BuildSnapshot.Create(pack.Pack).WithEquipment("primary_weapon", "primary_weapon_acr").WithSpecialization("survivalist");
        var state = PlannerState.Of(build) with { Assumptions = PlannerState.Of(build).Assumptions.Add("weapon_slot", "primary_weapon").Add("enemy_target", "1") };
        var dispatcher = new QueueDispatcher();
        using var simulate = new SimulateViewModel(new PlannerSession(pack, state, new OperationApplier(pack)), dispatcher);
        simulate.FightLength = "5";
        simulate.Fights = "2";
        simulate.Incoming = true;
        simulate.ArmorKits = "3";
        simulate.ArmorKitAtPercent = "50";
        simulate.RunCommand.Execute(null);
        await simulate.Running;
        dispatcher.RunPending();
        Assert.Equal(replaced, simulate.Result is null);
        if (!replaced) { return; }
        Assert.Contains("This build replaces the armor kit", simulate.Status, StringComparison.Ordinal);
    }

    [Fact]
    public void SeveralEnemiesAreCheckedLikeTheEngine()
    {
        // ADR 0008: incoming fire and talent triggers; an average fight names the option.
        using var simulate = Create();
        simulate.EnemiesAtOnce = "3";
        Assert.Equal("Several enemies at once require incoming fire", simulate.Problem);
        simulate.Incoming = true;
        Assert.Null(simulate.Problem);
        simulate.DriveBuffs = false;
        Assert.Equal("Several enemies at once require talent triggers", simulate.Problem);
        simulate.AverageFight = true;
        Assert.Equal("Several enemies at once require random fights", simulate.Problem);
    }

    [Fact]
    public void AShrinkingGroupIsCheckedLikeTheEngine()
    {
        using var simulate = Create();
        simulate.Incoming = true;
        simulate.EnemiesShrink = true;
        Assert.Equal("A shrinking group needs several enemies at once", simulate.Problem);
        simulate.EnemiesAtOnce = "3";
        Assert.Equal("A shrinking group needs a number of targets to clear: how many enemies there are in all", simulate.Problem);
        simulate.ClearKills = "2";
        Assert.Equal("A shrinking group needs at least as many targets to clear as enemies at once", simulate.Problem);
        simulate.ClearKills = "3";
        Assert.Null(simulate.Problem);
        simulate.EnemiesShrink = false;
        simulate.ClearKills = "2";
        Assert.Null(simulate.Problem);
    }

    [Fact]
    public async Task AShrinkingRunPassesItsSettingsToTheEngine()
    {
        var build = BuildSnapshot.Create(Division.Pack).WithEquipment("primary_weapon", "primary_weapon_acr");
        var state = PlannerState.Of(build) with { Assumptions = PlannerState.Of(build).Assumptions.Add("weapon_slot", "primary_weapon") };
        var dispatcher = new QueueDispatcher();
        using var simulate = new SimulateViewModel(new PlannerSession(Division, state, new OperationApplier(Division)), dispatcher);
        simulate.FightLength = "5";
        simulate.Fights = "2";
        simulate.Incoming = true;
        simulate.EnemiesAtOnce = "3";
        simulate.ClearKills = "4";
        simulate.EnemiesShrink = true;
        simulate.RunCommand.Execute(null);
        await simulate.Running;
        dispatcher.RunPending();
        Assert.Contains(simulate.Result!.Limitations, note => note.Contains("There are 4 in all", StringComparison.Ordinal));
    }

    [Fact]
    public void EnemiesAttackingConflictsAndClearsWithoutARun()
    {
        // The form says so before a run, and follows the assumption as it changes, so a fixed conflict doesn't leave Run disabled.
        var dispatcher = new QueueDispatcher();
        var session = new PlannerSession(Division, PlannerState.Of(BuildSnapshot.Create(Division.Pack)), new OperationApplier(Division));
        using var simulate = new SimulateViewModel(session, dispatcher);
        simulate.EnemiesAtOnce = "3";
        simulate.Incoming = true;
        Assert.Null(simulate.Problem);
        Assert.True(session.Apply([new ContextOperation(DummyFightOptions.AttackersInput, Value: 2)], session.Snapshot.Revision, EditOrigin.Desktop).Succeeded);
        dispatcher.RunPending();
        Assert.Equal("Several enemies at once replace Enemies Attacking; set that to 1", simulate.Problem);
        Assert.False(simulate.RunCommand.CanExecute(null));
        Assert.True(session.Apply([new ContextOperation(DummyFightOptions.AttackersInput, Value: 1)], session.Snapshot.Revision, EditOrigin.Desktop).Succeeded);
        dispatcher.RunPending();
        Assert.Null(simulate.Problem);
    }

    [Fact]
    public void EnemiesAttackingLeavesTheFormAloneWithoutSeveralEnemies()
    {
        // With the field blank the assumption doesn't matter here, so a change to it doesn't reset the form's status.
        var dispatcher = new QueueDispatcher();
        var session = new PlannerSession(Division, PlannerState.Of(BuildSnapshot.Create(Division.Pack)), new OperationApplier(Division));
        using var simulate = new SimulateViewModel(session, dispatcher);
        var changes = 0;
        simulate.PropertyChanged += (_, change) => changes += change.PropertyName == nameof(SimulateViewModel.Status) ? 1 : 0;
        Assert.True(session.Apply([new ContextOperation(DummyFightOptions.AttackersInput, Value: 2)], session.Snapshot.Revision, EditOrigin.Desktop).Succeeded);
        dispatcher.RunPending();
        Assert.Equal(0, changes);
    }

    [Fact]
    public async Task ASeveralEnemiesRunPassesItsSizeToTheEngine()
    {
        var build = BuildSnapshot.Create(Division.Pack).WithEquipment("primary_weapon", "primary_weapon_acr");
        var state = PlannerState.Of(build) with { Assumptions = PlannerState.Of(build).Assumptions.Add("weapon_slot", "primary_weapon") };
        var dispatcher = new QueueDispatcher();
        using var simulate = new SimulateViewModel(new PlannerSession(Division, state, new OperationApplier(Division)), dispatcher);
        simulate.FightLength = "5";
        simulate.Fights = "2";
        simulate.Incoming = true;
        // A trailing no-break space, as pasted: the form trims it, so the run must too.
        simulate.EnemiesAtOnce = "3\u00A0";
        simulate.RunCommand.Execute(null);
        await simulate.Running;
        dispatcher.RunPending();
        Assert.Contains(simulate.Result!.Limitations, note => note.StartsWith("3 enemies fire at once", StringComparison.Ordinal));
    }

    [Fact]
    public void MixedTargetsOfferThePacksProfilesAndAreChecked()
    {
        // P10: the pack's enemy target profiles, without "no target"; the sequence needs talent triggers, no swaps and no
        // damaging skills, as the engine does.
        using var simulate = Create();
        Assert.True(simulate.HasTargetProfiles);
        Assert.Equal(Enumerable.Range(1, 20).Select(value => value.ToString(CultureInfo.InvariantCulture)), simulate.TargetProfiles.Select(choice => choice.Id));
        Assert.StartsWith("No mixed targets", simulate.TargetSequenceText, StringComparison.Ordinal);
        Assert.False(simulate.ClearTargetsCommand.CanExecute(null));
        Assert.False(simulate.RemoveLastTargetCommand.CanExecute(null));
        simulate.SequenceProfile = simulate.TargetProfiles.Single(choice => choice.Id == "2");
        simulate.AddTargetCommand.Execute(null);
        Assert.StartsWith("1 target, repeating: Normal", simulate.TargetSequenceText, StringComparison.Ordinal);
        simulate.SequenceProfile = simulate.TargetProfiles.Single(choice => choice.Id == "5");
        simulate.AddTargetCommand.Execute(null);
        Assert.Equal(["2", "5"], simulate.TargetSequence.Select(choice => choice.Id));
        Assert.StartsWith("2 targets, then repeating: Normal", simulate.TargetSequenceText, StringComparison.Ordinal);
        Assert.Contains("; Elite", simulate.TargetSequenceText, StringComparison.Ordinal);
        Assert.Null(simulate.Problem);
        // Mixed targets now combine with damaging skills (the engine refuses only skills whose damage follows the target).
        simulate.Incoming = true;
        simulate.IncludeSkills = true;
        Assert.Null(simulate.Problem);
        // And with swaps: only the ordinary swap checks speak (here, no second weapon is equipped).
        simulate.Swaps = SimulateViewModel.SwapWhenEmpty;
        Assert.Equal("Equip and choose another weapon for swaps", simulate.Problem);
        simulate.Swaps = SimulateViewModel.NoSwaps;
        simulate.IncludeSkills = false;
        simulate.Incoming = false;
        simulate.DriveBuffs = false;
        Assert.Equal("Mixed targets require talent triggers", simulate.Problem);
        // An average fight with a sequence names the sequence, rather than asking for triggers to be turned off.
        simulate.AverageFight = true;
        Assert.Equal("Mixed targets require random fights", simulate.Problem);
        simulate.RandomFights = true;
        simulate.DriveBuffs = true;
        simulate.RemoveLastTargetCommand.Execute(null);
        Assert.Equal(["2"], simulate.TargetSequence.Select(choice => choice.Id));
        simulate.ClearTargetsCommand.Execute(null);
        Assert.Empty(simulate.TargetSequence);
        Assert.Null(simulate.Problem);
    }

    [Fact]
    public void TargetDistancesAreTypedOneAtATimeAndChecked()
    {
        // P10: distances are added one at a time (a decimal comma never splits a list), above 0 and up to 100 m like the target
        // distance; they need talent triggers and random fights, as the engine does.
        using var simulate = Create();
        Assert.StartsWith("No target distances", simulate.TargetDistancesText, StringComparison.Ordinal);
        foreach (var entry in new[] { "", "0", "150", "far" })
        {
            simulate.DistanceEntry = entry;
            Assert.False(simulate.AddDistanceCommand.CanExecute(null));
        }
        simulate.DistanceEntry = "10";
        // A distance typed but not added blocks the run, so it can't be silently left out.
        Assert.Equal("Add the typed target distance, or clear the box", simulate.Problem);
        simulate.AddDistanceCommand.Execute(null);
        Assert.Equal("", simulate.DistanceEntry);
        Assert.Null(simulate.Problem);
        Assert.Equal("1 distance, repeating: 10 m", simulate.TargetDistancesText);
        simulate.DistanceEntry = "40";
        simulate.AddDistanceCommand.Execute(null);
        Assert.Equal([10d, 40], simulate.TargetDistances);
        Assert.Equal("2 distances, then repeating: 10 m; 40 m", simulate.TargetDistancesText);
        Assert.Null(simulate.Problem);
        simulate.DriveBuffs = false;
        Assert.Equal("Target distances require talent triggers", simulate.Problem);
        simulate.AverageFight = true;
        Assert.Equal("Target distances require random fights", simulate.Problem);
        simulate.RandomFights = true;
        simulate.DriveBuffs = true;
        simulate.RemoveLastDistanceCommand.Execute(null);
        Assert.Equal([10d], simulate.TargetDistances);
        simulate.ClearDistancesCommand.Execute(null);
        Assert.Empty(simulate.TargetDistances);
        Assert.False(simulate.ClearDistancesCommand.CanExecute(null));
    }

    [Fact]
    public async Task ATargetDistanceRunPassesTheDistancesToTheEngine()
    {
        var build = BuildSnapshot.Create(Division.Pack).WithEquipment("primary_weapon", "primary_weapon_acr");
        var state = PlannerState.Of(build) with { Assumptions = PlannerState.Of(build).Assumptions.Add("weapon_slot", "primary_weapon") };
        var dispatcher = new QueueDispatcher();
        using var simulate = new SimulateViewModel(new PlannerSession(Division, state, new OperationApplier(Division)), dispatcher);
        simulate.FightLength = "5";
        simulate.Fights = "2";
        foreach (var meters in new[] { "10", "40" })
        {
            simulate.DistanceEntry = meters;
            simulate.AddDistanceCommand.Execute(null);
        }
        simulate.RunCommand.Execute(null);
        await simulate.Running;
        dispatcher.RunPending();
        Assert.Contains(simulate.Result!.Limitations, note => note.StartsWith("Targets cycle through 2 distances (10, 40 m)", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AMixedTargetRunPassesTheSequenceToTheEngine()
    {
        var build = BuildSnapshot.Create(Division.Pack).WithEquipment("primary_weapon", "primary_weapon_acr");
        var state = PlannerState.Of(build) with { Assumptions = PlannerState.Of(build).Assumptions.Add("weapon_slot", "primary_weapon") };
        var dispatcher = new QueueDispatcher();
        using var simulate = new SimulateViewModel(new PlannerSession(Division, state, new OperationApplier(Division)), dispatcher);
        simulate.FightLength = "5";
        simulate.Fights = "2";
        simulate.SequenceProfile = simulate.TargetProfiles.Single(choice => choice.Id == "1");
        simulate.AddTargetCommand.Execute(null);
        simulate.SequenceProfile = simulate.TargetProfiles.Single(choice => choice.Id == "5");
        simulate.AddTargetCommand.Execute(null);
        simulate.RunCommand.Execute(null);
        await simulate.Running;
        dispatcher.RunPending();
        Assert.Contains(simulate.Result!.Limitations, note => note.StartsWith("Targets cycle through a sequence of 2 (profiles 1, 5)", StringComparison.Ordinal));
    }

    [Fact]
    public void AProblemReplacesTheStatusUntilItIsFixed()
    {
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            using var simulate = Create();
            simulate.Distance = "200";
            Assert.True(simulate.HasProblem);
            Assert.Equal("Target distance must be a number of meters above 0 and up to 100, or empty for none", simulate.Status);
            simulate.Distance = "";
            Assert.False(simulate.HasProblem);
            Assert.Equal(SimulateViewModel.Intro, simulate.Status);
        }
        finally { CultureInfo.CurrentCulture = culture; }
    }
}
