using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>ADR 0049, stage 3a: the open cover cycle, where the player leaves cover to shoot and the fight starts behind cover.</summary>
public sealed partial class IncomingFightTests
{
    private static DummyFightOptions Open(double open, double cover) =>
        Options with { DriveSimpleBuffs = true, OpenSeconds = open, CoverSeconds = cover };

    [Fact]
    public void TheOpenCycleStartsBehindCoverAndShootsInTheOpen()
    {
        // A shot a second, 10 rounds, 2 s reloads; 2 s behind cover, then 2.5 s in the open. Nothing fires until 2 s; shots at 2, 3 and 4;
        // cover at 4.5 reloads the part-used magazine; shots at 6.5, 7.5 and 8.5; cover at 9 reloads again. The full magazine at the
        // start isn't reloaded.
        var fixture = Fixture(changes: [("character_health", "1000")]);
        var result = Run(fixture, Open(2.5, 2) with { Duration = 10, IncludeIncoming = false });
        Assert.Equal(new[] { 2, 3, 4, 6.5, 7.5, 8.5 }, result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot).Select(e => e.Time));
        Assert.Equal(new[] { 4.5, 9 }, result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.ReloadStarted).Select(e => e.Time));
        // Behind cover 0 to 2, 4.5 to 6.5 and 9 to 10: half the fight.
        Assert.Contains(result.Limitations, note => note.StartsWith(
            "Assumed cover cycle, leaving cover to shoot: 2 s behind cover, then 2.5 s in the open (50% of this fight behind cover), starting behind cover, so no shot lands in the first 2 s",
            StringComparison.Ordinal));
    }

    [Fact]
    public void TheOpenCycleHoldsReloadsToo()
    {
        // Five rounds: shots at 2, 3, 4, 6.5 and 7.5 s empty the magazine, and only then, at 8.5 s, does it reload, to 10.5 s, behind cover until 11 s.
        var result = Run(Fixture(changes: [("character_health", "1000"), ("equipped_weapon_magazine_size", "5")]),
            Open(2.5, 2) with { Duration = 12, IncludeIncoming = false, HoldReload = true });
        Assert.Equal(new[] { 2, 3, 4, 6.5, 7.5, 11 }, result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot).Select(e => e.Time));
        Assert.Equal(new[] { 8.5 }, result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.ReloadStarted).Select(e => e.Time));
    }

    [Theory]
    [InlineData(1, "100%")] // Ends behind cover.
    [InlineData(2, "100%")] // Ends as the open phase starts.
    [InlineData(3, "66.7%")] // Ends mid-open.
    [InlineData(4, "50%")] // A whole cycle.
    [InlineData(6, "66.7%")] // A whole cycle, then a whole cover phase.
    public void TheOpenCyclesShareBehindCoverIsThisFights(double duration, string share)
    {
        var result = Run(Fixture(changes: [("character_health", "1000")]), Open(2, 2) with { Duration = duration, IncludeIncoming = false });
        Assert.Contains(result.Limitations, note => note.StartsWith(
            $"Assumed cover cycle, leaving cover to shoot: 2 s behind cover, then 2 s in the open ({share} of this fight behind cover)", StringComparison.Ordinal));
    }

    [Fact]
    public void InTheOpenEnemyFireLandsAtItsNormalChance()
    {
        // 1.5 s behind cover, then 2 s in the open: the attempt at 1 s is blocked, and those in the open land (the next target's cadence
        // from 1.75 s), though a peek hit share of 0 is set (it isn't used, and the note says so).
        var result = Run(CadenceFixture(), Open(2, 1.5) with { Duration = 3, TargetSequence = [1, 2], PeekHitShare = 0 });
        Assert.Equal(new[] { 1.0 }, result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.EnemyShotBlocked).Select(e => e.Time));
        Assert.Equal(new[] { 1.75, 2.25, 2.75 }, result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.EnemyHit).Select(e => e.Time));
        Assert.Contains(result.Limitations, note => note.Contains("in the open lands at its normal chance. The player doesn't peek, so the hit chance while peeking isn't used", StringComparison.Ordinal));
        // Under enemy fire the open cycle needs no peek hit share.
        Run(CadenceFixture(), Open(2, 1.5) with { Duration = 3 });
    }

    [Theory]
    [InlineData(0.1, 0.3)]
    [InlineData(0.3, 0.1)]
    [InlineData(0.7, 1.1)]
    public void ShortOpenPhasesShootOnlyInTheOpen(double open, double cover)
    {
        // Phases of 0.1 s steps: the first shot comes as the first stay in cover ends, and none behind cover.
        var cycle = new CoverCycle(open, cover, open: true);
        var result = Run(Fixture(changes: [("character_health", "1000"), ("equipped_weapon_reload_time", "0.1")]), Open(open, cover) with { Duration = 5, IncludeIncoming = false });
        var shots = result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot).Select(e => e.Time).ToArray();
        Assert.Equal(cover, shots[0], 9);
        Assert.All(shots, time => Assert.False(cycle.Behind(time), $"a shot at {time}"));
    }

    [Fact]
    public void TheOpenCycleTakesItsTimesTogetherAndNotWithAPeek()
    {
        var fixture = Fixture();
        Assert.Throws<ArgumentException>(() => Run(fixture, Options with { DriveSimpleBuffs = true, OpenSeconds = 2 }));
        Assert.Throws<ArgumentException>(() => Run(fixture, Options with { DriveSimpleBuffs = true, OpenSeconds = 2, PeekSeconds = 2, CoverSeconds = 1, PeekHitShare = 1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Run(fixture, Options with { DriveSimpleBuffs = true, OpenSeconds = 61, CoverSeconds = 1 }));
        Assert.Equal("cover-cycle-unsupported", Assert.Throws<SimulationException>(() => Run(fixture, Options with { OpenSeconds = 2, CoverSeconds = 1 })).Code);
    }
}

public sealed class OpenCoverCycleTests : FightTests
{
    [Fact]
    public void InTheOpenCycleCoverReachesReloadsButNoShot()
    {
        // ADR 0049: in_cover is on behind cover and off in the open. Braced's weapon handling shortens the reloads behind cover; Composure's
        // damage reaches no shot, all fired in the open. A user's in_cover is set aside.
        var pack = CommittedPack();
        BuildSnapshot With(string talent)
        {
            var item = pack.Pack.Items.First(entry => entry.TalentSlots.Any(slot => slot.Choices.Contains(talent)));
            var slot = item.TalentSlots.First(entry => entry.Choices.Contains(talent));
            return Equip(pack.Pack, "primary_weapon_acr").WithEquipment(item.Slot, item.ID).WithTalentSelection(item.Slot, slot.ID, talent);
        }
        DummyFightResult Fight(BuildSnapshot build, bool open = true) => DummyWeaponSimulator.RunAgainstTargets(pack, build,
            Context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon").Add("enemy_target", "6").Add("enemy_difficulty", "4").Add("in_cover", "true"),
            new()
            {
                Duration = 30,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = 1,
                DriveSimpleBuffs = true,
                CaptureFirstFightEvents = true,
                OpenSeconds = open ? 2 : null,
                PeekSeconds = open ? null : 2,
                CoverSeconds = 3
            },
            cancellationToken: TestContext.Current.CancellationToken);
        // 2 s in the open don't empty the ACR, so each reload starts as cover does (the first 3 s of each 5 s cycle).
        static double Reload(DummyFightResult result)
        {
            var start = result.FirstFightEvents.First(e => e.Kind == DummyEventKind.ReloadStarted).Time;
            Assert.True(start % 5 < 3, $"a reload at {start}");
            return result.FirstFightEvents.First(e => e.Kind == DummyEventKind.ReloadCompleted).Time - start;
        }
        static double MedianShot(DummyFightResult result)
        {
            var shots = result.FirstFightEvents.Where(e => e.Kind == DummyEventKind.Shot).Select(e => e.Damage).Order().ToArray();
            return shots[shots.Length / 2];
        }
        var plain = Fight(Equip(pack.Pack, "primary_weapon_acr"));
        var braced = Fight(With("gear_talent_braced"));
        Assert.True(Reload(braced) < Reload(plain) - 0.1, $"{Reload(braced)} against {Reload(plain)}");
        Assert.Equal(MedianShot(plain), MedianShot(Fight(With("gear_talent_composure"))), 6);
        // In the peek cycle every shot is from cover, so Composure raises them.
        Assert.True(MedianShot(Fight(With("gear_talent_composure"), open: false)) > MedianShot(Fight(Equip(pack.Pack, "primary_weapon_acr"), open: false)) * 1.05);
        Assert.Contains(plain.Limitations, note => note.Contains("In cover only behind it", StringComparison.Ordinal));
    }

    [Fact]
    public void InTheOpenCycleARotationsReloadAtTheCoverBoundaryTakesCover()
    {
        // Two rifles swapping after kills, 2.7 s in the open and 3 s behind cover: the ACR empties as cover starts, so its reload is decided at
        // its last shot, in the open, and starts at the boundary, behind cover. It takes Braced's handling, as reloads behind cover do.
        var pack = CommittedPack();
        var talent = "gear_talent_braced";
        var item = pack.Pack.Items.First(entry => entry.TalentSlots.Any(slot => slot.Choices.Contains(talent)));
        var slot = item.TalentSlots.First(entry => entry.Choices.Contains(talent));
        var plain = Equip(pack.Pack, "primary_weapon_acr").WithEquipment("secondary_weapon", "secondary_weapon_acr");
        var braced = plain.WithEquipment(item.Slot, item.ID).WithTalentSelection(item.Slot, slot.ID, talent);
        double[] CoverReloads(BuildSnapshot build)
        {
            var result = DummyWeaponSimulator.RunAgainstTargets(pack, build,
                Context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon").Add("enemy_target", "6").Add("enemy_difficulty", "4"),
                new()
                {
                    Duration = 60,
                    Mode = SimulationMode.Random,
                    Iterations = 1,
                    Seed = 1,
                    DriveSimpleBuffs = true,
                    CaptureFirstFightEvents = true,
                    OpenSeconds = 2.7,
                    CoverSeconds = 3,
                    Rotation = new("secondary_weapon", WeaponSwapMode.AfterKill)
                },
                cancellationToken: TestContext.Current.CancellationToken);
            var cycle = new CoverCycle(2.7, 3, open: true);
            var events = result.FirstFightEvents;
            // Each reload starting as a cover phase does, timed to its completion with the same weapon.
            return [.. events.Where(e => e.Kind == DummyEventKind.ReloadStarted && Math.Abs(e.Time - cycle.CoverStart(cycle.Index(e.Time))) < 1e-9)
                .Select(start => events.First(end => end.Kind == DummyEventKind.ReloadCompleted && end.WeaponSlot == start.WeaponSlot && end.Time > start.Time).Time - start.Time)];
        }
        var (without, with) = (CoverReloads(plain), CoverReloads(braced));
        Assert.NotEmpty(with);
        Assert.True(with.Max() < without.Min() - 0.1, $"{string.Join(", ", with)} against {string.Join(", ", without)}");
    }

    [Fact]
    public void AMoveDuringAReloadWaitsForNoShot()
    {
        // Protected Reload (reload_end) with the committed pack, the fight moving between cover and the open every few seconds. A fight
        // without enemy fire ran each reload through in one go, past the moves due during it, and ended with an error. It's the same fight
        // as one with enemies that never hit.
        var pack = CommittedPack();
        var item = pack.Pack.Items.First(entry => entry.TalentSlots.Any(slot => slot.Choices.Contains("gear_talent_protected_reload")));
        var slot = item.TalentSlots.Single(entry => entry.Choices.Contains("gear_talent_protected_reload"));
        var build = Equip(pack.Pack, "primary_weapon_acr").WithEquipment(item.Slot, item.ID).WithTalentSelection(item.Slot, slot.ID, "gear_talent_protected_reload");
        DummyFightResult Fight(bool fire) => DummyWeaponSimulator.RunAgainstTargets(pack, build,
            Context.SetItem(GamePack.WeaponSlotSelector, "primary_weapon").Add("enemy_target", "6").Add("enemy_difficulty", "4").Add("enemy_hit_rate", "0"),
            new()
            {
                Duration = 60,
                Mode = SimulationMode.Random,
                Iterations = 3,
                Seed = 1,
                DriveSimpleBuffs = true,
                IncludeIncoming = fire,
                CaptureFirstFightEvents = true,
                OpenSeconds = 4,
                CoverSeconds = 0.7
            },
            cancellationToken: TestContext.Current.CancellationToken);
        var (without, with) = (Fight(false), Fight(true));
        Assert.True(without.Reloads > 0);
        Assert.Equal((with.Reloads, with.ShotsFired, with.WeaponDps), (without.Reloads, without.ShotsFired, without.WeaponDps));
        Assert.Equal(with.TimedTriggerUptime.OrderBy(pair => pair.Key), without.TimedTriggerUptime.OrderBy(pair => pair.Key));
    }
}
