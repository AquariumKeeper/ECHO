using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>Flatline's pulse on the committed pack's rows (FLATLINE_HANDOFF.md's figures): after 4 kills (Perfect 3), the next bullet that hits
/// pulses its enemy for 5 s.</summary>
public sealed class FlatlineRowsTests : FightTests
{
    private const string Flatline = "weapon_talent_flatline", Perfect = "weapon_talent_perfect_flatline";

    private static BuildSnapshot Build(string talent, string chestTalent = "", bool heartbreaker = false)
    {
        var build = BuildSnapshot.Create(CommittedPack().Pack).WithEquipment("primary_weapon", talent == Perfect ? "primary_weapon_kingbreaker" : "primary_weapon_acr")
            .WithTalentSelection("primary_weapon", "talent", talent)
            .WithAttributeRoll("primary_weapon", "core_1", new AttributeRoll("assault_rifle_damage_weapon_core", 0.15))
            .WithAttributeRoll("primary_weapon", "core_2", new AttributeRoll("health_damage_weapon_core", 0.21))
            .WithEquipment("chest", "chest_gila_guard_chest").WithEquipment("backpack", "backpack_gila_guard_backpack");
        foreach (var (slot, piece) in new[] { ("gloves", "gloves"), ("holster", "holster"), ("knees", "kneepads"), ("mask", "mask") })
        { build = build.WithEquipment(slot, $"{slot}_{(heartbreaker ? "heartbreaker" : "gila_guard")}_{piece}"); }
        return chestTalent.Length > 0 ? build.WithTalentSelection("chest", "talent", chestTalent) : build;
    }

    private static DummyFightResult Fight(BuildSnapshot build, string target, int iterations = 200) => DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build,
        Context.Add("enemy_target", target).Add("enemy_difficulty", "1"),
        new() { Duration = 120, Mode = SimulationMode.Random, Iterations = iterations, Seed = 1, DriveSimpleBuffs = true, CaptureFirstFightEvents = iterations == 1 },
        cancellationToken: TestContext.Current.CancellationToken);

    [Theory]
    // Before: 311,150, 350,611, 323,133, 362,396, 311,150, 350,611, 486,685 and 674,912.
    [InlineData(Flatline, "", false, "4", 319516, 17)]
    [InlineData(Flatline, "", false, "6", 352918, 4)]
    [InlineData(Perfect, "", false, "4", 337885, 22)]
    [InlineData(Perfect, "", false, "6", 365458, 4)]
    [InlineData(Flatline, "gear_talent_spotter", false, "4", 327044, 15)]
    [InlineData(Flatline, "gear_talent_spotter", false, "6", 355500, 4)]
    [InlineData(Flatline, "", true, "4", 496978, 57)]
    [InlineData(Flatline, "", true, "6", 678341, 87)]
    public void ItsPulseRaisesItsBuilds(string talent, string chestTalent, bool heartbreaker, string target, double total, double pulsed)
    {
        var fight = Fight(Build(talent, chestTalent, heartbreaker), target);
        Assert.Equal((total, pulsed), (Math.Round(fight.TotalDps!.Mean), Math.Round(fight.TimedTriggerUptime["target_pulsed"].Seconds / 1.2)));
    }

    [Theory]
    [InlineData(Flatline, 4, 1.15)]
    [InlineData(Perfect, 3, 1.2)]
    public void TheNextHitAfterItsKillsPulsesAndTheOnesAfterItAreAmplified(string talent, int kills, double factor)
    {
        // Every shot hits the body, so only crits, armor and the pulse move a hit's damage.
        var build = Build(talent);
        var fight = DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build,
            Context.Add("enemy_target", "4").Add("enemy_difficulty", "1").Add("practical_hit_rate", "100").Add("practical_headshot_share", "0"),
            new() { Duration = 60, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, DriveSimpleBuffs = true, CaptureFirstFightEvents = true },
            cancellationToken: TestContext.Current.CancellationToken);
        // A killing shot deals only what's left.
        var killedAt = fight.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.Kill).Select(entry => entry.Time).ToHashSet();
        var down = 0;
        var pulsedAt = double.NaN;
        var (plain, raised) = (new HashSet<double>(), new HashSet<double>());
        foreach (var entry in fight.FirstFightEvents)
        {
            if (entry.Kind == DummyEventKind.Kill) { down++; pulsedAt = double.NaN; }
            if (entry.Kind != DummyEventKind.Shot) { continue; }
            if (!killedAt.Contains(entry.Time)) { (entry.Time < pulsedAt + 5 && entry.Time > pulsedAt ? raised : plain).Add(entry.Damage); }
            if (down >= kills && double.IsNaN(pulsedAt)) { pulsedAt = entry.Time; down = 0; }
        }
        // The hit that pulses is plain itself, and each later one is raised: against armor (the least) and health (the most). Only the shot that
        // breaks the armor lies between.
        Assert.Equal((plain.Min() * factor, plain.Max() * factor), (raised.Min(), raised.Max()), (one, other) => Math.Abs(one.Item1 / other.Item1 - 1) < 1e-9 && Math.Abs(one.Item2 / other.Item2 - 1) < 1e-9);
    }

    private static DummyFightResult Rotate(string first, string second, bool heartbreaker = false)
    {
        var build = BuildSnapshot.Create(CommittedPack().Pack)
            .WithEquipment("primary_weapon", first == Perfect ? "primary_weapon_kingbreaker" : "primary_weapon_acr").WithTalentSelection("primary_weapon", "talent", first)
            .WithEquipment("secondary_weapon", second == Perfect ? "secondary_weapon_kingbreaker" : "secondary_weapon_acr").WithTalentSelection("secondary_weapon", "talent", second);
        if (heartbreaker)
        {
            foreach (var (slot, piece) in new[] { ("gloves", "gloves"), ("holster", "holster"), ("knees", "kneepads"), ("mask", "mask") })
            { build = build.WithEquipment(slot, $"{slot}_heartbreaker_{piece}"); }
        }
        return DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build,
            Context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon").Add("enemy_target", "4").Add("enemy_difficulty", "1").Add("practical_hit_rate", "100").Add("practical_headshot_share", heartbreaker ? "50" : "0"),
            new() { Duration = 180, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, DriveSimpleBuffs = true, Rotation = new("secondary_weapon"), CaptureFirstFightEvents = true },
            cancellationToken: TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(Flatline, Flatline)]
    [InlineData(Flatline, Perfect)]
    [InlineData(Perfect, Flatline)]
    [InlineData(Perfect, Perfect)]
    public void EachRotatedWeaponCountsItsOwnKillsAndAPulseOutlastsASwap(string first, string second)
    {
        // Each weapon's copy arms after its own kills, the Perfect on one weapon too, and the pulse its next bullet puts on is the enemy's: a
        // swap doesn't end it. Replayed from the fight's events, the pulse's time comes out the same.
        var fight = Rotate(first, second);
        var needed = new Dictionary<string, int> { ["primary_weapon"] = first == Perfect ? 3 : 4, ["secondary_weapon"] = second == Perfect ? 3 : 4 };
        var kills = needed.Keys.ToDictionary(slot => slot, _ => 0);
        var (hand, ends, pulsedFrom, seconds, over) = ("primary_weapon", double.NaN, 0.0, 0.0, 0);
        var pulsedBy = new HashSet<string>();
        void End(double at) { if (!double.IsNaN(ends)) { seconds += Math.Min(ends, at) - pulsedFrom; ends = double.NaN; } }
        foreach (var entry in fight.FirstFightEvents)
        {
            if (entry.Kind == DummyEventKind.SwapCompleted && entry.Time < ends) { over++; }
            if (entry.Kind == DummyEventKind.Kill) { End(entry.Time); kills[hand]++; }
            if (entry.Kind != DummyEventKind.Shot) { continue; }
            hand = entry.WeaponSlot;
            if (kills[hand] < needed[hand]) { continue; }
            End(entry.Time);
            (pulsedFrom, ends, kills[hand]) = (entry.Time, entry.Time + 5, 0);
            pulsedBy.Add(hand);
        }
        End(180);
        Assert.Equal(2, pulsedBy.Count);
        Assert.True(over > 0);
        Assert.Equal(seconds, fight.TimedTriggerUptime["target_pulsed"].Seconds, 6);
    }

    [Theory]
    [InlineData(Flatline)]
    [InlineData(Perfect)]
    public void HeartstoppersPulseAndBothWeaponsAreOne(string second)
    {
        // Heartstopper pulses on every headshot, so the enemy is pulsed for more of the fight than the weapons alone keep it.
        var (alone, both) = (Rotate(Flatline, second), Rotate(Flatline, second, heartbreaker: true));
        Assert.True(both.TimedTriggerUptime["target_pulsed"].Seconds > alone.TimedTriggerUptime["target_pulsed"].Seconds);
        Assert.DoesNotContain(both.TimedTriggerUptime.Keys, key => key.StartsWith("target_pulsed@", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("weapon_talent_strained", "weapon_talent_perfect_strained")]
    [InlineData("weapon_talent_rifleman", "weapon_talent_perfect_rifleman")]
    [InlineData("weapon_talent_fast_hands", "weapon_talent_perfect_fast_hands")]
    [InlineData("weapon_talent_breadbasket", "weapon_talent_perfect_breadbasket")]
    [InlineData("weapon_talent_stabilize", "weapon_talent_perfect_stabilize")]
    [InlineData("weapon_talent_pumped_up", "weapon_talent_perfect_pumped_up")]
    [InlineData("weapon_talent_steady_handed", "weapon_talent_perfect_steady_handed")]
    public void ATalentAndItsPerfectEachCountOnTheirOwnWeapon(string talent, string perfect)
    {
        // Refused before (trigger-key-conflict), as both count in one key. The same talent on both weapons already ran.
        var pack = CommittedPack().Pack;
        bool Carried(string slot, string held) => pack.Items.Any(item => item.Slot == slot && item.TalentSlots.Any(place => place.Choices.Contains(held)));
        // Perfect Breadbasket comes on a sidearm alone. A brand's piece gives Fast Hands its critical hits.
        var second = Carried("secondary_weapon", perfect) ? "secondary_weapon" : "sidearm";
        var build = Holding(Holding(BuildSnapshot.Create(pack), "primary_weapon", talent), second, perfect).WithEquipment("gloves", "gloves_ceska_vyroba_s_r_o_gloves");
        var fight = DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build,
            Context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon").Add("enemy_target", "4").Add("enemy_difficulty", "2"),
            new() { Duration = 120, Mode = SimulationMode.Random, Iterations = 5, Seed = 1, DriveSimpleBuffs = true, Rotation = new(second) },
            cancellationToken: TestContext.Current.CancellationToken);
        var key = pack.Simulation.Triggers.First(rule => rule.Talent == talent && rule.Kind == "stacks").Key;
        Assert.All(new[] { "primary_weapon", second }, slot => Assert.True(fight.TimedTriggerUptime[key + "@" + slot].Seconds > 0));
    }

    private static BuildSnapshot Holding(BuildSnapshot build, string slot, string talent)
    {
        var item = CommittedPack().Pack.Items.First(entry => entry.Slot == slot && entry.TalentSlots.Any(place => place.Choices.Contains(talent)));
        return build.WithEquipment(slot, item.ID).WithTalentSelection(slot, item.TalentSlots.First(place => place.Choices.Contains(talent)).ID, talent);
    }

    [Fact]
    public void FuturePerfectsPairStaysRefused()
    {
        // Its two talents share one cooldown, and the game never has both (R73).
        var build = Holding(Holding(BuildSnapshot.Create(CommittedPack().Pack), "primary_weapon", "weapon_talent_future_perfect"), "secondary_weapon", "weapon_talent_future_perfection");
        Assert.Equal("trigger-key-conflict", Assert.Throws<SimulationException>(() => DummyWeaponSimulator.RunAgainstTargets(CommittedPack(), build,
            Context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon").Add("enemy_target", "4").Add("enemy_difficulty", "2"),
            new() { Duration = 60, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, DriveSimpleBuffs = true, Rotation = new("secondary_weapon") },
            cancellationToken: TestContext.Current.CancellationToken)).Code);
    }
}
