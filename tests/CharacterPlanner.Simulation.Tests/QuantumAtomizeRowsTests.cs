using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    private protected static BuildSnapshot WithAugment(BuildSnapshot build, string augment, params string[] slots) =>
        slots.Aggregate(build, (next, slot) => next.WithPrototype(slot, new(next.Equipment[slot], augment, 10)));

    private protected static BuildSnapshot R248Quantum(string copies) => WithAugment(R227Build("primary_weapon_police_m4"), "augment_quantum",
        copies switch { "mask" => ["mask"], "seven" => AugmentSlots, _ => [] });
}

/// <summary>
/// ADR 0068's Quantum row and Atomize's term, from r248.candidate.1 (R248). The fights reproduce ShadeTech's figures: the M4 and 5.11
/// Tactical's six pieces, random mode, seed 1, 120 s, driven, at Normal, every shot of the player's hitting, no headshots, one enemy at a time
/// under enemy fire. Quantum is a level-10 copy on the mask or on all seven items; Atomize one level-10 copy on the gloves. Since build 6691917
/// (update-6691917.candidate.1) Quantum draws every 0.5 s, and since r260.candidate.1 (R260) its cut grows by 5% with each armor core (the
/// 5.11 pieces here carry six), so the figures with it are the planner's own, not R248's.
/// </summary>
public sealed class QuantumAtomizeRowsTests : FightTests
{
    private static DummyFightResult R248Fight(BuildSnapshot build, string target, string hits, bool skills = false, int iterations = 1, CompiledPackExpressions? pack = null) =>
        DummyWeaponSimulator.RunAgainstTargets(pack ?? CommittedPack(), build, Context.Add("enemy_difficulty", "1").Add("practical_hit_rate", "100")
            .Add("practical_headshot_share", "0").Add("prototype_activity", "0").Add("enemy_target", target).Add("enemy_hit_rate", hits),
            new()
            {
                Duration = 120,
                Mode = SimulationMode.Random,
                Iterations = iterations,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeSkills = skills,
                IncludeIncoming = true,
                CaptureFirstFightEvents = skills
            }, cancellationToken: TestContext.Current.CancellationToken);

    [Fact]
    public void TheCommittedPackCarriesR248sRowAndTerm()
    {
        var pack = CommittedPack().Pack;
        var row = Assert.Single(pack.Simulation.TakenCuts);
        Assert.Equal(("augment_quantum", "augment_quantum", 0.3, 2d, 0.5, 0.1), (row.Augment, row.ChanceStat, row.Factor, row.Duration, row.Every, row.Lockout));
        // Build 6691917 halved the wait between draws (update-6691917.candidate.1).
        foreach (var stat in new[] { "toxic_delivery_total_damage", "explosive_delivery_damage" })
        { Assert.Contains("max(0, 1 + grenade_damage + augment_atomize + explosive_damage)", pack.Stats.Single(candidate => candidate.ID == stat).Formula, StringComparison.Ordinal); }
    }

    [Theory]
    [InlineData("3", "3", "", 477807, 0, null, 291342, 43)]
    [InlineData("3", "3", "mask", 477807, 0, null, 291342, 43)]
    [InlineData("3", "3", "seven", 421339, 0, null, 291342, 43)]
    [InlineData("3", "10", "", 930000, 1, 94.6, 229984, 34)]
    [InlineData("3", "10", "mask", 930000, 1, 94.6, 229984, 34)]
    [InlineData("3", "10", "seven", 930000, 1, 105.2, 253265, 38)]
    [InlineData("3", "50", "", 930000, 1, 19.2, 46454, 7)]
    [InlineData("3", "50", "mask", 930000, 1, 19.2, 46454, 7)]
    [InlineData("3", "50", "seven", 930000, 1, 26.7, 66362, 10)]
    [InlineData("5", "3", "", 639068, 0, null, 361054, 12)]
    [InlineData("5", "3", "seven", 578678, 0, null, 361054, 12)]
    [InlineData("5", "10", "", 930000, 1, 32.7, 100380, 3)]
    [InlineData("5", "10", "mask", 930000, 1, 32.7, 100380, 3)]
    [InlineData("5", "10", "seven", 930000, 1, 38.7, 119452, 4)]
    [InlineData("5", "50", "", 930000, 1, 5.8, 24262, 0)]
    [InlineData("5", "50", "seven", 930000, 1, 7.3, 29159, 0)]
    public void QuantumReproducesShadeTechsFigures(string target, string hits, string copies, double taken, double breaks, double? down, double total, double kills)
    {
        var fight = R248Fight(R248Quantum(copies), target, hits);
        var incoming = fight.Incoming!;
        Assert.Equal((taken, breaks, down, total, kills), (Math.Round(incoming.DamageTaken), incoming.ArmorBreaks,
            incoming.TimeToDown is { } at ? Math.Round(at.Mean, 1) : (double?)null, Math.Round(fight.TotalDps!.Mean), fight.Kills));
    }

    [Theory]
    [InlineData("3", "10", "", 929209, 92.3, 224604)]
    [InlineData("3", "10", "mask", 928268, 94.4, 229367)]
    [InlineData("3", "10", "seven", 916445, 107.5, 265885)]
    [InlineData("5", "50", "", 930000, 6.7, 25444)]
    [InlineData("5", "50", "seven", 930000, 9.0, 32111)]
    public void QuantumsMeansOver100FightsReproduce(string target, string hits, string copies, double taken, double down, double total)
    {
        var fight = R248Fight(R248Quantum(copies), target, hits, iterations: 100);
        var incoming = fight.Incoming!;
        Assert.Equal((taken, total), (Math.Round(incoming.DamageTaken), Math.Round(fight.TotalDps!.Mean)));
        // R248's handoff gave the CLI's two places to a tenth (8.348 showed as 8.35, given as 8.4); the same rounding is kept.
        Assert.Equal(down, Math.Round(Math.Round(incoming.TimeToDown!.Mean, 2), 1, MidpointRounding.AwayFromZero));
    }

    [Theory]
    // The Explosive Delivery chest on 5.11 Tactical and the Combustor (the Perfect), with the Assault Turret, at tier 0 and with a Skill
    // Tier core in each gear slot (tier 6): each explosion, how many, their sum and total DPS, without Atomize and with it on the gloves.
    [InlineData("talent", false, false, 351720, 1, 351720, 441736)]
    [InlineData("talent", false, true, 427340, 1, 427340, 442837)]
    [InlineData("talent", true, false, 1406880, 1, 1406880, 538436)]
    [InlineData("talent", true, true, 1709359, 1, 1709359, 537534)]
    [InlineData("perfect", false, false, 351720, 24, 6190209, 481450)]
    [InlineData("perfect", false, true, 427340, 17, 7125178, 485953)]
    [InlineData("perfect", true, false, 1406880, 24, 28908845, 734287)]
    [InlineData("perfect", true, true, 1709359, 24, 30644571, 734287)]
    public void AtomizeRaisesExplosiveDeliveryAsShadeTechFound(string which, bool cores, bool atomize, double full, int count, double sum, double total)
    {
        var build = R227Build("primary_weapon_police_m4", which == "talent" ? "chest_n_5_11_tactical_chest" : "chest_combustor")
            .WithActiveSkillSelection("skill_slot_1", "skill_assault_turret");
        if (which == "talent") { build = build.WithTalentSelection("chest", "talent", "gear_talent_explosive_delivery"); }
        if (atomize) { build = WithAugment(build, "augment_atomize", "gloves"); }
        // A Prototype item's Skill Tier core is 1.5.
        if (cores)
        {
            build = SixCoreSlots.Aggregate(build, (next, slot) => next.WithAttributeRoll(slot, "core_1",
                new AttributeRoll("skill_tier_gear_core", atomize && slot == "gloves" ? 1.5 : 1)));
        }
        var fight = R248Fight(build, "5", "3", skills: true);
        var blasts = fight.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.TalentBlast).ToArray();
        Assert.Equal((full, count, sum, total), (Math.Round(blasts.Max(entry => entry.Damage)), blasts.Length, blasts.Sum(entry => Math.Round(entry.Damage)),
            Math.Round(fight.TotalDps!.Mean)));
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("mask_vile", false)]
    [InlineData("chest_combustor", false)]
    public void AtomizeIsNamedAsDoingNothingOnlyWithoutADeliveryTalent(string item, bool named)
    {
        // Only Toxic Delivery's (Vile) and Explosive Delivery's (the Combustor's Perfect) rows read Atomize in fights (the owner's call of 2026-12-13).
        var build = WithAugment(R227Build(["primary_weapon_police_m4", .. item.Length > 0 ? [item] : Array.Empty<string>()]), "augment_atomize", "gloves");
        var notes = R248Fight(build, "3", "3").Limitations.Where(note => note.StartsWith("These Prototype augments do nothing in fights", StringComparison.Ordinal));
        Assert.Equal(named, notes.Any(note => note.Contains("Atomize", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData(false, 38689, 18, 696402, 399909)]
    [InlineData(true, 47007, 18, 846126, 400359)]
    public void AtomizeRaisesToxicDeliveryAsShadeTechFound(bool atomize, double full, int count, double sum, double total)
    {
        var build = R227Build("primary_weapon_police_m4", "mask_vile").WithActiveSkillSelection("skill_slot_1", "skill_firestarter_chem_launcher");
        if (atomize) { build = WithAugment(build, "augment_atomize", "gloves"); }
        // The figures are from before enemies resisted statuses (R269).
        var fight = R248Fight(build, "5", "3", skills: true, pack: UnresistedPack.Value);
        var ticks = fight.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.TalentTick).ToArray();
        Assert.Equal((full, count, sum, total), (Math.Round(ticks.Max(entry => entry.Damage)), ticks.Length, ticks.Sum(entry => Math.Round(entry.Damage)),
            Math.Round(fight.TotalDps!.Mean)));
    }
}
