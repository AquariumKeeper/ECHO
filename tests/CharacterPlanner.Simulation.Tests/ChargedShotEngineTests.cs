using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0071's charged shot (<c>chargedShots</c>, Electromagnetic Accelerator), on the committed pack's ACR with no talents: each shot held for
/// the row's seconds after the weapon's cycle, and dealing (1 + bonus) times its damage. The committed pack has no charged shot rows yet, so
/// these add one, with a test stat for the bonus.
/// </summary>
public sealed class ChargedShotEngineTests : FightTests
{
    private static CompiledPackExpressions ChargedShotPack(string bonus, double seconds = 2)
    {
        var pack = CommittedPack().Pack;
        var changed = pack with
        {
            Stats = [.. pack.Stats, new() { ID = "test_charge_bonus", Name = "Test charge bonus", Formula = bonus }],
            Simulation = pack.Simulation with
            {
                ChargedShots = [new() { Talent = "weapon_talent_electromagnetic_accelerator", Bonus = "test_charge_bonus", Seconds = seconds }]
            }
        };
        Assert.DoesNotContain(PackValidator.Validate(changed).Diagnostics, diagnostic => diagnostic.Severity == "error");
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
    }

    private static DummyEvent[] ShotEvents(DummyFightResult result) => [.. result.FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.Shot)];

    [Fact]
    public void AChargedShotComesLaterAndDealsItsBonus()
    {
        var plain = AugmentRowsFight(ChargedShotPack("0"));
        var charged = AugmentRowsFight(ChargedShotPack("1"));
        var plainShots = ShotEvents(plain);
        var chargedShots = ShotEvents(charged);
        // The first shot comes at once; each after it within the magazine comes 2 s later than the weapon's cycle alone would fire it.
        Assert.Equal(plainShots[0].Time, chargedShots[0].Time);
        Assert.Equal(plainShots[1].Time - plainShots[0].Time + 2, chargedShots[1].Time - chargedShots[0].Time, 9);
        Assert.True(chargedShots.Length < plainShots.Length / 2, $"{chargedShots.Length} shots against {plainShots.Length}");
        // Each shot draws as before and deals twice its damage.
        for (var i = 0; i < chargedShots.Length; i++) { Assert.Equal(2 * plainShots[i].Damage, chargedShots[i].Damage, 6); }
        Assert.Contains(charged.Limitations, note => note.Contains("Electromagnetic Accelerator: each shot is taken as held for the full 2 s charge", StringComparison.Ordinal));
        // A bonus of 0 is no charge: the row plays nothing and isn't named.
        Assert.Equal(plainShots, ShotEvents(AugmentRowsFight(AugmentRowsPack())));
        Assert.DoesNotContain(plain.Limitations, note => note.Contains("Electromagnetic Accelerator", StringComparison.Ordinal));
    }

    [Fact]
    public void AChargeHeldLongerSpacesTheShotsFurther()
    {
        var plainShots = ShotEvents(AugmentRowsFight(ChargedShotPack("0")));
        var held = ShotEvents(AugmentRowsFight(ChargedShotPack("0.5", seconds: 5)));
        Assert.Equal(plainShots[1].Time - plainShots[0].Time + 5, held[1].Time - held[0].Time, 9);
        Assert.Equal(1.5 * plainShots[0].Damage, held[0].Damage, 6);
    }

    [Fact]
    public void TheHoldAlsoFollowsTheLastShotBeforeAReload()
    {
        // Over 120 s the ACR reloads in both fights; the widest gap between shots is the reload's, and the hold after the magazine's last shot
        // widens it by 2 s, so the first shot after the reload comes at once.
        static double Widest(DummyEvent[] shots) => shots.Zip(shots.Skip(1), (a, b) => b.Time - a.Time).Max();
        var plain = ShotEvents(AugmentRowsFight(ChargedShotPack("0"), duration: 120));
        var charged = ShotEvents(AugmentRowsFight(ChargedShotPack("1"), duration: 120));
        Assert.True(Widest(plain) > plain[1].Time - plain[0].Time + 1, "the plain fight reloads");
        Assert.Equal(Widest(plain) + 2, Widest(charged), 9);
    }

    [Fact]
    public void AnUndrivenFightPlaysNoCharge()
    {
        var plain = AugmentRowsFight(AugmentRowsPack(), driven: false);
        var fight = AugmentRowsFight(ChargedShotPack("1"), driven: false);
        Assert.Equal(ShotEvents(plain), ShotEvents(fight));
        Assert.DoesNotContain(fight.Limitations, note => note.Contains("Electromagnetic Accelerator", StringComparison.Ordinal));
    }

    [Fact]
    public void AChargeBonusOutsideItsRangeIsRefused()
    {
        Assert.Equal("weapon-stat-invalid", Assert.Throws<SimulationException>(() => AugmentRowsFight(ChargedShotPack("11"))).Code);
        Assert.Equal("weapon-stat-invalid", Assert.Throws<SimulationException>(() => AugmentRowsFight(ChargedShotPack("-0.1"))).Code);
    }
}
