using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

public abstract partial class FightTests
{
    private protected static readonly SimPool DeadMansHandRow = new()
    {
        Talent = "gear_talent_dead_man_s_hand",
        Key = "aces_eights_empowered_shot",
        WeaponTags = ["weapon_type_rifle", "weapon_type_marksman_rifle"],
        Count = 5,
        SkipAfterGrant = true,
        Max = 6,
        Duration = 60,
        Rolls = [new() { Weight = 0.33, Shots = "aces_eights_full_house_shots" }, new() { Weight = 0.33, Shots = "aces_eights_four_kind_shots" },
            new() { Weight = 0.34, Shots = "aces_eights_aces_hand_shots" }]
    };

    private protected static CompiledPackExpressions WithoutPool(GamePack pack) => Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with
    {
        Simulation = pack.Simulation with { Pools = [.. pack.Simulation.Pools.Where(pool => pool.Talent != DeadMansHandRow.Talent)] }
    }).Compiled);
}

/// <summary>
/// ADR 0048: Dead Man's Hand's pool in a driven fight, the committed pack (R198's row) against the same pack without it: four Aces &amp; Eights
/// pieces and a Rifle.
/// </summary>
public sealed class AcesEightsTests : FightTests
{
    [Fact]
    public void TheCommittedPoolRowIsR198s()
    {
        var pack = CommittedPack().Pack;
        var pool = Assert.Single(pack.Simulation.Pools);
        Assert.Equal(DeadMansHandRow with { WeaponTags = [], Rolls = [] }, pool with { WeaponTags = [], Rolls = [] });
        Assert.Equal(DeadMansHandRow.WeaponTags, pool.WeaponTags);
        Assert.Equal(DeadMansHandRow.Rolls, pool.Rolls);
        // The set's row keeps its bullets-only modifier, its Rifle and Marksman Rifle condition and the key it reads.
        var row = pack.Sets.Single(set => set.ID == "gear_set_aces_eights").Bonuses.SelectMany(bonus => bonus.Modifiers)
            .Single(modifier => modifier.RequiresContext?.ContainsKey(DeadMansHandRow.Key) == true);
        Assert.Equal("projectile_weapon_damage_multiplier", row.Stat);
        Assert.Contains("weapon_type_rifle", row.When, StringComparison.Ordinal);
        Assert.Contains("weapon_type_marksman_rifle", row.When, StringComparison.Ordinal);
        Assert.All(new[] { "gear_talent_dead_man_s_hand", "gear_talent_no_limit", "gear_talent_ace_in_the_sleeve" },
            id => Assert.Equal("partial", pack.Talents.Single(entry => entry.ID == id).Coverage!.Status));
    }

    [Fact]
    public void DeadMansHandRaisesTheHitsItsPoolCovers()
    {
        var pack = CommittedPack();
        var withoutPool = WithoutPool(pack.Pack);
        var context = Context.Add("enemy_target", "6").Add("enemy_difficulty", "1").Add("practical_hit_rate", "90").Add("enemy_hit_rate", "0");
        DummyFightResult Fight(CompiledPackExpressions rules, bool setting, string weapon = "primary_weapon_acr_ss") => DummyWeaponSimulator.RunAgainstTargets(rules,
            SetBuild(withoutPool.Pack, "gear_set_aces_eights", 4, weapon), setting ? context.Add("aces_eights_empowered_shot", "true") : context,
            new() { Duration = 60, Mode = SimulationMode.Random, Iterations = 5, Seed = 1, DriveSimpleBuffs = true, IncludeIncoming = true },
            cancellationToken: TestContext.Current.CancellationToken);
        var (off, on) = (Fight(withoutPool, false).WeaponDps!.Mean, Fight(withoutPool, true).WeaponDps!.Mean);
        // The setting raises every Rifle shot; the pool, a share of them, and the setting changes nothing in the driven fight.
        var driven = Fight(pack, false);
        Assert.InRange(driven.WeaponDps!.Mean, off * 1.001, on * 0.999);
        Assert.Equal(driven.WeaponDps.Mean, Fight(pack, true).WeaponDps!.Mean, 9);
        Assert.InRange(driven.TimedTriggerUptime["aces_eights_empowered_shot"].Fraction, 0.01, 0.99);
        Assert.Contains(driven.Limitations, note => note.Contains("keeps a pool of empowered hits", StringComparison.Ordinal));
        // An SMG alone never fills the pool: the driven fight is the setting off's.
        var smg = Fight(pack, true, "primary_weapon_converted_smg_9");
        Assert.Equal(0, smg.TimedTriggerUptime.GetValueOrDefault(DeadMansHandRow.Key)?.Fraction ?? 0);
        Assert.Equal(Fight(withoutPool, false, "primary_weapon_converted_smg_9").WeaponDps!.Mean, smg.WeaponDps!.Mean, 9);
    }

    [Fact]
    public void ASwappedInSmgTakesNothingFromThePool()
    {
        // The rifle and an SMG in rotation, swapping after each kill: the pool fills from the rifle's hits, and the set's row reads the weapon in
        // hand, so the SMG's shots aren't raised while it holds (the owner's call). Without the row's weapon condition they would be.
        var pack = CommittedPack();
        var withoutPool = WithoutPool(pack.Pack);
        var anyWeapon = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack.Pack with
        {
            Sets = [.. pack.Pack.Sets.Select(set => set.ID != "gear_set_aces_eights" ? set : set with
            {
                Bonuses = [.. set.Bonuses.Select(row => row with { Modifiers = [.. row.Modifiers.Select(modifier => modifier.RequiresContext?.ContainsKey(DeadMansHandRow.Key) == true ? modifier with { When = "" } : modifier)] })]
            })]
        }).Compiled);
        var build = SetBuild(pack.Pack, "gear_set_aces_eights", 4, "primary_weapon_acr_ss").WithEquipment("secondary_weapon", "secondary_weapon_converted_smg_9");
        var context = Context.Add("enemy_target", "6").Add("enemy_difficulty", "1").Add("practical_hit_rate", "90").Add("enemy_hit_rate", "0");
        (double Smg, double On) Fight(CompiledPackExpressions rules)
        {
            var result = DummyWeaponSimulator.RunAgainstTargets(rules, build, context,
                new()
                {
                    Duration = 60,
                    Mode = SimulationMode.Random,
                    Iterations = 1,
                    Seed = 1,
                    DriveSimpleBuffs = true,
                    IncludeIncoming = true,
                    CaptureFirstFightEvents = true,
                    Rotation = new("secondary_weapon", WeaponSwapMode.AfterKill)
                }, cancellationToken: TestContext.Current.CancellationToken);
            // Per shot: the rifle's faster kills bring more swaps, so more SMG shots, whatever the pool does to them. A shot's damage is its roll's
            // (crits, headshots), so the median.
            var smg = result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot && e.WeaponSlot == "secondary_weapon").Select(e => e.Damage).Order().ToArray();
            return (smg[smg.Length / 2],
                result.TimedTriggerUptime.GetValueOrDefault(DeadMansHandRow.Key)?.Fraction ?? 0);
        }
        var (plain, driven, raised) = (Fight(withoutPool), Fight(pack), Fight(anyWeapon));
        Assert.True(driven.On > 0.05, $"the pool held {driven.On} of the fight");
        Assert.Equal(plain.Smg, driven.Smg, 6);
        Assert.Equal(1.75, raised.Smg / driven.Smg, 6);
    }
}
