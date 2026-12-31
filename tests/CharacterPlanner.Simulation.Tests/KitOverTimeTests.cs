using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    private protected const string MeshNode = "firewall_extracellular_matrix_mesh_tier_1", DistributedNode = "survivalist_distributed_repair_tier_1";

    /// <summary>The node, after those it needs.</summary>
    private protected static BuildSnapshot WithNode(GamePack pack, BuildSnapshot build, string node)
    {
        var tree = pack.Specializations.Single(entry => entry.Nodes.Any(candidate => candidate.ID == node));
        BuildSnapshot Add(BuildSnapshot current, string id) =>
            tree.Nodes.Single(entry => entry.ID == id).Prerequisites.Aggregate(current, Add).WithSpecializationNode(id, true);
        return Add(build.WithSpecialization(tree.ID), node);
    }
}

/// <summary>ADR 0010 stage 4: armor kits with Firewall's Extracellular Matrix Mesh and Survivalist's Distributed Repair.</summary>
public sealed class KitOverTimeTests : FightTests
{
    private static DummyFightResult Fight(CompiledPackExpressions pack, string node, bool active = true, string talent = "", int kits = 10, int fights = 20, string difficulty = "1", string hits = "50")
    {
        var build = FixedBuild("primary_weapon_acr", "mask_badger_tuff_mask", "chest_badger_tuff_chest", "backpack_badger_tuff_backpack", "gloves_badger_tuff_gloves",
            "holster_badger_tuff_holster", "knees_badger_tuff_kneepads");
        if (talent.Length > 0) { build = build.WithTalentSelection("chest", "talent", talent); }
        build = WithNode(pack.Pack, build, node);
        if (!active) { build = build.WithSpecializationNode(node, false); }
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
            CaptureFirstFightEvents = true
        }, cancellationToken: TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(MeshNode, 20)]
    [InlineData(DistributedNode, 10)]
    public void TheTwoKitsRepairOverTime(string node, int parts)
    {
        var pack = CommittedPack();
        var (slow, normal) = (Fight(pack, node), Fight(pack, node, active: false));
        var (taken, plain) = (slow.Incoming!, normal.Incoming!);
        TestContext.Current.TestOutputHelper?.WriteLine($"{node}: kits {plain.ArmorKitsUsed} to {taken.ArmorKitsUsed}, repaired {plain.ArmorKitRepaired:N0} to {taken.ArmorKitRepaired:N0}, health {taken.HealthRepaired:N0}, downed {plain.DownedFraction} to {taken.DownedFraction}, DPS {normal.TotalDps!.Mean:N0} to {slow.TotalDps!.Mean:N0}");
        // Each use repairs nothing at its end, then in parts until it has run out or the player is down.
        var uses = EventTimes(slow, DummyEventKind.ArmorKitUsed);
        Assert.NotEmpty(uses);
        Assert.All(slow.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.ArmorKitUsed), entry => Assert.Equal(0, entry.Damage));
        Assert.All(normal.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.ArmorKitUsed), entry => Assert.True(entry.Damage > 0));
        // The next use starts once the last part has landed.
        Assert.All(EventTimes(slow, DummyEventKind.ArmorKitStarted).Skip(1).Zip(uses), pair => Assert.True(pair.First >= pair.Second + parts * 0.5 - 1e-9));
        Assert.True(taken.ArmorKitRepaired > 0 && (node == MeshNode) == (taken.HealthRepaired > 0));
    }

    /// <summary>Without its node each of the two uses the normal kit, so their fights are the same.</summary>
    [Fact]
    public void WithoutTheNodeBothUseTheNormalKit()
    {
        var (firewall, survivalist) = (Fight(CommittedPack(), MeshNode, active: false), Fight(CommittedPack(), DistributedNode, active: false));
        Assert.Equal(firewall.FirstFightEvents, survivalist.FirstFightEvents);
        Assert.Equal(firewall.TotalDps, survivalist.TotalDps);
    }

    /// <summary>A pack can still say that a specialization replaces the kit with one fights can't play.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASpecializationThatReplacesTheKitIsRefused(bool active)
    {
        var pack = CommittedPack().Pack;
        var validated = PackValidator.Validate(pack with { Simulation = pack.Simulation with { ArmorKit = pack.Simulation.ArmorKit! with { ReplacedBySpecializations = ["firewall"], OverTime = [] } } });
        Assert.DoesNotContain(validated.Diagnostics, diagnostic => diagnostic.Severity == "error");
        Assert.Equal("armor-kits-unsupported", Assert.Throws<SimulationException>(() => Fight(validated.Compiled!, MeshNode, active)).Code);
    }

    /// <summary>ShadeTech's figures (R294): total DPS, and the share of fights the player goes down in.</summary>
    [Theory]
    [InlineData(MeshNode, false, "", 10, 20, "1", "50", 217_652, 35)]
    [InlineData(MeshNode, true, "", 10, 20, "1", "50", 241_013, 0)]
    [InlineData(DistributedNode, true, "", 10, 20, "1", "50", 216_763, 40)]
    [InlineData(MeshNode, false, "", 10, 200, "4", "20", 180_902, 81)]
    [InlineData(MeshNode, true, "", 10, 200, "4", "20", 272_639, 27)]
    [InlineData(DistributedNode, true, "", 10, 200, "4", "20", 162_628, 90)]
    [InlineData(MeshNode, false, "gear_talent_efficient", 10, 200, "4", "20", 180_902, 81)]
    [InlineData(MeshNode, true, "gear_talent_efficient", 10, 200, "4", "20", 272_758, 26)]
    [InlineData(DistributedNode, true, "gear_talent_efficient", 10, 200, "4", "20", 192_769, 78)]
    public void AKitIsWorthWhatShadeTechFound(string node, bool active, string talent, int kits, int fights, string difficulty, string hits, double dps, double downed)
    {
        var result = Fight(CommittedPack(), node, active, talent, kits, fights, difficulty, hits);
        Assert.Equal(dps, result.TotalDps!.Mean, 0.5);
        Assert.Equal(downed, 100 * result.Incoming!.DownedFraction, 0.51);
    }

    /// <summary>Efficient doubles a specialization's kit bonus, so each part repairs twice as much.</summary>
    [Fact]
    public void EfficientDoublesTheParts()
    {
        var note = Fight(CommittedPack(), MeshNode, talent: "gear_talent_efficient").Limitations.Single(entry => entry.StartsWith("Assumed armor kits:", StringComparison.Ordinal));
        Assert.Contains("repairs 400% of max armor and 400% of max health over the 10 s after its use", note, StringComparison.Ordinal);
        note = Fight(CommittedPack(), DistributedNode, talent: "gear_talent_efficient").Limitations.Single(entry => entry.StartsWith("Assumed armor kits:", StringComparison.Ordinal));
        Assert.Contains("repairs 200% of max armor over the 5 s after its use", note, StringComparison.Ordinal);
    }

    /// <summary>Each part is a repair of the player's own (ADR 0058), so Empathic Resolve's 20 s start again with every one that lands below full armor.</summary>
    [Fact]
    public void EachPartIsARepairToTalentsThatHearOne()
    {
        var pack = CommittedPack();
        var key = pack.Pack.Simulation.Triggers.First(rule => rule.Talent == "gear_talent_empathic_resolve" && rule.On == "talent_repair").Key;
        double Uptime(CompiledPackExpressions rules) => Fight(rules, MeshNode, talent: "gear_talent_empathic_resolve", kits: 1).TimedTriggerUptime[key].Fraction;
        // The same kit with its whole repair in one part, half a second in: the buff ends up to 9.5 s sooner.
        var kit = pack.Pack.Simulation.ArmorKit!;
        var once = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack.Pack with
        { Simulation = pack.Pack.Simulation with { ArmorKit = kit with { OverTime = [.. kit.OverTime.Select(row => row with { Seconds = 0.5 })] } } }).Compiled);
        Assert.True(Uptime(pack) > Uptime(once), $"{Uptime(pack)} against {Uptime(once)}");
    }

    /// <summary>A down with a revive on its way ends the repair, which doesn't come back with the player.</summary>
    [Fact]
    public void GoingDownEndsTheRepair()
    {
        // Back up while parts of the repair would still be to come.
        var pack = RevivePack(seconds: 0.5);
        var result = ReviveFight(pack, kits: 1, duration: 60, enemyHits: "60", change: build => WithNode(pack.Pack, build, MeshNode), with: options => options with { ArmorKitAtPercent = 90 });
        TestContext.Current.TestOutputHelper?.WriteLine(string.Join("; ", result.FirstFightEvents.Where(entry => entry.Kind is DummyEventKind.ArmorKitUsed or DummyEventKind.Downed or DummyEventKind.Revived or
            DummyEventKind.ArmorRepaired or DummyEventKind.HealthRepaired).Select(entry => $"{entry.Kind} {entry.Time:0.##} {entry.Damage:N0}")));
        var used = Assert.Single(EventTimes(result, DummyEventKind.ArmorKitUsed));
        var down = EventTimes(result, DummyEventKind.Downed)[0];
        var revived = EventTimes(result, DummyEventKind.Revived)[0];
        Assert.InRange(revived, down, used + 10 - 1);
        Assert.DoesNotContain(EventTimes(result, DummyEventKind.ArmorRepaired), at => at > down && at != revived);
    }
}
