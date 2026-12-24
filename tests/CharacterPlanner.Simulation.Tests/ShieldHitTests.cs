using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0058 stage 3a: each enemy hit the raised shield takes with damage above 0, the breaking one too, is a <c>shield_hit</c> (Protector).
/// A fight without the shield never sends one: the key holds off and the result names the talent, with no step-aside (the owner's call).
/// </summary>
public sealed partial class IncomingFightTests
{
    private static SimTriggerDefinition ShieldHitBuff(bool noRenew = true, double duration = 3) => Buff("shield_hit") with { Duration = duration, NoRenew = noRenew };

    [Fact]
    public void EachHitOnTheShieldIsAShieldHit()
    {
        // A 20-point shield takes the enemy's 10-point hits at 1 s and 2 s, breaking on the second, and is back at 4 s for the next.
        // Protector's shape: 3 s, and a hit while it runs does nothing. So 1 s to 4 s, then again from the hit at 4 s to the fight's end.
        var options = Options with { Duration = 4.5, IncludeShield = true, DriveSimpleBuffs = true };
        var held = Run(ShieldFixture(rule: ShieldHitBuff()), options);
        Assert.Equal(new[] { 1d, 2, 4 }, held.FirstFightEvents.Where(e => e.Kind == DummyEventKind.ShieldHit).Select(e => e.Time));
        Assert.Equal(3.5, held.TimedTriggerUptime["buff"].Seconds, 9);
        // Renewing, the hit at 2 s would carry it to 5 s: the same uptime only by the fight's end, so check the shots' damage instead.
        // The buff adds 10 to each shot: shots at 0..4 s, the first before any hit.
        Assert.Equal(new[] { 10d, 20, 20, 20, 20 }, held.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot).Select(e => e.Damage));
    }

    [Fact]
    public void TheBreakingHitIsAShieldHit()
    {
        // A 5-point shield breaks on the first hit, at 1 s: that hit still starts the buff (the shot at 1 s comes after it), and nothing
        // reaches the player.
        var result = Run(ShieldFixture(capacity: "5", cooldown: "10", rule: ShieldHitBuff()), Options with { Duration = 2.5, IncludeShield = true, DriveSimpleBuffs = true });
        Assert.Equal(1, result.FirstFightEvents.Single(e => e.Kind == DummyEventKind.ShieldBreak).Time);
        Assert.Equal(new[] { 10d, 20, 20 }, result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot).Select(e => e.Damage));
        Assert.Equal(1.5, result.TimedTriggerUptime["buff"].Seconds, 9);
    }

    [Fact]
    public void ANoRenewShieldHitIgnoresHitsWhileItRuns()
    {
        // A 100-point shield takes a hit each second and never breaks; the buff runs 2.5 s. Without noRenew each hit restarts it, so it holds
        // from 1 s to the end; with it, it runs 1-3.5 s, then 4-6.5 s (the first hit after it ends), then 7-9.5 s.
        var options = Options with { Duration = 10, IncludeShield = true, DriveSimpleBuffs = true };
        Assert.Equal(9, Run(ShieldFixture(capacity: "100", rule: ShieldHitBuff(noRenew: false, duration: 2.5)), options).TimedTriggerUptime["buff"].Seconds, 9);
        Assert.Equal(7.5, Run(ShieldFixture(capacity: "100", rule: ShieldHitBuff(duration: 2.5)), options).TimedTriggerUptime["buff"].Seconds, 9);
    }

    [Fact]
    public void AShieldHitsBonusArmorFollowsTheState()
    {
        // Protector's shape: the key gates bonus_armor_percent, so its start at the shield's first hit (1 s) adds the rise, half of the 10
        // max armor (ADR 0020). The hit at 2 s, while it runs, adds nothing; its restart at the hit at 4 s adds it again.
        var fixture = ShieldFixture(rule: ShieldHitBuff(), modifier: "bonus_armor_percent", bonus: 0.5, changes: [("bonus_armor_percent", "0"), ("estimated_bonus_armor", "character_armor * bonus_armor_percent")]);
        var result = Run(fixture, Options with { Duration = 4.5, IncludeShield = true, DriveSimpleBuffs = true });
        Assert.Equal(new[] { (1d, 5d), (4d, 5d) }, result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.BonusArmorGranted).Select(e => (e.Time, e.Damage)));
    }

    [Fact]
    public void WithoutTheShieldTheKeyHoldsOffAndTheResultSaysSo()
    {
        // No shield in the fight: the rule runs, never fires, and its key holds off, not at the setting.
        var result = Run(Fixture(ShieldHitBuff()), Options with { Duration = 4.5, DriveSimpleBuffs = true });
        Assert.Equal(0, result.TimedTriggerUptime["buff"].Seconds);
        Assert.All(result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot), shot => Assert.Equal(10, shot.Damage));
        Assert.Contains(result.Limitations, note => note.StartsWith("This fight has no shield, so these never react to one being raised, hit or breaking", StringComparison.Ordinal));
    }
}
