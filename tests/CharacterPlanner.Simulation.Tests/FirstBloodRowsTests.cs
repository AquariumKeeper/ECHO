using System.Collections.Immutable;
using System.Globalization;
using CharacterPlanner.Core.Builds;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0064's rows, from r234.candidate.1 (R234, on r231.candidate.1): First Blood's armed shot and the Perfect's two, full at the fight's
/// start, filled again as a reload from empty completes, spent one a shot and lost at a swap. The fights reproduce ShadeTech's figures
/// (random mode, seed 1, one iteration, 60 s, no enemy fire, every shot hitting, no critical hit chance) on builds as the CLI makes them:
/// the weapon as primary and 5.11 Tactical in the six gear slots, First Blood on the M700 Tactical's talent slot.
/// </summary>
public sealed partial class DummyWeaponSimulatorTests
{
    private const string FirstBloodScoped = "first_blood_scoped";

    private static BuildSnapshot R234Build(string weapon) => weapon == "primary_weapon_m700_tactical"
        ? R227Build(weapon).WithTalentSelection("primary_weapon", "talent", "weapon_talent_first_blood")
        : R227Build(weapon);

    private static DummyFightResult R234Fight(BuildSnapshot build, string profile, bool targets, int headshots, bool scoped, DummyFightOptions? options = null)
    {
        var context = Context.Add("enemy_target", profile).Add("enemy_difficulty", "1").Add("enemy_hit_rate", "0").Add("practical_hit_rate", "100")
            .Add("practical_headshot_share", headshots.ToString(CultureInfo.InvariantCulture));
        if (scoped) { context = context.Add(FirstBloodScoped, "true"); }
        var fight = (options ?? new()) with
        {
            Duration = 60,
            Mode = SimulationMode.Random,
            Iterations = 1,
            Seed = 1,
            DriveSimpleBuffs = true,
            CaptureFirstFightEvents = true
        };
        return targets ? DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build, context, fight, cancellationToken: TestContext.Current.CancellationToken)
            : DummyWeaponSimulator.Run(CommittedPack(), build, context, fight, cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public void TheCommittedPackCarriesR234sRows()
    {
        var pack = CommittedPack().Pack;
        string[] talents = ["weapon_talent_first_blood", "weapon_talent_perfect_first_blood"];
        Assert.Equal(
        [
            "weapon_talent_first_blood first_blood_armed_shots reload_empty_end 1/1 full:True one:True force:True consume:shot reset:swap",
            "weapon_talent_perfect_first_blood perfect_first_blood_armed_shots reload_empty_end 2/2 full:True one:True force:True consume:shot reset:swap",
        ],
            pack.Simulation.Triggers.Where(rule => talents.Contains(rule.Talent))
                .Select(rule => $"{rule.Talent} {rule.Key} {rule.On} {rule.Max}/{rule.Gain} full:{rule.StartFull} one:{rule.ConsumeOne} force:{rule.ForceHeadshot} consume:{rule.ConsumeOn} reset:{rule.ResetOn}")
                .Order(StringComparer.Ordinal));
        Assert.All(pack.Simulation.Triggers.Where(rule => talents.Contains(rule.Talent)),
            rule => Assert.Equal(ImmutableDictionary<string, string>.Empty.Add(FirstBloodScoped, "true"), rule.RequiresContext));
        // The counts are numeric inputs, starting at 0.
        Assert.Equal([("first_blood_armed_shots", 1d, 0d), ("perfect_first_blood_armed_shots", 2d, 0d)],
            pack.NumericContextInputs.Where(input => input.ID.Contains("first_blood", StringComparison.Ordinal)).Select(input => (input.ID, input.Max, input.Default)).Order());
        // The static modifier stands in static results only; both talents are partial, and the Perfect's text is plural.
        foreach (var id in talents)
        {
            var talent = pack.Talents.Single(candidate => candidate.ID == id);
            Assert.Equal("partial", talent.Coverage!.Status);
            Assert.Equal("static", Assert.Single(talent.Modifiers).RequiresContext!["fight_context"]);
        }
        Assert.Contains("your first 2 shots fired", pack.Talents.Single(talent => talent.ID == talents[1]).Description, StringComparison.Ordinal);
    }

    // R234's table: the forced and natural headshots (a shot dealing the weapon's headshot), body shots, the others (killing shots, cut to the
    // enemy's health), the shots, the kills and the weapon DPS.
    [Theory]
    [InlineData("primary_weapon_m700_tactical", false, 0, false, 0, 37, 0, 0, 292543)]
    [InlineData("primary_weapon_m700_tactical", false, 0, true, 6, 31, 0, 0, 345200)]
    [InlineData("primary_weapon_m700_tactical", true, 0, false, 0, 33, 4, 4, 278437)]
    [InlineData("primary_weapon_m700_tactical", true, 0, true, 6, 26, 5, 5, 323220)]
    [InlineData("primary_weapon_m700_tactical", false, 30, false, 8, 29, 0, 0, 362753)]
    [InlineData("primary_weapon_m700_tactical", false, 30, true, 12, 25, 0, 0, 397858)]
    [InlineData("primary_weapon_m700_tactical", true, 30, false, 6, 26, 5, 5, 339033)]
    [InlineData("primary_weapon_m700_tactical", true, 30, true, 10, 21, 6, 6, 358356)]
    [InlineData("primary_weapon_pinprick", false, 0, false, 0, 39, 0, 0, 305994)]
    [InlineData("primary_weapon_pinprick", false, 0, true, 12, 27, 0, 0, 410503)]
    [InlineData("primary_weapon_pinprick", true, 0, false, 0, 35, 4, 4, 293826)]
    [InlineData("primary_weapon_pinprick", true, 0, true, 10, 23, 6, 6, 374048)]
    [InlineData("primary_weapon_pinprick", false, 30, false, 8, 31, 0, 0, 375667)]
    [InlineData("primary_weapon_pinprick", false, 30, true, 18, 21, 0, 0, 462758)]
    [InlineData("primary_weapon_pinprick", true, 30, false, 6, 28, 5, 5, 354415)]
    [InlineData("primary_weapon_pinprick", true, 30, true, 16, 16, 7, 7, 425928)]
    public void FirstBloodsArmedShotsReproduceR234(string weapon, bool targets, int headshots, bool scoped, int heads, int bodies, int others, int kills, double dps)
    {
        // The dummy, or enemy profile 5 (an Elite) one at a time, at Normal.
        var result = R234Fight(R234Build(weapon), "5", targets, headshots, scoped);
        var (head, body) = weapon == "primary_weapon_m700_tactical" ? (1000970d, 474393d) : (993305d, 470761d);
        var shots = result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot).Select(e => Math.Round(e.Damage)).ToArray();
        Assert.Equal((heads, bodies, others, (double)kills, dps),
            (shots.Count(amount => Math.Abs(amount - head) <= 1), shots.Count(amount => Math.Abs(amount - body) <= 1),
                shots.Count(amount => Math.Abs(amount - head) > 1 && Math.Abs(amount - body) > 1), result.Kills, Math.Round(result.WeaponDps.Mean)));
    }

    [Fact]
    public void ASwapLosesThePerfectsSecondArmedShot()
    {
        // R234: the Pinprick with the Police M4, swapping after kills (1 s swaps), enemy profile 3 at Normal one at a time. The forced opener
        // kills, the M4 takes the next enemy, and the Pinprick comes back with its second shot lost: a body shot. With the setting set the
        // Pinprick fires 7 shots and empties at a kill, and an after-kill rotation doesn't swap back to an empty weapon.
        var build = R227Build("primary_weapon_pinprick", "secondary_weapon_police_m4");
        var options = new DummyFightOptions { Rotation = new("secondary_weapon", WeaponSwapMode.AfterKill) };
        var set = R234Fight(build, "3", targets: true, headshots: 0, scoped: true, options);
        var unset = R234Fight(build, "3", targets: true, headshots: 0, scoped: false, options);
        Assert.Equal((22d, 7d, 7d), (set.Kills, set.Swaps, set.Reloads));
        Assert.Equal((20d, 13d, 6d), (unset.Kills, unset.Swaps, unset.Reloads));
        double[] Pinprick(DummyFightResult result) => [.. result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot && e.WeaponSlot == "primary_weapon").Select(e => Math.Round(e.Damage / 1000) * 1000)];
        var shots = Pinprick(set);
        Assert.Equal(7, shots.Length);
        Assert.Equal(14, Pinprick(unset).Length);
        // The opener is cut to the first enemy's health; the next Pinprick shot is a body shot.
        Assert.Equal(471000, shots[1]);
    }
}
