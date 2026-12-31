using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    private protected const string Overclock = "gear_talent_overclock", OverclockKey = "overclock_active";

    // The times a slot's uses start dealing damage: its damaging events, a gap of more than 3 s starting a new use.
    private protected static double[] UseStarts(DummyFightResult result, string slot)
    {
        var starts = new List<double>();
        var last = double.NegativeInfinity;
        foreach (var entry in result.FirstFightEvents.Where(entry => entry.WeaponSlot == slot && entry.Damage > 0).OrderBy(entry => entry.Time))
        {
            if (entry.Time - last > 3) { starts.Add(entry.Time); }
            last = entry.Time;
        }
        return [.. starts];
    }

    private protected static double AgentSeconds(DummyFightResult result) => result.TimedTriggerUptime.TryGetValue(OverclockKey, out var uptime) ? uptime.Seconds : -1;
}

/// <summary>
/// ADR 0056: skill agents (Overclock), in driven fights with skills: a key on while one of the build's agents runs and a linger after,
/// and a cut each second one runs to the skill cooldowns running then, never one that hasn't started. Driven fights without skills keep
/// the setting. The committed pack carries Overclock's rows since r217.candidate.1 (R217); these tests put a row of their own in or take
/// them out, and pin the committed rows.
/// </summary>
public sealed class SkillAgentsTests : FightTests
{
    private static SimSkillAgents OverclockRow(params SimSkillAgent[] agents) =>
        new() { Talent = Overclock, Key = OverclockKey, Linger = 5, Cut = 0.2, Agents = [.. agents] };

    private static CompiledPackExpressions AgentPack(SimSkillAgents? row)
    {
        var pack = CommittedPack().Pack;
        pack = pack with { Simulation = pack.Simulation with { SkillAgents = row is null ? [] : [row] } };
        Assert.DoesNotContain(PackValidator.Validate(pack).Diagnostics, d => d.Code.StartsWith("bad-sim", StringComparison.Ordinal));
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack).Compiled);
    }

    private static DummyFightResult OverclockFight(CompiledPackExpressions pack, string setting, string first, string? second = null, double duration = 60,
        bool withSkills = true)
    {
        var build = WithTalent(pack.Pack, Equip(pack.Pack, "primary_weapon_acr"), Overclock).WithActiveSkillSelection("skill_slot_1", first);
        if (second is not null) { build = build.WithActiveSkillSelection("skill_slot_2", second); }
        return DummyWeaponSimulator.RunAgainstTargets(pack, build,
            Context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon").Add("enemy_target", "6").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0")
                .SetItem(OverclockKey, setting),
            new()
            {
                Duration = duration,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeIncoming = true,
                IncludeSkills = withSkills,
                CaptureFirstFightEvents = true
            }, cancellationToken: TestContext.Current.CancellationToken);
    }

    private static readonly SimSkillAgent TurretAgent = new() { Skill = "skill_assault_turret" };

    // R217's fixed lives, for skills whose window in fights isn't the agent's (each an inference).
    private static readonly (string Skill, double Seconds)[] FixedLives =
    [
        ("skill_explosive_seeker_mine", 3.3), ("skill_blackout_seeker", 3.3),
        ("skill_airburst_seeker_mine", 2.3), ("skill_cluster_seeker_mine", 0.1), ("skill_blinder_firefly", 1.45), ("skill_burster_firefly", 1.45),
        ("skill_demolisher_firefly", 1.45), ("skill_shock_trap", 60), ("skill_shrapnel_trap", 60), ("skill_corrosive_trap", 80), ("skill_gas_bomber_drone", 1)
    ];

    [Fact]
    public void TheCommittedPackCarriesOverclocksRows()
    {
        var rows = CommittedPack().Pack.Simulation.SkillAgents.Where(row => row.Key == OverclockKey).ToArray();
        Assert.Equal([(Overclock, 0.2), ("gear_talent_perfect_overclock", 0.6)], rows.Select(row => (row.Talent, row.Cut)));
        foreach (var row in rows)
        {
            Assert.Equal((OverclockKey, 5d, 33), (row.Key, row.Linger, row.Agents.Length));
            Assert.Equal(FixedLives, row.Agents.Where(agent => agent.Seconds is not null).Select(agent => (agent.Skill, agent.Seconds!.Value)));
            Assert.Contains(row.Agents, agent => agent.Skill == "skill_assault_turret" && agent.Seconds is null);
            // R253: the Bombardier Drone's follows its run.
            Assert.Contains(row.Agents, agent => agent.Skill == "skill_bombardier_drone" && agent.Seconds is null);
            Assert.DoesNotContain(row.Agents, agent => agent.Skill == "skill_explosive_sticky_bomb");
        }
        Assert.Equal(rows[0].Agents.Select(agent => agent.Skill), rows[1].Agents.Select(agent => agent.Skill));
    }

    [Fact]
    public void TheCommittedRowsCutTheBombWhileTheTurretIsOut()
    {
        // The committed pack as it is: the Assault Turret's agent cuts the sticky bomb's cooldown, back at 50 s and 100 s (R217's figures).
        var driven = OverclockFight(CommittedPack(), "", "skill_assault_turret", "skill_explosive_sticky_bomb", duration: 120);
        Assert.Equal([0d, 50, 100], UseStarts(driven, "skill_slot_2").Select(time => Math.Round(time, 6)));
        Assert.Equal(120, AgentSeconds(driven), 6);
    }

    [Fact]
    public void AnAgentRunningCutsTheOtherSkillsRunningCooldown()
    {
        // The Assault Turret is out the whole fight: the key is on throughout, and the sticky bomb's 60 s cooldown from its use loses 0.2 s each
        // second, so it's back at 50 s and 100 s, not 60 s and 120 s.
        var driven = OverclockFight(AgentPack(OverclockRow(TurretAgent)), "", "skill_assault_turret", "skill_explosive_sticky_bomb", duration: 130);
        Assert.Equal([0d, 50, 100], UseStarts(driven, "skill_slot_2").Select(time => Math.Round(time, 6)));
        Assert.Equal(130, AgentSeconds(driven), 6);
        var plain = OverclockFight(AgentPack(null), "true", "skill_assault_turret", "skill_explosive_sticky_bomb", duration: 130);
        Assert.Equal([0d, 60, 120], UseStarts(plain, "skill_slot_2").Select(time => Math.Round(time, 6)));
        Assert.Contains(driven.Limitations, note => note.Contains("Overclock is on while one of the build's skill agents runs and 5 s after, and takes 0.2 s off each running skill cooldown each second one runs", StringComparison.Ordinal));
        Assert.Contains("Set from the skills' agents, not chosen", driven.Coverage.InputBasis, StringComparison.Ordinal);
    }

    [Fact]
    public void TheKeyHoldsTheReloadSpeedWhileAnAgentRuns()
    {
        // On throughout, the weapon fires as with the setting on, whatever the user set.
        var driven = OverclockFight(AgentPack(OverclockRow(TurretAgent)), "", "skill_assault_turret");
        var on = OverclockFight(AgentPack(null), "true", "skill_assault_turret");
        var off = OverclockFight(AgentPack(null), "", "skill_assault_turret");
        static double[] Reloads(DummyFightResult result) => [.. result.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.ReloadCompleted).Select(entry => Math.Round(entry.Time, 6))];
        Assert.Equal(Reloads(on), Reloads(driven));
        Assert.NotEqual(Reloads(off), Reloads(driven));
    }

    [Fact]
    public void AnAgentsLifeFromTheRowRunsFromEachUseAndTheKeyLingers()
    {
        // An Explosive Seeker, an agent for 10 s from each use, its 35 s cooldown from the use: it cuts its own cooldown at each whole second its
        // agent runs (1 s to 9 s, 1.8 s), so it's back at 33.2 s; that agent runs to 43.2 s (cuts at 34 s to 43 s, 2 s), so back at 66.2 s.
        var driven = OverclockFight(AgentPack(OverclockRow(new SimSkillAgent { Skill = "skill_explosive_seeker_mine", Seconds = 10 })), "true", "skill_explosive_seeker_mine", duration: 80);
        var starts = UseStarts(driven, "skill_slot_1");
        Assert.Equal(33.2, starts[1], 6);
        // An enemy dies at 65.7 s, so the third use's hit waits for the next one to arrive; the key's seconds below show the use itself at 66.2 s.
        Assert.Equal(driven.FirstFightEvents.First(entry => entry.Kind == DummyEventKind.TargetArrived && entry.Time > 66.2).Time, starts[2], 6);
        // On from each use to 5 s after its agent ends: 0 s to 15 s, 33.2 s to 48.2 s and 66.2 s to the end.
        Assert.Equal(15 + 15 + 13.8, AgentSeconds(driven), 6);
    }

    [Fact]
    public void AUseStillOutIsntCutUntilItsCooldownStarts()
    {
        // A sticky bomb given an agent that outlasts the fight cuts throughout (a turret can't sit beside another). The Incinerator Turret is out 0 s to 15 s and cools 30 s from its
        // end: nothing comes off while it's out, and 0.2 s each second from 16 s, so it's back at 40 s, not 45 s. Its damage starts 0.1 s in.
        var driven = OverclockFight(AgentPack(OverclockRow(new SimSkillAgent { Skill = "skill_explosive_sticky_bomb", Seconds = 600 })), "", "skill_explosive_sticky_bomb",
            "skill_incinerator_turret");
        Assert.Equal([0.1, 40.1], UseStarts(driven, "skill_slot_2").Select(time => Math.Round(time, 6)));
        // The bomb's agents chain, each to the next use: the key is on throughout.
        Assert.Equal(60, AgentSeconds(driven), 6);
        Assert.Equal([0.1, 45.1], UseStarts(OverclockFight(AgentPack(null), "", "skill_explosive_sticky_bomb", "skill_incinerator_turret"), "skill_slot_2").Select(time => Math.Round(time, 6)));
    }

    [Fact]
    public void EachReloadTakesTheSpeedOnlyWhileTheKeyIsOn()
    {
        // The Explosive Seeker's 10 s agents: the key is on 0 s to 15 s, 33.2 s to 48.2 s and from 66.2 s. Each reload's length shows whether
        // the reload speed was on as it started: as with the setting on, or off.
        static double[] Lengths(DummyFightResult result, out double[] starts)
        {
            var events = result.FirstFightEvents.Where(entry => entry.Kind is DummyEventKind.ReloadStarted or DummyEventKind.ReloadCompleted).OrderBy(entry => entry.Time).ToArray();
            var (lengths, begun) = (new List<double>(), new List<double>());
            for (var i = 0; i + 1 < events.Length; i++)
            {
                if (events[i].Kind != DummyEventKind.ReloadStarted || events[i + 1].Kind != DummyEventKind.ReloadCompleted) { continue; }
                begun.Add(events[i].Time);
                lengths.Add(Math.Round(events[i + 1].Time - events[i].Time, 6));
            }
            starts = [.. begun];
            return [.. lengths];
        }
        const string Seeker = "skill_explosive_seeker_mine";
        var row = OverclockRow(new SimSkillAgent { Skill = Seeker, Seconds = 10 });
        var fast = Lengths(OverclockFight(AgentPack(null), "true", Seeker), out _).Distinct().Single();
        var slow = Lengths(OverclockFight(AgentPack(null), "", Seeker), out _).Distinct().Single();
        Assert.True(fast < slow);
        var lengths = Lengths(OverclockFight(AgentPack(row), "", Seeker, duration: 80), out var times);
        static bool On(double time) => time < 15 || time >= 33.2 && time < 48.2 || time >= 66.2;
        for (var i = 0; i < lengths.Length; i++) { Assert.True(lengths[i] == (On(times[i]) ? fast : slow), $"{times[i]}: {lengths[i]}"); }
        // Some reload starts in a linger, after its agent ends, and some with the key off.
        Assert.Contains(times, time => time is >= 10 and < 15 || time is >= 43.2 and < 48.2);
        Assert.Contains(times, time => !On(time));
    }

    [Fact]
    public void ARowWithoutACutOnlyDrivesItsKey()
    {
        // The turret holds the key throughout, and the sticky bomb is back at 60 s and 120 s, as without the row.
        var row = OverclockRow(TurretAgent) with { Linger = 0, Cut = null };
        var driven = OverclockFight(AgentPack(row), "", "skill_assault_turret", "skill_explosive_sticky_bomb", duration: 130);
        Assert.Equal(130, AgentSeconds(driven), 6);
        Assert.Equal([0d, 60, 120], UseStarts(driven, "skill_slot_2").Select(time => Math.Round(time, 6)));
        // Event for event the fight with the setting on: no second passes for the row.
        Assert.Equal(OverclockFight(AgentPack(null), "true", "skill_assault_turret", "skill_explosive_sticky_bomb", duration: 130).FirstFightEvents, driven.FirstFightEvents);
        Assert.Contains(driven.Limitations, note => note.Contains("Overclock is on while one of the build's skill agents runs; the player is taken as within range", StringComparison.Ordinal));
        Assert.DoesNotContain(driven.Limitations, note => note.Contains("off each running skill cooldown", StringComparison.Ordinal));
        // With no agent skill, and with a linger, the note still reads right.
        Assert.Contains(OverclockFight(AgentPack(row), "", "skill_explosive_sticky_bomb").Limitations,
            note => note.Contains("Overclock is on while one of the build's skill agents runs, but none of the build's skills in the fight sets an agent, so never", StringComparison.Ordinal));
        Assert.Contains(OverclockFight(AgentPack(row with { Linger = 5 }), "", "skill_assault_turret").Limitations,
            note => note.Contains("Overclock is on while one of the build's skill agents runs and 5 s after; the player is taken as within range", StringComparison.Ordinal));
    }

    [Fact]
    public void WithNoAgentSkillTheKeyIsOffAndNothingIsCut()
    {
        var driven = OverclockFight(AgentPack(OverclockRow(TurretAgent)), "true", "skill_explosive_sticky_bomb", duration: 130);
        Assert.Equal(0, AgentSeconds(driven), 6);
        Assert.Equal([0d, 60, 120], UseStarts(driven, "skill_slot_1").Select(time => Math.Round(time, 6)));
        Assert.Contains(driven.Limitations, note => note.Contains("but none of the build's skills in the fight sets an agent, so never", StringComparison.Ordinal));
        // The fight is the one without the row, the key off: no second passes for it.
        Assert.Equal(OverclockFight(AgentPack(null), "", "skill_explosive_sticky_bomb", duration: 130).FirstFightEvents, driven.FirstFightEvents);
    }

    [Fact]
    public void AnAgentWithNoLifeIsNamed()
    {
        // The Explosive Seeker has no window: without a life in the row, its agent ends as it starts, and the note says so.
        var driven = OverclockFight(AgentPack(OverclockRow(new SimSkillAgent { Skill = "skill_explosive_seeker_mine" })), "", "skill_explosive_seeker_mine", duration: 72);
        Assert.Contains(driven.Limitations, note => note.Contains("Explosive Seeker Mine has no window and no agent life in the pack, so its agent ends as it starts", StringComparison.Ordinal));
        // Only the linger holds the key: 5 s after the uses at 0 s and 35 s, and 2 s after the one at 70 s, to the fight's end.
        Assert.Equal(12, AgentSeconds(driven), 6);
    }

    [Fact]
    public void AnAgentWithNoLifeRunsToTheEndOfAUseThatCoolsFromItsEnd()
    {
        // ADR 0070: the Bombardier Drone has no window, and its cooldown runs from its end, 0.75 s after its last of 3 drops (0.375 s apart):
        // its agent runs from the first bomb's landing at 0.5 s to 1.5 s, and the key lingers 5 s more. The 25 s cooldown brings the next
        // use at 26.5 s, its bombs landing from 27 s: its agent and linger hold the key to the fight's end.
        var driven = OverclockFight(AgentPack(OverclockRow(new SimSkillAgent { Skill = "skill_bombardier_drone" })), "", "skill_bombardier_drone", duration: 30);
        Assert.Equal([0.5, 27], UseStarts(driven, "skill_slot_1").Select(time => Math.Round(time, 6)));
        Assert.Equal(1 + 5 + 3, AgentSeconds(driven), 6);
        Assert.DoesNotContain(driven.Limitations, note => note.Contains("no agent life in the pack", StringComparison.Ordinal));
    }

    [Fact]
    public void FightsWithoutSkillsKeepTheAgentSetting()
    {
        var without = OverclockFight(AgentPack(OverclockRow(TurretAgent)), "true", "skill_assault_turret", withSkills: false);
        Assert.False(without.TimedTriggerUptime.ContainsKey(OverclockKey));
        Assert.Equal(OverclockFight(AgentPack(null), "true", "skill_assault_turret", withSkills: false).FirstFightEvents, without.FirstFightEvents);
        Assert.Contains(without.Limitations, note => note.Contains("Without skills in the fight, Overclock keeps its setting", StringComparison.Ordinal));
    }

    [Fact]
    public void ASkillUseCantWaitOnTheAgentKey()
    {
        var pack = AgentPack(OverclockRow(TurretAgent));
        var build = WithTalent(pack.Pack, Equip(pack.Pack, "primary_weapon_acr"), Overclock).WithActiveSkillSelection("skill_slot_1", "skill_assault_turret");
        var options = new DummyFightOptions
        {
            Duration = 10,
            Mode = SimulationMode.Random,
            Iterations = 1,
            DriveSimpleBuffs = true,
            IncludeIncoming = true,
            IncludeSkills = true,
            SkillUse = ImmutableDictionary<string, SkillUseCondition>.Empty.Add("skill_slot_1", new() { When = SkillUseCondition.KeyOn, Key = OverclockKey })
        };
        Assert.Equal("skill-use-unsupported", Assert.Throws<SimulationException>(() => DummyWeaponSimulator.RunAgainstTargets(pack, build,
            Context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon").Add("enemy_target", "1").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0"), options,
            cancellationToken: TestContext.Current.CancellationToken)).Code);
    }
}
