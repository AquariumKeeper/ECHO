using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>ADR 0077 stage 4: blasts around other enemies from a grenade's burst (Fireworks Show).</summary>
public sealed class GrenadeFireworksTests : FightTests
{
    private const string FireworksShow = "gear_talent_fireworks_show";

    private static SimGrenadeFireworks FireworksRow(double within = 20) => new()
    {
        Talent = FireworksShow,
        Grenades = ["test_concussion"],
        Hits = 6,
        Others = 2,
        Within = within,
        DelayFrom = 0.5,
        DelayTo = 1.5
    };

    // The test grenade's pack with these rows of blasts, refills, and rules.
    private static CompiledPackExpressions FireworksPack(string damage, SimGrenadeFireworks[] fireworks, SimGrenadeRefill[] refills, params SimTriggerDefinition[] rules)
    {
        var pack = GrenadeEventPack(damage, rules).Pack;
        pack = pack with
        {
            Simulation = pack.Simulation with
            {
                Grenades = [.. pack.Simulation.Grenades, GrenadeRow() with { Id = "test_other", Name = "Other Grenade" }],
                GrenadeFireworks = [.. fireworks],
                GrenadeRefills = [.. refills]
            }
        };
        Assert.DoesNotContain(PackValidator.Validate(pack).Diagnostics, d => d.Severity == "error");
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack).Compiled);
    }

    // The ACR whose shots all miss, with these gear talents, throwing the test grenade among enemies this far apart.
    private static DummyFightResult FireworksFight(CompiledPackExpressions pack, string[] talents, int? enemies = 5, double spacing = 5, ulong seed = 1)
    {
        var build = Equip(pack.Pack, "primary_weapon_acr");
        foreach (var talent in talents) { build = WithTalent(pack.Pack, build, talent); }
        return DummyWeaponSimulator.RunAgainstTargets(pack, build,
            Context.Add("enemy_target", "6").Add("enemy_difficulty", "4").Add("practical_hit_rate", "0").Add("enemy_hit_rate", "0"),
            new()
            {
                DriveSimpleBuffs = true,
                IncludeIncoming = true,
                Duration = 20,
                Mode = SimulationMode.Random,
                Iterations = 1,
                Seed = seed,
                CaptureFirstFightEvents = true,
                Grenade = "test_concussion",
                EnemiesAtOnce = enemies,
                EnemySpacing = enemies is null ? null : spacing
            },
            cancellationToken: TestContext.Current.CancellationToken);
    }

    private static DummyEvent[] Kind(DummyFightResult result, DummyEventKind kind) => [.. result.FirstFightEvents.Where(entry => entry.Kind == kind)];

    [Fact]
    public void EachEnemyABurstCatchesSetsOffBlastsAroundTwoOthers()
    {
        // Five enemies 5 m apart: each 3 m burst catches the enemy being shot alone, and two of the four others within 20 m take a blast.
        var pack = FireworksPack("100000", [FireworksRow()], []);
        var result = FireworksFight(pack, [FireworksShow]);
        var bursts = Kind(result, DummyEventKind.GrenadeHit);
        var blasts = Kind(result, DummyEventKind.FireworkBlast);
        Assert.Equal(3, bursts.Length);
        Assert.Equal(6, blasts.Length);
        foreach (var burst in bursts)
        {
            var after = blasts.Where(blast => blast.Time >= burst.Time + 0.5 - 1e-9 && blast.Time <= burst.Time + 1.5 + 1e-9).ToArray();
            Assert.Equal(2, after.Length);
            // Each explodes for the burst's full damage at its centre, whatever its distance from the burst; its neighbours stand out of its reach.
            Assert.All(after, blast => Assert.Equal(burst.Damage, blast.Damage, 6));
        }
        // The delays are drawn, not fixed.
        Assert.True(blasts.Select(blast => Math.Round(blast.Time - bursts.Last(burst => burst.Time < blast.Time).Time, 6)).Distinct().Count() > 1);
        Assert.True(result.GrenadeDps!.Mean > FireworksFight(pack, []).GrenadeDps!.Mean);
        Assert.Contains(result.Limitations, note => note.Contains(". Fireworks Show: for each of the first 6 enemies a burst catches, up to 2 living others within 20 m of it that the burst didn't catch, drawn at random and none twice, each explode 0.5 to 1.5 s later if still alive, as the grenade's burst would where they stand, no grenade hit nor a grenade's kill", StringComparison.Ordinal) &&
            !note.Contains("none comes here", StringComparison.Ordinal));
    }

    [Fact]
    public void BlastsGoOnlyToOthersInReachThatTheBurstDidntCatch()
    {
        // Within 6 m only the neighbour 5 m away is in reach: one blast a burst.
        var near = FireworksFight(FireworksPack("100000", [FireworksRow(within: 6)], []), [FireworksShow]);
        Assert.Equal(3, Kind(near, DummyEventKind.FireworkBlast).Length);
        // At 1 m apart, three enemies are all caught by each burst: nobody is left to take a blast.
        var packed = FireworksFight(FireworksPack("100000", [FireworksRow()], []), [FireworksShow], enemies: 3, spacing: 1);
        Assert.Equal(9, Kind(packed, DummyEventKind.GrenadeHit).Length);
        Assert.Empty(Kind(packed, DummyEventKind.FireworkBlast));
        // One enemy at a time has no line: none comes, and the note says so.
        var alone = FireworksFight(FireworksPack("100000", [FireworksRow()], []), [FireworksShow], enemies: null);
        Assert.Empty(Kind(alone, DummyEventKind.FireworkBlast));
        Assert.Contains(alone.Limitations, note => note.Contains("which needs enemies along a line, so none comes here", StringComparison.Ordinal));
        // Without the talent, or from a grenade the row doesn't name, none comes.
        Assert.Empty(Kind(FireworksFight(FireworksPack("100000", [FireworksRow()], []), []), DummyEventKind.FireworkBlast));
        var other = FireworksPack("100000", [FireworksRow() with { Grenades = ["test_other"] }], []);
        Assert.Empty(Kind(FireworksFight(other, [FireworksShow]), DummyEventKind.FireworkBlast));
    }

    [Fact]
    public void ABlastReachesEveryoneNearItsEnemyAsTheBurstWould()
    {
        // Three enemies 2 m apart, the first being shot: a 3 m burst at 0 m catches it and the second (2 m) at 80%, not the third (4 m). The third
        // alone is left to explode, at 4 m: whole on itself and 80% on the second, which the burst also hit.
        var result = FireworksFight(FireworksPack("100000", [FireworksRow()], []), [FireworksShow], enemies: 3, spacing: 2);
        var bursts = Kind(result, DummyEventKind.GrenadeHit).GroupBy(hit => hit.Time).Select(hits => hits.Select(hit => Math.Round(hit.Damage)).ToArray()).ToArray();
        Assert.Equal(3, bursts.Length);
        Assert.All(bursts, hits => Assert.Equal([100000d, 80000], hits));
        // The first enemy the burst caught draws the third, and the second finds nobody left to draw.
        var blasts = Kind(result, DummyEventKind.FireworkBlast).GroupBy(blast => blast.Time).Select(hits => hits.Select(hit => Math.Round(hit.Damage)).ToArray()).ToArray();
        Assert.Equal(3, blasts.Length);
        Assert.All(blasts, hits => Assert.Equal([100000d, 80000], hits));
        // Only the first enemy caught counts with a row's hits of 1; five enemies 2 m apart leave three to draw from, so two explode for one
        // caught, and all three for two, since none is drawn twice (R275).
        int Explosions(int hits) => Kind(FireworksFight(FireworksPack("100000", [FireworksRow() with { Hits = hits }], []), [FireworksShow], spacing: 2), DummyEventKind.FireworkBlast)
            .Select(blast => blast.Time).Distinct().Count();
        Assert.Equal(6, Explosions(1));
        Assert.Equal(9, Explosions(6));
    }

    [Fact]
    public void AnEnemyDeadBeforeItsBlastDoesntExplode()
    {
        // Lethal: four enemies 3 m apart, the burst reaching the first two. The other two are drawn, and the one exploding first kills the other,
        // so one of the two blasts comes, on both.
        var lethal = FireworksFight(FireworksPack("1000000000", [FireworksRow() with { DelayTo = 0.9 }], []), [FireworksShow], enemies: 4, spacing: 3);
        var burst = Kind(lethal, DummyEventKind.GrenadeHit).Min(hit => hit.Time);
        var blasts = Kind(lethal, DummyEventKind.FireworkBlast).Where(blast => blast.Time <= burst + 0.9 + 1e-9).ToArray();
        Assert.Equal(blasts.Length, blasts.Count(blast => Math.Abs(blast.Time - blasts[0].Time) < 1e-9));
        Assert.True(blasts.Length >= 2);
    }

    [Fact]
    public void ABlastIsNoGrenadeHitNorAGrenadesKill()
    {
        // A rule hearing grenade hits on any enemy counts the same with blasts; a refill on a grenade's kill comes only for the bursts' kills.
        var counted = new SimTriggerDefinition { Talent = Hoarder, Key = "test_hits", On = "grenade_hit", Kind = "stacks", Duration = 60, Max = 20, AnyEnemy = true };
        var with = FireworksFight(FireworksPack("100000", [FireworksRow()], [], counted), [FireworksShow, Hoarder]);
        var without = FireworksFight(FireworksPack("100000", [], [], counted), [FireworksShow, Hoarder]);
        Assert.NotEmpty(Kind(with, DummyEventKind.FireworkBlast));
        Assert.Equal(without.TimedTriggerUptime["test_hits"].MeanStacks!.Value, with.TimedTriggerUptime["test_hits"].MeanStacks!.Value, 9);
        // Lethal: each burst kills the enemy being shot, its blasts kill two more, and only the burst's kill gives a grenade back.
        SimGrenadeRefill[] onKill = [new() { Talent = Hoarder, On = SimGrenadeRefill.Kill }];
        var lethal = FireworksFight(FireworksPack("1000000000", [FireworksRow()], onKill), [FireworksShow, Hoarder]);
        var blasts = Kind(lethal, DummyEventKind.FireworkBlast).Select(blast => blast.Time).ToHashSet();
        var bursts = Kind(lethal, DummyEventKind.GrenadeHit).Select(hit => hit.Time).ToHashSet();
        Assert.NotEmpty(blasts);
        var back = Kind(lethal, DummyEventKind.GrenadeRefilled);
        Assert.NotEmpty(back);
        Assert.All(back, refill => Assert.Contains(refill.Time, bursts));
        Assert.True(lethal.Kills > FireworksFight(FireworksPack("1000000000", [], onKill), [Hoarder]).Kills);
    }

    [Fact]
    public void FireworksRowsAreCheckedAndWritten()
    {
        var pack = GrenadePack(GrenadeRow()).Pack;
        var good = pack with { Simulation = pack.Simulation with { GrenadeFireworks = [FireworksRow()] } };
        Assert.Equivalent(FireworksRow(), Assert.Single(PackValidator.Load(PackWriter.Write(good)).Compiled!.Pack.Simulation.GrenadeFireworks), strict: true);
        string[] Errors(params SimGrenadeFireworks[] rows) => [.. PackValidator.Validate(pack with { Simulation = pack.Simulation with { GrenadeFireworks = [.. rows] } })
            .Diagnostics.Where(d => d.Severity == "error").Select(d => d.Path)];
        Assert.Empty(Errors(FireworksRow()));
        Assert.Equal(["simulation.grenadeFireworks[0].talent"], Errors(FireworksRow() with { Talent = "nobody" }));
        Assert.Equal(["simulation.grenadeFireworks[1].talent"], Errors(FireworksRow(), FireworksRow()));
        Assert.Equal(["simulation.grenadeFireworks[0].grenades"], Errors(FireworksRow() with { Grenades = [] }));
        Assert.Equal(["simulation.grenadeFireworks[0].grenades"], Errors(FireworksRow() with { Grenades = ["nothing"] }));
        Assert.Equal(["simulation.grenadeFireworks[0].grenades"], Errors(FireworksRow() with { Grenades = ["test_concussion", "test_concussion"] }));
        Assert.Equal(["simulation.grenadeFireworks[0].hits"], Errors(FireworksRow() with { Hits = 0 }));
        Assert.Equal(["simulation.grenadeFireworks[0].others"], Errors(FireworksRow() with { Others = 11 }));
        Assert.Equal(["simulation.grenadeFireworks[0].within"], Errors(FireworksRow(within: 0)));
        Assert.Equal(["simulation.grenadeFireworks[0].delayFrom"], Errors(FireworksRow() with { DelayFrom = -1 }));
        Assert.Equal(["simulation.grenadeFireworks[0].delayTo"], Errors(FireworksRow() with { DelayTo = 0.4 }));
    }
}
