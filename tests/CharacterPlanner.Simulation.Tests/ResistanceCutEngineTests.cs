using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0071's resistance cut on a hit (<c>hitResistanceCuts</c>, Primer Rounds), on Amalgam's fixture: an ACR whose every landed pellet would put
/// a 1 s blind on, each success starting 5 s without draws. The committed pack has no cut rows yet, so these add one, with a test stat for the cut.
/// </summary>
public sealed class ResistanceCutEngineTests : FightTests
{
    private static CompiledPackExpressions ResistanceCutPack(string cut, string status = "blinded", double seconds = 5, double every = 5, double duration = 1)
    {
        var amalgam = HitStatusPack("1", every, (status, duration)).Pack;
        var changed = amalgam with
        {
            Stats = [.. amalgam.Stats, new() { ID = "test_resistance_cut", Name = "Test resistance cut", Formula = cut }],
            Simulation = amalgam.Simulation with
            {
                HitResistanceCuts = [new() { Talent = "weapon_talent_primer_rounds", Status = status, Cut = "test_resistance_cut", Seconds = seconds }]
            }
        };
        Assert.DoesNotContain(PackValidator.Validate(changed).Diagnostics, diagnostic => diagnostic.Severity == "error");
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
    }

    [Fact]
    public void AStatusPutOnWhileTheCutHoldsLastsLonger()
    {
        // Six blinds in 30 s. The first goes on with the first hit, before that hit's cut, so it lasts 1 s; every hit after renews the 5 s cut,
        // so the other five last 1.5 s each.
        var cut = AmalgamFight(ResistanceCutPack("0.5"));
        Assert.Equal(1 + 5 * 1.5, Uptime(cut, "blinded"));
        Assert.Contains(cut.Limitations, note => note.Contains("Primer Rounds cuts the resistance to blinded", StringComparison.Ordinal));
        // A cut of 0 is no cut: the row plays nothing and isn't named.
        var none = AmalgamFight(ResistanceCutPack("0"));
        Assert.Equal(6, Uptime(none, "blinded"));
        Assert.DoesNotContain(none.Limitations, note => note.Contains("Primer Rounds", StringComparison.Ordinal));
        // The shots don't move.
        Assert.Equal(none.WeaponDps.Mean, cut.WeaponDps.Mean);
    }

    [Fact]
    public void ACutLapsesAfterItsSecondsAndReachesOnlyItsStatus()
    {
        // A cut lasting 0.01 s has lapsed by the next success 5 s on: nothing lengthens.
        Assert.Equal(6, Uptime(AmalgamFight(ResistanceCutPack("0.5", seconds: 0.01)), "blinded"));
        // A cut to another status leaves the blinds alone.
        var other = ResistanceCutPack("0.5");
        var burningCut = other.Pack with
        {
            Simulation = other.Pack.Simulation with { HitResistanceCuts = [other.Pack.Simulation.HitResistanceCuts[0] with { Status = "burning" }] }
        };
        var compiled = Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(burningCut).Compiled);
        Assert.Equal(6, Uptime(AmalgamFight(compiled), "blinded"));
    }

    [Fact]
    public void ARefreshExtendsByTheFactorItsStatusStartedWith()
    {
        var statuses = new StatusTriggerState(CommittedPack(), []);
        // A 4 s blind from 0, then a cut from 1 s to 10 s: a refresh at 2 s keeps the factor of 1 it started with, to 6 s, not 8 s.
        Assert.True(statuses.ApplyDirect("blinded", 4, 0, 1));
        statuses.CutResistance("blinded", 0.5, 10);
        Assert.True(statuses.ApplyDirect("blinded", 4, 2, 1));
        Assert.Equal(6, statuses.Application("blinded")!.Value.Until);
        // One starting at 20 s under a cut lasting to 24 s takes 1.5, to 26 s, and its refresh at 25 s, the cut gone, keeps it: to 31 s.
        statuses.CutResistance("blinded", 0.5, 24);
        Assert.True(statuses.ApplyDirect("blinded", 4, 20, 1));
        Assert.Equal(26, statuses.Application("blinded")!.Value.Until);
        Assert.True(statuses.ApplyDirect("blinded", 4, 25, 1));
        Assert.Equal(31, statuses.Application("blinded")!.Value.Until);
        // A copy whose length is already scaled takes no cut.
        statuses.CutResistance("blinded", 0.5, 100);
        Assert.True(statuses.ApplyDirect("blinded", 2, 40, 1, scale: false));
        Assert.Equal(42, statuses.Application("blinded")!.Value.Until);
    }

    [Fact]
    public void ABurnPutOnWhileTheCutHoldsTicksLonger()
    {
        // A 2 s burn every 5 s: the first 2 s, the five after 3 s each, and their ticks follow.
        var plain = AmalgamFight(ResistanceCutPack("0", "burning", duration: 2));
        var cut = AmalgamFight(ResistanceCutPack("0.5", "burning", duration: 2));
        Assert.Equal(12, Uptime(plain, "burning"));
        Assert.Equal(2 + 5 * 3, Uptime(cut, "burning"));
        Assert.True(cut.StatusDps!.Mean > plain.StatusDps!.Mean * 1.3, $"{cut.StatusDps.Mean} against {plain.StatusDps.Mean}");
    }

    [Fact]
    public void AnUndrivenFightPlaysNoCut()
    {
        var fight = AmalgamFight(ResistanceCutPack("0.5"), driven: false);
        Assert.Equal(0, Uptime(fight, "blinded"));
        Assert.DoesNotContain(fight.Limitations, note => note.Contains("Primer Rounds", StringComparison.Ordinal));
    }

    [Fact]
    public void ACutOutsideItsRangeIsRefused()
    {
        var error = Assert.Throws<SimulationException>(() => AmalgamFight(ResistanceCutPack("11")));
        Assert.Equal("weapon-stat-invalid", error.Code);
        Assert.Equal("weapon-stat-invalid", Assert.Throws<SimulationException>(() => AmalgamFight(ResistanceCutPack("-0.1"))).Code);
    }
}
