using System.Collections.Immutable;
using System.Globalization;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    private protected static DummyFightResult R221Fight(BuildSnapshot build, int target, DummyFightOptions options, int hitRate = 0, params (string Key, string Value)[] settings) =>
        DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build,
            settings.Aggregate(Context.Add("enemy_target", target.ToString(CultureInfo.InvariantCulture)).Add("enemy_difficulty", "1")
                .Add("enemy_hit_rate", hitRate.ToString(CultureInfo.InvariantCulture)).Add("practical_headshot_share", "0"), (next, setting) => next.SetItem(setting.Key, setting.Value)),
            options with { Duration = 120, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, DriveSimpleBuffs = true, CaptureFirstFightEvents = true },
            cancellationToken: TestContext.Current.CancellationToken);

    private protected static void Uptime(DummyFightResult result, string key, double seconds, double mean)
    {
        Assert.Equal(seconds, result.TimedTriggerUptime[key].Seconds, 2);
        Assert.Equal(mean, result.TimedTriggerUptime[key].MeanStacks ?? 0, 3);
    }
}

/// <summary>
/// ADR 0059's rows, from r221.candidate.1 (R221): Precision Strike's stacks from far kills spent by a near hit, Intimidate's count from
/// bonus armor, Prima Donna's count spent by hits taken, and Busy Little Bee's count cashed in at a swap. The fights reproduce ShadeTech's
/// R221 figures (120 s, seed 1, Normal, no headshots, the six 5.11 Tactical pieces).
/// </summary>
public sealed class CountsFromHitsRowsTests : FightTests
{
    [Fact]
    public void TheCommittedPackCarriesR221sRows()
    {
        var simulation = CommittedPack().Pack.Simulation;
        var rows = simulation.Triggers.Where(row => row.Talent.Contains("precision_strike", StringComparison.Ordinal) || row.Talent.Contains("intimidate", StringComparison.Ordinal))
            .Select(row => $"{row.Talent} {row.Key} {row.On} {row.Kind} within:{row.Within} beyond:{row.Beyond} max:{row.Max} {row.Duration} spends:{row.SpendsStacks} assume:{row.AssumeWithoutDistance}")
            .ToArray();
        string Strike(string talent, string prefix, long max) =>
            $"{talent} {prefix}precision_strike_stacks kill stacks within:0 beyond:20 max:{max} 0 spends: assume:True";
        string Bonus(string talent, string prefix) =>
            $"{talent} {prefix}precision_strike_active hit buff within:20 beyond:0 max:0 5 spends:{prefix}precision_strike_stacks assume:True";
        string Reach(string talent, string key, double within) => $"{talent} {key}  distance within:{within} beyond:0 max:0 0 spends: assume:True";
        Assert.Equal(
        [
            Strike("weapon_talent_precision_strike", "", 3), Bonus("weapon_talent_precision_strike", ""),
            Reach("weapon_talent_precision_strike", "precision_strike_target_within_20m", 20),
            Strike("weapon_talent_perfect_precision_strike", "perfect_", 2), Bonus("weapon_talent_perfect_precision_strike", "perfect_"),
            Reach("weapon_talent_perfect_precision_strike", "precision_strike_target_within_20m", 20),
            Reach("gear_talent_intimidate", "intimidate_active", 10), Reach("gear_talent_perfect_intimidate", "intimidate_active", 10),
        ], rows);
        Assert.Equal(
            [new SimBonusArmorStacks { Talent = "gear_talent_intimidate", Key = "intimidate_stacks", Every = 0.3, Max = 9 },
             new SimBonusArmorStacks { Talent = "gear_talent_perfect_intimidate", Key = "intimidate_stacks", Every = 0.3, Max = 10 }],
            simulation.BonusArmorStacks);
        Assert.Equal([new SimRepairStacks { Talent = "weapon_talent_you_can_look_but_you_can_t_touch", Key = "prima_donna_stacks", Start = 5, Every = 5, Max = 5 }],
            simulation.RepairStacks);
        Assert.Equal([new SimSwapStacks { Talent = BeeTalent, Key = BeeKey, Max = 10, Duration = 10 }], simulation.SwapStacks);
    }

    // As a new build in the CLI gets them: the six 5.11 pieces and the weapons' fixed attributes, mods and talents.
    private static BuildSnapshot R221Build(string weapon = "primary_weapon_acr", string? sidearm = null, string? chest = null, params (string Slot, string Talent)[] talents)
    {
        var build = R220Build(chest);
        build = weapon switch
        {
            "primary_weapon_acr" => build,
            "primary_weapon_the_drill" => build.WithEquipment("primary_weapon", weapon).WithTalentSelection("primary_weapon", "talent", "weapon_talent_perfect_precision_strike")
                .WithAttributeRoll("primary_weapon", "core_1", new AttributeRoll("assault_rifle_damage_weapon_core", 0.15))
                .WithAttributeRoll("primary_weapon", "core_2", new AttributeRoll("health_damage_weapon_core", 0.21)),
            "primary_weapon_prima_donna" => build.WithEquipment("primary_weapon", weapon).WithTalentSelection("primary_weapon", "talent", "weapon_talent_you_can_look_but_you_can_t_touch")
                .WithAttributeRoll("primary_weapon", "core_1", new AttributeRoll("marksman_rifle_damage_weapon_core", 0.15))
                .WithAttributeRoll("primary_weapon", "core_2", new AttributeRoll("headshot_damage_weapon_core", 1.11))
                .WithModSelection("primary_weapon", "magazine", "weapon_mod_magazine_prima_donna_magazine").WithModSelection("primary_weapon", "muzzle", "weapon_mod_muzzle_prima_donna_muzzle")
                .WithModSelection("primary_weapon", "optics", "weapon_mod_optics_prima_donna_scope").WithModSelection("primary_weapon", "underbarrel", "weapon_mod_underbarrel_prima_donna_underbarrel"),
            _ => throw new ArgumentOutOfRangeException(nameof(weapon))
        };
        if (sidearm is not null)
        {
            build = build.WithEquipment("sidearm", sidearm).WithTalentSelection("sidearm", "talent", BeeTalent)
                .WithAttributeRoll("sidearm", "core_1", new AttributeRoll("pistol_damage_weapon_core", 0.15))
                .WithModSelection("sidearm", "magazine", "weapon_mod_magazine_bee_s_speed").WithModSelection("sidearm", "muzzle", "weapon_mod_muzzle_bee_s_purpose")
                .WithModSelection("sidearm", "optics", "weapon_mod_optics_bee_s_focus").WithModSelection("sidearm", "underbarrel", "weapon_mod_underbarrel_bee_s_strength");
        }
        return talents.Aggregate(build, (next, talent) => next.WithTalentSelection(talent.Slot, "talent", talent.Talent));
    }

    [Fact]
    public void PrecisionStrikeFollowsFarKillsAndNearHits()
    {
        // R221: the ACR (Precision Strike) or The Drill (the Perfect), target 5, no enemy fire. Kills beyond 20 m add a stack and the next
        // enemy's first hit within 20 m spends it, so the bonus runs at one stack.
        var build = R221Build(talents: ("primary_weapon", "weapon_talent_precision_strike"));
        DummyFightResult At(BuildSnapshot fighter, params double[] distances) => R221Fight(fighter, 5, new() { TargetDistances = [.. distances] });
        var turns = At(build, 25, 15);
        Assert.Equal(25, turns.TimedTriggerUptime["precision_strike_active"].Seconds, 2);
        Uptime(turns, "precision_strike_stacks", 30.09, 0.251);
        Assert.Equal((319732d, 10d), (Math.Round(turns.WeaponDps.Mean), turns.Kills));
        // 20 m is within and 21 m beyond.
        var edges = At(build, 20, 21);
        Uptime(edges, "precision_strike_stacks", 30.65, 0.255);
        Assert.Equal(320006, Math.Round(edges.WeaponDps.Mean));
        // All far: the stacks build to the cap, unspent; all near: none come.
        var far = At(build, 25);
        Assert.Equal(0, far.TimedTriggerUptime["precision_strike_active"].Seconds, 2);
        Uptime(far, "precision_strike_stacks", 109.63, 2.466);
        Assert.Equal(307097, Math.Round(far.WeaponDps.Mean));
        Uptime(At(build, 15), "precision_strike_stacks", 0, 0);
        // No distance: the settings stand, off or on.
        var unset = R221Fight(build, 5, new());
        Assert.DoesNotContain("precision_strike_stacks", unset.TimedTriggerUptime.Keys);
        Assert.Equal(307097, Math.Round(unset.WeaponDps.Mean));
        var set = R221Fight(build, 5, new(), settings: [("precision_strike_stacks", "3"), ("precision_strike_active", "true"), ("precision_strike_target_within_20m", "true")]);
        Assert.Equal((466316d, 15d), (Math.Round(set.WeaponDps.Mean), set.Kills));
        // The Perfect, on its own keys.
        var drill = R221Build("primary_weapon_the_drill");
        var perfect = At(drill, 20, 21);
        Assert.Equal(20, perfect.TimedTriggerUptime["perfect_precision_strike_active"].Seconds, 2);
        Uptime(perfect, "perfect_precision_strike_stacks", 24.3, 0.203);
        Assert.Equal((298192d, 9d), (Math.Round(perfect.WeaponDps.Mean), perfect.Kills));
        Uptime(At(drill, 25), "perfect_precision_strike_stacks", 109.43, 1.714);
    }

    [Fact]
    public void PrecisionStrikesBonusStaysOffATurret()
    {
        // R221: with an Assault Turret, under enemy fire at 0%, at 25 and 15 m in turn. A turret deals its damage as its own agent, so since
        // proxy-bonus.candidate.1 the bonus isn't its (R221 had 81,483). The figure still differs from the one without the talent, as the weapon's kills fall at other times.
        DummyFightResult Turret(params (string Slot, string Talent)[] talents) =>
            R221Fight(R221Build(talents: talents).WithActiveSkillSelection("skill_slot_1", "skill_assault_turret"), 5,
                new() { TargetDistances = [25, 15], IncludeSkills = true, IncludeIncoming = true });
        Assert.Equal(78377, Math.Round(Turret(("primary_weapon", "weapon_talent_precision_strike")).SkillDps!.Total.Mean));
        // The handoff's 79,184 is 79,184.67, cut.
        Assert.Equal(79185, Math.Round(Turret().SkillDps!.Total.Mean));
    }

    [Fact]
    public void IntimidateFollowsBonusArmorWithinTenMetres()
    {
        // R221: Intimidate on the 5.11 chest (the Perfect: the Hunter-Killer), Protector on the 5.11 backpack and the Crusader Shield as
        // the bonus armor's source; target 3, enemy fire at 50%.
        DummyFightResult Shielded(BuildSnapshot build, double? distance) =>
            R221Fight(build.WithActiveSkillSelection("skill_slot_1", "skill_crusader_shield"), 3,
                new() { Distance = distance, IncludeIncoming = true, IncludeShield = true, IncludeSkills = true }, hitRate: 50);
        var build = R221Build(talents: [("chest", "gear_talent_intimidate"), ("backpack", "gear_talent_protector")]);
        var near = Shielded(build, 8);
        Uptime(near, "intimidate_stacks", 111, 6.255);
        Assert.Equal((295409d, 44d), (Math.Round(near.WeaponDps.Mean), near.Kills));
        // Beyond 10 m, or with no distance, the count runs but does nothing.
        foreach (var away in new[] { Shielded(build, 15), Shielded(build, null) })
        {
            Uptime(away, "intimidate_stacks", 111, 6.255);
            Assert.Equal(265449, Math.Round(away.WeaponDps.Mean));
        }
        var perfect = Shielded(R221Build(chest: "chest_hunter_killer", talents: ("backpack", "gear_talent_protector")), 8);
        Uptime(perfect, "intimidate_stacks", 111, 6.663);
        Assert.Equal(308681, Math.Round(perfect.WeaponDps.Mean));
        // Without enemy fire the setting stands.
        var bare = R221Build(talents: ("chest", "gear_talent_intimidate"));
        var calm = R221Fight(bare, 3, new() { Distance = 8 }, settings: ("intimidate_stacks", "9"));
        Assert.DoesNotContain("intimidate_stacks", calm.TimedTriggerUptime.Keys);
        Assert.Equal((302345d, 45d), (Math.Round(calm.WeaponDps.Mean), calm.Kills));
    }

    [Fact]
    public void PrimaDonnaSpendsItsCountOnHitsTaken()
    {
        // R221: the Prima Donna, target 3. Each hit taken spends a stack and repairs that hit; one comes back every 5 s.
        var build = R221Build("primary_weapon_prima_donna");
        var light = R221Fight(build, 3, new() { IncludeIncoming = true }, hitRate: 10);
        Uptime(light, "prima_donna_stacks", 43.96, 0.511);
        Assert.Equal((169909d, 25d), (Math.Round(light.WeaponDps.Mean), light.Kills));
        Assert.Equal((347496d, 57916d), (Math.Round(light.Incoming!.ArmorRepaired), Math.Round(light.Incoming.HealthRepaired)));
        Assert.Equal((24, 4), (light.FirstFightEvents.Count(e => e.Kind == DummyEventKind.ArmorRepaired), light.FirstFightEvents.Count(e => e.Kind == DummyEventKind.HealthRepaired)));
        Assert.Null(light.Incoming.TimeToDown);
        var heavy = R221Fight(build, 3, new() { IncludeIncoming = true }, hitRate: 50);
        Uptime(heavy, "prima_donna_stacks", 1.95, 0.039);
        Assert.Equal(21.46, heavy.Incoming!.TimeToDown!.Mean, 2);
        // Without enemy fire the setting stands.
        var calm = R221Fight(build, 3, new(), settings: ("prima_donna_stacks", "5"));
        Assert.DoesNotContain("prima_donna_stacks", calm.TimedTriggerUptime.Keys);
        Assert.Equal(318539, Math.Round(calm.WeaponDps.Mean));
    }

    [Fact]
    public void BusyLittleBeesCountIsCashedInAtASwap()
    {
        // R221: the ACR and the Bee in a rotation (1 s swaps), target 3, no enemy fire. The Bee's reload is 0.01 s shorter since (weapon-bases.candidate.1), which moves R221's 91.02 s, 1.184 stacks and 246,906.
        var build = R221Build(sidearm: "sidearm_busy_little_bee");
        var empty = R221Fight(build, 3, new() { Rotation = new("sidearm") });
        Uptime(empty, BeeKey, 91.10, 1.185);
        Assert.Equal((233168d, 35d, 20d), (Math.Round(empty.WeaponDps.Mean), empty.Kills, empty.Swaps));
        var kills = R221Fight(build, 3, new() { Rotation = new("sidearm", WeaponSwapMode.AfterKill) });
        Uptime(kills, BeeKey, 50, 0.417);
        Assert.Equal((247589d, 37d), (Math.Round(kills.WeaponDps.Mean), kills.Kills));
        // Without a rotation the setting stands: 10 stacks (+200%) raise the ACR's 265,449 to 457,900 (measured; kills and retargeting
        // keep it under three times).
        var still = R221Fight(build, 3, new(), settings: (BeeKey, "10"));
        Assert.DoesNotContain(BeeKey, still.TimedTriggerUptime.Keys);
        Assert.Equal((457900d, 265449d), (Math.Round(still.WeaponDps.Mean), Math.Round(R221Fight(build, 3, new(), settings: (BeeKey, "0")).WeaponDps.Mean)));
    }
}
