using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>ADR 0010 stage 2: fights that use instant armor kits, on the committed pack.</summary>
public sealed class InstantKitTests : FightTests
{
    private static readonly string[] NormalOnly = ["gunner_hardened_armor_kits_tier_1", "demolitionist_stimulant_patch_tier_1", "sharpshooter_emergency_cleanse_tier_1"];

    private static DummyFightResult Fight(bool instant, string node = "", string talent = "", int kits = 10, string difficulty = "1", string hits = "50", int fights = 20, bool hackstep = false, CompiledPackExpressions? pack = null)
    {
        pack ??= CommittedPack();
        var (chest, backpack) = ("chest_badger_tuff_chest", "backpack_badger_tuff_backpack");
        var build = hackstep
            ? FixedBuild("primary_weapon_acr", "mask_system_corruption_mask", chest, backpack, "gloves_system_corruption_gloves", "holster_system_corruption_holster", "knees_system_corruption_kneepads")
            : FixedBuild("primary_weapon_acr", "mask_badger_tuff_mask", chest, backpack, "gloves_badger_tuff_gloves", "holster_badger_tuff_holster", "knees_badger_tuff_kneepads");
        if (talent.Length > 0) { build = build.WithTalentSelection(talent.Contains("energize", StringComparison.Ordinal) ? "backpack" : "chest", "talent", talent); }
        if (node.Length > 0) { build = WithNode(pack.Pack, build, node); }
        return DummyWeaponSimulator.RunAgainstTargets(pack, build, Context.Add("enemy_target", "3").Add("enemy_difficulty", difficulty).Add("enemy_hit_rate", hits), new()
        {
            Duration = 120,
            Mode = SimulationMode.Random,
            Iterations = fights,
            Seed = 1,
            DriveSimpleBuffs = true,
            IncludeIncoming = true,
            ArmorKits = kits,
            ArmorKitAtPercent = 30,
            InstantKits = instant,
            CaptureFirstFightEvents = true
        }, cancellationToken: TestContext.Current.CancellationToken);
    }

    /// <summary>Total DPS and the share of fights the player goes down in. KitOverTimeTests has the same fights with normal kits.</summary>
    [Theory]
    [InlineData("", 10, "1", "50", 259_759, 74)]
    [InlineData("", 10, "4", "20", 144_779, 100)]
    [InlineData("", 3, "1", "50", 144_302, 100)]
    [InlineData("", 3, "4", "20", 100_799, 100)]
    [InlineData("gear_talent_efficient", 10, "1", "50", 274_377, 1)]
    [InlineData("gear_talent_efficient", 3, "1", "50", 192_817, 93)]
    public void WhatInstantKitsAreWorth(string talent, int kits, string difficulty, string hits, double dps, double downed)
    {
        var result = Fight(true, "", talent, kits, difficulty, hits, 200);
        Assert.Equal(dps, result.TotalDps!.Mean, 0.5);
        Assert.Equal(downed, 100 * result.Incoming!.DownedFraction, 0.51);
    }

    /// <summary>A specialization's repair over time replaces only the normal kit (R45), so an instant kit is the same with it or without.</summary>
    [Theory]
    [InlineData(MeshNode)]
    [InlineData(DistributedNode)]
    public void AnInstantKitIsTheSameWithARepairOverTime(string node)
    {
        var (with, without) = (Fight(true, node), Fight(true));
        Assert.NotEmpty(EventTimes(with, DummyEventKind.ArmorKitUsed));
        Assert.Equal(without.FirstFightEvents, with.FirstFightEvents);
    }

    // The committed pack with the three nodes reacting to either kind, as before R295's rows.
    private static CompiledPackExpressions EitherKind()
    {
        var committed = CommittedPack().Pack;
        var validated = PackValidator.Validate(committed with
        { Simulation = committed.Simulation with { Triggers = [.. committed.Simulation.Triggers.Select(rule => NormalOnly.Contains(rule.Talent) ? rule with { KitKind = "" } : rule)] } });
        Assert.DoesNotContain(validated.Diagnostics, diagnostic => diagnostic.Severity == "error");
        return validated.Compiled!;
    }

    /// <summary>R45, R295: Hardened Armor Kits, Stimulant Patch and Emergency Cleanse react only to a normal kit, so they stay off for instant ones.</summary>
    [Theory]
    [InlineData("gunner_hardened_armor_kits_tier_1")]
    [InlineData("demolitionist_stimulant_patch_tier_1")]
    [InlineData("sharpshooter_emergency_cleanse_tier_1")]
    public void ANormalKitsTalentStaysOffForInstantKits(string node)
    {
        var (rule, either) = (CommittedPack().Pack.Simulation.Triggers.Single(rule => rule.Talent == node), EitherKind());
        Assert.Equal(SimTriggerDefinition.NormalKit, rule.KitKind);
        Assert.True(Fight(false, node).TimedTriggerUptime[rule.Key].Seconds > 0);
        Assert.Equal(0, Fight(true, node).TimedTriggerUptime[rule.Key].Seconds);
        Assert.True(Fight(true, node, pack: either).TimedTriggerUptime[rule.Key].Seconds > 0);
        // Normal kits fight as they did without it.
        Assert.Equal(Fight(false, node, pack: either).FirstFightEvents, Fight(false, node).FirstFightEvents);
    }

    /// <summary>What reacting to instant kits was worth, by R295's figures: with it gone, Stimulant Patch gives what the fight gives without the node.</summary>
    [Theory]
    [InlineData("gunner_hardened_armor_kits_tier_1", "4", "20", 346_707, 174_994)]
    [InlineData("demolitionist_stimulant_patch_tier_1", "1", "50", 281_501, 259_759)]
    [InlineData("demolitionist_stimulant_patch_tier_1", "4", "20", 158_227, 144_779)]
    public void WhatReactingToInstantKitsWasWorth(string node, string difficulty, string hits, double before, double after)
    {
        double Total(CompiledPackExpressions pack) => Math.Round(Fight(true, node, difficulty: difficulty, hits: hits, fights: 200, pack: pack).TotalDps!.Mean);
        Assert.Equal((before, after), (Total(EitherKind()), Total(CommittedPack())));
    }

    /// <summary>Hackstep Protocol's kits are instant ones, so with it the three nodes change nothing but what they give besides.</summary>
    [Theory]
    [InlineData("gunner_hardened_armor_kits_tier_1")]
    [InlineData("demolitionist_stimulant_patch_tier_1")]
    [InlineData("sharpshooter_emergency_cleanse_tier_1")]
    public void HackstepsKitsDontBringThemOn(string node)
    {
        var fight = Fight(false, node, hackstep: true, difficulty: "4", hits: "20");
        Assert.NotEmpty(EventTimes(fight, DummyEventKind.ArmorKitUsed));
        Assert.Equal(0, fight.TimedTriggerUptime[CommittedPack().Pack.Simulation.Triggers.Single(rule => rule.Talent == node).Key].Seconds);
    }

    /// <summary>Energize leaves both kinds at the game's default, so it hears an instant kit too.</summary>
    [Fact]
    public void EnergizeHearsBoth()
    {
        Assert.All(new[] { false, true }, instant => Assert.True(Fight(instant, talent: "gear_talent_energize").TimedTriggerUptime["energize_skill_tier_active"].Seconds > 0));
    }

    [Fact]
    public void AKitKindIsReadWrittenAndChecked()
    {
        var pack = CommittedPack().Pack;
        var row = pack.Simulation.Triggers.First(rule => rule.Talent == NormalOnly[0]);
        GamePack With(SimTriggerDefinition changed) => pack with { Simulation = pack.Simulation with { Triggers = [.. pack.Simulation.Triggers.Select(rule => rule == row ? changed : rule)] } };
        var written = Assert.IsType<GamePack>(PackReader.Read(PackWriter.Write(With(row with { KitKind = "normal" }))).Pack);
        Assert.Equal("normal", written.Simulation.Triggers.Single(rule => rule.Talent == NormalOnly[0]).KitKind);
        Assert.Empty(PackValidator.Validate(With(row with { KitKind = "instant" })).Diagnostics);
        Assert.All(new[] { row with { KitKind = "quick" }, row with { KitKind = "normal", On = "kill" } }, bad =>
            Assert.Contains(PackValidator.Validate(With(bad)).Diagnostics, diagnostic => diagnostic.Path.EndsWith(".kitKind", StringComparison.Ordinal)));
    }
}
