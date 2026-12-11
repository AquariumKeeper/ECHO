using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0060's row, from r223.candidate.1 (R223): Counter's groups stepped at swaps to the primary or secondary weapon. The fights reproduce
/// ShadeTech's R223 figures (120 s, seed 1, target 5 at Normal, no enemy fire, no headshots, 1 s swaps; the ACR with the Centurion
/// Scabbard and 5.11 Tactical in the other five gear slots).
/// </summary>
public sealed partial class DummyWeaponSimulatorTests
{
    [Fact]
    public void TheCommittedPackCarriesR223sRow()
    {
        var pack = CommittedPack().Pack;
        var row = Assert.Single(pack.Simulation.SwapCycles);
        Assert.Equal((CounterRow.Talent, CounterRow.Key, CounterRow.Duration, CounterRow.Refill), (row.Talent, row.Key, row.Duration, row.Refill));
        Assert.Equal(CounterRow.Values, row.Values);
        Assert.Equal(CounterRow.Slots, row.Slots);
        var talent = pack.Talents.Single(talent => talent.ID == CounterTalent);
        Assert.Equal("partial", talent.Coverage!.Status);
        // R231 (the owner's call of 2026-12-09): the text names the handling group's refill, which the row's Refill plays.
        Assert.EndsWith("Entering the second group also refills the weapon drawn to its raised magazine size (inferred from the source, R222).",
            talent.Description, StringComparison.Ordinal);
    }

    // As a new build in the CLI gets them: the Scabbard, with its fixed attributes and Counter, in place of the 5.11 holster, and the second
    // weapon's fixed cores.
    private static BuildSnapshot R223Build(string? second = null, bool counter = true)
    {
        var build = R220Build(counter ? "holster_centurion_scabbard" : null);
        if (counter)
        {
            build = build.WithAttributeRoll("holster", "core_1", new AttributeRoll("weapon_damage_gear_core", 0.15))
                .WithAttributeRoll("holster", "minor_1", new AttributeRoll("critical_hit_chance_gear_minor", 0.06))
                .WithAttributeRoll("holster", "minor_2", new AttributeRoll("weapon_handling_gear_minor", 0.08));
        }
        return second switch
        {
            null => build,
            "secondary_weapon_police_m4" => build.WithEquipment("secondary_weapon", second)
                .WithAttributeRoll("secondary_weapon", "core_1", new AttributeRoll("assault_rifle_damage_weapon_core", 0.15))
                .WithAttributeRoll("secondary_weapon", "core_2", new AttributeRoll("health_damage_weapon_core", 0.21)),
            "sidearm_m1911" => build.WithEquipment("sidearm", second)
                .WithAttributeRoll("sidearm", "core_1", new AttributeRoll("pistol_damage_weapon_core", 0.15)),
            _ => throw new ArgumentOutOfRangeException(nameof(second))
        };
    }

    private static DummyFightResult R223Fight(BuildSnapshot build, string? second, WeaponSwapMode mode = WeaponSwapMode.WhenEmpty, string setting = "",
        bool driven = true)
    {
        var slot = second?.StartsWith("sidearm", StringComparison.Ordinal) == true ? "sidearm" : "secondary_weapon";
        var result = R221Fight(build, 5, new() { Rotation = second is null ? null : new(slot, mode) }, settings: (CounterKey, setting));
        return driven ? result : DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build,
            Context.Add("enemy_target", "5").Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0").Add("practical_headshot_share", "0").Add(CounterKey, setting),
            new() { Duration = 120, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, Rotation = second is null ? null : new(slot, mode), CaptureFirstFightEvents = true },
            cancellationToken: TestContext.Current.CancellationToken);
    }

    private static (double Offense, double Handling, double Dps, double Kills, double Swaps, int Reloads) R223Figures(DummyFightResult result)
    {
        var uptime = result.CyclePhaseUptime.GetValueOrDefault(CounterKey);
        return (Math.Round(uptime?["offense"].Seconds ?? 0, 2), Math.Round(uptime?["handling"].Seconds ?? 0, 2), Math.Round(result.WeaponDps.Mean),
            result.Kills, result.Swaps, result.FirstFightEvents.Count(e => e.Kind == DummyEventKind.ReloadStarted));
    }

    [Fact]
    public void CounterStepsAtSwapsBetweenThePrimaryAndSecondary()
    {
        // R223: the ACR and the Police M4.
        const string m4 = "secondary_weapon_police_m4";
        var build = R223Build(m4);
        // Swapping when empty every swap steps, and each step into handling refills the drawn weapon, so the reloads halve.
        Assert.Equal((54.10, 63.13, 392047d, 13d, 22d, 10), R223Figures(R223Fight(build, m4)));
        Assert.Equal((44.78, 42.48, 402416d, 13d, 10d, 22), R223Figures(R223Fight(build, m4, WeaponSwapMode.AfterKill)));
        // Against the setting held throughout, the handoff's r221 rows: here with talent triggers off, which nothing else in this build
        // reads (r221's own pack, driven, gives the same figures). That fight gives no Counter note. Then no Counter.
        var held = R223Fight(build, m4, driven: false);
        Assert.Equal((0, 0, 290705d, 9d, 22d, 20), R223Figures(held));
        Assert.DoesNotContain(held.Limitations, note => note.Contains(CounterKey, StringComparison.Ordinal));
        Assert.Equal((0, 0, 347110d, 11d, 23d, 22), R223Figures(R223Fight(build, m4, setting: "offense", driven: false)));
        Assert.Equal((0, 0, 371117d, 12d, 19d, 17), R223Figures(R223Fight(build, m4, setting: "handling", driven: false)));
        Assert.Equal((0, 0, 328493d, 11d, 11d, 25), R223Figures(R223Fight(build, m4, WeaponSwapMode.AfterKill, driven: false)));
        Assert.Equal((0, 0, 405137d, 13d, 13d, 27), R223Figures(R223Fight(build, m4, WeaponSwapMode.AfterKill, setting: "offense", driven: false)));
        Assert.Equal((0, 0, 423187d, 14d, 14d, 21), R223Figures(R223Fight(build, m4, WeaponSwapMode.AfterKill, setting: "handling", driven: false)));
        Assert.Equal((0, 0, 245113d, 8d, 21d, 20), R223Figures(R223Fight(R223Build(m4, counter: false), m4)));
    }

    [Fact]
    public void CounterStepsOnlyAtSwapsBackFromTheSidearm()
    {
        // R223: the ACR and the M1911. Only the swaps back to the ACR step; the group covers the sidearm stint after it.
        const string m1911 = "sidearm_m1911";
        var build = R223Build(m1911);
        Assert.Equal((58.35, 56.76, 362184d, 12d, 25d, 18), R223Figures(R223Fight(build, m1911)));
        Assert.Equal((33.28, 24, 330117d, 11d, 11d, 28), R223Figures(R223Fight(build, m1911, WeaponSwapMode.AfterKill)));
        Assert.Equal((0, 0, 266375d, 8d, 24d, 23), R223Figures(R223Fight(build, m1911, driven: false)));
        Assert.Equal((0, 0, 321505d, 10d, 26d, 25), R223Figures(R223Fight(build, m1911, setting: "offense", driven: false)));
        Assert.Equal((0, 0, 348842d, 11d, 22d, 21), R223Figures(R223Fight(build, m1911, setting: "handling", driven: false)));
        Assert.Equal((0, 0, 282838d, 9d, 9d, 29), R223Figures(R223Fight(build, m1911, WeaponSwapMode.AfterKill, driven: false)));
        Assert.Equal((0, 0, 222718d, 7d, 23d, 22), R223Figures(R223Fight(R223Build(m1911, counter: false), m1911)));
    }

    [Fact]
    public void WithoutARotationCountersSettingStands()
    {
        // R223: the ACR alone. The setting stands, with a note.
        var build = R223Build();
        var unset = R223Fight(build, null);
        Assert.DoesNotContain(CounterKey, unset.CyclePhaseUptime.Keys);
        Assert.Contains(unset.Limitations, note => note == "Counter's counter_buff_group follows the swaps only in driven fights with a weapon rotation; here the user's settings stand");
        Assert.Equal(354732, Math.Round(unset.WeaponDps.Mean));
        Assert.Equal(447945, Math.Round(R223Fight(build, null, setting: "offense").WeaponDps.Mean));
    }
}
