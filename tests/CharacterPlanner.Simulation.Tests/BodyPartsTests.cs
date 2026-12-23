using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0074: with a <c>bodyParts</c> row, each body pellet lands on the torso, an arm or a leg, from the arms and legs shares, and a
/// limb pellet deals its multiplier of body damage. A shot sends <c>torso_hit</c>, <c>arm_hit</c> and <c>leg_hit</c> beside
/// <c>body_hit</c>. Without the row every body pellet is a torso pellet.
/// </summary>
public sealed partial class IncomingFightTests
{
    // A shot a second for 10 on the body. Three rules of the talent hear the parts' events for 0.5 s each: "buff" the torso's, "arm"
    // and "leg" the limbs'. The talent's modifier adds nothing, so damage moves only with the parts.
    private static (CompiledPackExpressions Pack, BuildSnapshot Build) PartsFixture(string arms = "0", string legs = "0", string armDamage = "1",
        string legDamage = "1", bool row = true, params (string Id, string Formula)[] changes)
    {
        var (original, _) = Fixture(new() { Talent = "test", Key = "buff", Kind = "buff", On = "torso_hit", Duration = 0.5 }, bonus: 0,
            changes: [("arm_share", arms), ("leg_share", legs), ("arm_damage", armDamage), ("leg_damage", legDamage), ("character_health", "100000"), .. changes]);
        static SimTriggerDefinition Heard(string key, string on) => new() { Talent = "test", Key = key, Kind = "buff", On = on, Duration = 0.5 };
        return Recompile(original.Pack with
        {
            Selectors = [.. original.Pack.Selectors, new() { ID = "arm", Name = "Arm", Values = ["true"] }, new() { ID = "leg", Name = "Leg", Values = ["true"] }],
            Simulation = original.Pack.Simulation with
            {
                Triggers = [.. original.Pack.Simulation.Triggers, Heard("arm", "arm_hit"), Heard("leg", "leg_hit")],
                BodyParts = row ? new() { ArmShare = "arm_share", LegShare = "leg_share", ArmDamage = "arm_damage", LegDamage = "leg_damage" } : null
            }
        });
    }

    private static DummyFightOptions PartsOptions => Options with { Duration = 4.5, DriveSimpleBuffs = true };

    private static double Up(DummyFightResult result, string key) => result.TimedTriggerUptime.TryGetValue(key, out var uptime) ? uptime.Seconds : 0;

    [Fact]
    public void WithoutTheRowEveryBodyPelletIsATorsoPellet()
    {
        // Five shots, each heard on the torso for 0.5 s; no limb's event comes.
        var result = Run(PartsFixture(arms: "1", row: false), PartsOptions);
        Assert.Equal(2.5, Up(result, "buff"), 9);
        Assert.Equal(0, Up(result, "arm"));
        Assert.Equal(0, Up(result, "leg"));
    }

    [Fact]
    public void AllTorsoSharesLeaveTheFightAsItWas()
    {
        var plain = Run(PartsFixture(row: false), PartsOptions);
        var result = Run(PartsFixture(armDamage: "0.85", legDamage: "0.5"), PartsOptions);
        Assert.Equal(plain.WeaponDps, result.WeaponDps);
        Assert.Equal(2.5, Up(result, "buff"), 9);
        Assert.Equal(0, Up(result, "arm") + Up(result, "leg"));
    }

    [Theory]
    [InlineData("1", "0", "arm", 0.85)]
    [InlineData("0", "1", "leg", 0.5)]
    public void ALimbPelletDealsItsMultiplierOfBodyDamage(string arms, string legs, string heard, double factor)
    {
        var plain = Run(PartsFixture(row: false), PartsOptions);
        var result = Run(PartsFixture(arms, legs, armDamage: "0.85", legDamage: "0.5"), PartsOptions);
        Assert.Equal(plain.WeaponDps!.Mean * factor, result.WeaponDps!.Mean, 9);
        Assert.Equal(2.5, Up(result, heard), 9);
        Assert.Equal(0, Up(result, "buff"));
    }

    [Fact]
    public void ACriticalLimbPelletDealsItsMultiplierOfCriticalDamage()
    {
        (string, string)[] crits = [("effective_critical_hit_chance", "1"), ("equipped_weapon_critical_damage", "20")];
        var plain = Run(PartsFixture(row: false, changes: crits), PartsOptions);
        var result = Run(PartsFixture("1", armDamage: "0.85", changes: crits), PartsOptions);
        Assert.Equal(plain.WeaponDps!.Mean * 0.85, result.WeaponDps!.Mean, 9);
    }

    [Fact]
    public void AHeadshotLandsOnNoBodyPart()
    {
        var result = Run(PartsFixture("0.5", "0.5", changes: [("practical_headshot_fraction", "1")]), PartsOptions);
        Assert.Equal(0, Up(result, "buff") + Up(result, "arm") + Up(result, "leg"));
    }

    [Fact]
    public void ThePartsDrawOnTheirOwnStream()
    {
        // Misses, headshots and critical hits by chance, over 20 pellets a shot: with multipliers of 1, the parts move no draw, so the
        // damage is the same to the last digit.
        (string, string)[] chances = [("equipped_weapon_pellets", "20"), ("practical_hit_fraction", "0.6"), ("practical_headshot_fraction", "0.3"),
            ("effective_critical_hit_chance", "0.2"), ("equipped_weapon_critical_damage", "15"), ("equipped_weapon_headshot_damage", "17"),
            ("equipped_weapon_critical_headshot_damage", "25")];
        var plain = Run(PartsFixture(row: false, changes: chances), PartsOptions with { Iterations = 20 });
        var result = Run(PartsFixture("0.3", "0.3", changes: chances), PartsOptions with { Iterations = 20 });
        Assert.Equal(plain.WeaponDps, result.WeaponDps);
        // Each part is heard in some shot.
        Assert.True(Up(result, "buff") > 0 && Up(result, "arm") > 0 && Up(result, "leg") > 0);
    }

    [Fact]
    public void ThePartsSharesSetTheirPelletsShares()
    {
        // 1,000 pellets a shot, 30% on the arms at half damage and 20% on the legs at none: a body pellet's mean is 0.5 + 0.15 of its
        // damage.
        (string, string)[] pellets = [("equipped_weapon_pellets", "1000")];
        var plain = Run(PartsFixture(row: false, changes: pellets), PartsOptions with { Iterations = 4 });
        var result = Run(PartsFixture("0.3", "0.2", armDamage: "0.5", legDamage: "0", changes: pellets), PartsOptions with { Iterations = 4 });
        Assert.Equal(0.65, result.WeaponDps!.Mean / plain.WeaponDps!.Mean, 2);
    }

    [Fact]
    public void AnAverageFightTakesThePacksExpectedShot()
    {
        // The pack's formulas blend the parts into the expected shot (the rows' part), so an average fight deals it as it is.
        var average = Options with { Duration = 4.5, Mode = SimulationMode.Average, IncludeIncoming = false };
        var plain = Run(PartsFixture(row: false), average);
        var result = Run(PartsFixture("0.5", "0.5", armDamage: "0.5", legDamage: "0.5"), average);
        Assert.Equal(plain.WeaponDps, result.WeaponDps);
    }

    [Theory]
    [InlineData("0.7", "0.5", "1")]
    [InlineData("-0.1", "0", "1")]
    [InlineData("0", "0", "-1")]
    public void SharesOrMultipliersOutOfRangeAreRefused(string arms, string legs, string armDamage)
    {
        Assert.Equal("weapon-stat-invalid", Assert.Throws<SimulationException>(() => Run(PartsFixture(arms, legs, armDamage), PartsOptions)).Code);
    }

    [Fact]
    public void ABodyPartsRowValidatesAndRoundTrips()
    {
        var (fixture, _) = PartsFixture("0.2", "0.1");
        Assert.DoesNotContain(PackValidator.Validate(fixture.Pack).Diagnostics, d => d.Code.StartsWith("bad-sim", StringComparison.Ordinal) || d.Code == "unknown-stat");
        var read = Assert.IsType<GamePack>(PackReader.Read(PackWriter.Write(fixture.Pack)).Pack);
        Assert.Equal(fixture.Pack.Simulation.BodyParts, read.Simulation.BodyParts);
        // Rules on the parts' events, applying statuses on the hit too, validate.
        var torsoBleed = new SimTriggerDefinition { Talent = "test", Key = "buff", Kind = "status", Status = "bleeding", On = "torso_hit", Duration = 1, ApplyOnHit = true };
        var withStatus = fixture.Pack with { Simulation = fixture.Pack.Simulation with { Triggers = [torsoBleed] } };
        Assert.DoesNotContain(PackValidator.Validate(withStatus).Diagnostics, d => d.Code.StartsWith("bad-sim", StringComparison.Ordinal));
    }

    [Fact]
    public void ABodyPartsRowNamesKnownStatsOnceEach()
    {
        var (fixture, _) = PartsFixture();
        var unknown = fixture.Pack with { Simulation = fixture.Pack.Simulation with { BodyParts = fixture.Pack.Simulation.BodyParts! with { LegDamage = "leg_damages" } } };
        Assert.Contains(PackValidator.Validate(unknown).Diagnostics, d => d.Code == "unknown-stat" && d.Path == "simulation.bodyParts.legDamage");
        var twice = fixture.Pack with { Simulation = fixture.Pack.Simulation with { BodyParts = fixture.Pack.Simulation.BodyParts! with { LegShare = "arm_share" } } };
        Assert.Contains(PackValidator.Validate(twice).Diagnostics, d => d.Code == "bad-sim-body-parts" && d.Path == "simulation.bodyParts.legShare");
    }
}

/// <summary>ADR 0074 with ADR 0036's zones: an average fight's zone hits replace their share of the parts' blend.</summary>
public sealed class BodyPartsTests : FightTests
{
    // The zone pack with a bodyParts row: 30% of body hits on the arms and 20% on the legs, both at half damage, so a body hit's mean is
    // 0.75 of the torso's. The expected shot blends that in, as the rows will.
    private static CompiledPackExpressions PartsZonePack()
    {
        var zones = ZonePack(share: "0.5").Pack;
        const string unblended = "test_unblended_shot";
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(zones with
        {
            Stats = [.. zones.Stats.Select(stat => stat.ID != "equipped_weapon_practical_shot_damage" ? stat : stat with
            {
                Formula = $"{unblended} - practical_hit_fraction * (1 - practical_headshot_fraction) * ((1 - effective_critical_hit_chance) * equipped_weapon_damage" +
                    " + effective_critical_hit_chance * equipped_weapon_critical_damage) * 0.25"
            }),
                new() { ID = unblended, Name = "Unblended", Formula = zones.Stats.Single(stat => stat.ID == "equipped_weapon_practical_shot_damage").Formula },
                new() { ID = "test_arm_share", Name = "Arms", Formula = "0.3" }, new() { ID = "test_leg_share", Name = "Legs", Formula = "0.2" },
                new() { ID = "test_limb_damage", Name = "Limbs", Formula = "0.5" }],
            Simulation = zones.Simulation with
            {
                BodyParts = new() { ArmShare = "test_arm_share", LegShare = "test_leg_share", ArmDamage = "test_limb_damage", LegDamage = "test_limb_damage" }
            }
        }).Compiled);
    }

    [Theory]
    [InlineData("skill_achilles_pulse")]
    [InlineData(null)]
    public void AnAverageFightWithBodyPartsTakesTheMeanHit(string? skill)
    {
        var pack = PartsZonePack();
        var average = ZoneDummy(pack, ZoneBuild(pack.Pack, skill), head: "25", mode: SimulationMode.Average);
        var random = ZoneDummy(pack, ZoneBuild(pack.Pack, skill), head: "25", fights: 400);
        Assert.Equal(random.WeaponDps.Mean, average.WeaponDps.Mean, random.WeaponDps.Mean * 0.01);
        Assert.Contains(random.Limitations, note => note.StartsWith("In random fights each body hit lands on the torso, an arm or a leg", StringComparison.Ordinal));
    }
}

/// <summary>
/// ADR 0074, the owner's calls of 2026-12-19: a perPellet stacks rule gains once for each pellet behind a shot's hit-location events,
/// and stacks a spendsFull buff spends may gain on more events by an uncounted also, the buff starting on whichever fills them.
/// </summary>
public sealed partial class IncomingFightTests
{
    // The parts fixture's row and stats, ten pellets a shot, with the rules given in place of its own (their keys given selectors).
    private static (CompiledPackExpressions Pack, BuildSnapshot Build) PelletFixture(SimTriggerDefinition[] rules, string arms = "0", string legs = "0",
        params (string Id, string Formula)[] changes)
    {
        var (parts, _) = PartsFixture(arms, legs, changes: [("equipped_weapon_pellets", "10"), .. changes]);
        return Recompile(parts.Pack with
        {
            // A stacks rule's key is a numeric input; a buff's, a selector.
            Selectors = [.. parts.Pack.Selectors, .. rules.Where(rule => rule.Kind != "stacks" && parts.Pack.Selectors.All(selector => selector.ID != rule.Key))
                .Select(rule => new SelectorDefinition { ID = rule.Key, Name = rule.Key, Values = ["true"] })],
            NumericContextInputs = [.. parts.Pack.NumericContextInputs, .. rules.Where(rule => rule.Kind == "stacks")
                .Select(rule => new NumericContextInputDefinition { ID = rule.Key, Name = rule.Key, Min = 0, Max = rule.Max, Step = 1 })],
            Simulation = parts.Pack.Simulation with { Triggers = [.. rules] }
        });
    }

    private static SimTriggerDefinition PelletStacks(string on, bool perPellet = true, params string[] also) =>
        new() { Talent = "test", Key = "pellets", Kind = "stacks", On = on, Max = 1000, PerPellet = perPellet, Also = [.. also.Select(name => new SimGain { On = name, Gain = 1 })] };

    // One shot at 0 s, its stacks held to 0.5 s.
    private static double MeanStacks((CompiledPackExpressions Pack, BuildSnapshot Build) fixture) =>
        Run(fixture, Options with { Duration = 0.5, DriveSimpleBuffs = true }).TimedTriggerUptime.TryGetValue("pellets", out var uptime) ? uptime.MeanStacks ?? 0 : 0;

    [Fact]
    public void APerPelletRuleGainsForEachPelletBehindItsEvent()
    {
        // Ten pellets on the body: ten stacks, where a rule without perPellet gains one.
        Assert.Equal(10, MeanStacks(PelletFixture([PelletStacks("body_hit")])), 9);
        Assert.Equal(1, MeanStacks(PelletFixture([PelletStacks("body_hit", perPellet: false)])), 9);
        // Every body pellet on an arm: a rule on torso and arm hits gains ten, one on the torso alone none.
        Assert.Equal(10, MeanStacks(PelletFixture([PelletStacks("torso_hit", true, "arm_hit")], arms: "1")), 9);
        Assert.Equal(0, MeanStacks(PelletFixture([PelletStacks("torso_hit")], arms: "1")), 9);
        // Every pellet a headshot: ten on headshots, none on body hits.
        Assert.Equal(10, MeanStacks(PelletFixture([PelletStacks("headshot")], changes: ("practical_headshot_fraction", "1"))), 9);
        Assert.Equal(0, MeanStacks(PelletFixture([PelletStacks("body_hit")], changes: ("practical_headshot_fraction", "1"))), 9);
        // Half the pellets land, over many shots: about half the stacks of every pellet landing.
        double Over(string hit) => Run(PelletFixture([PelletStacks("body_hit") with { Max = 10000 }], changes: ("practical_hit_fraction", hit)),
            Options with { Duration = 100, DriveSimpleBuffs = true }).TimedTriggerUptime["pellets"].MeanStacks!.Value;
        Assert.InRange(Over("0.5") / Over("1"), 0.45, 0.55);
    }

    [Theory]
    [InlineData("body_hit", "0")]
    [InlineData("torso_hit", "0")]
    [InlineData("arm_hit", "1")]
    [InlineData("headshot", "0")]
    public void APerPelletRuleCountsNoPelletAfterTheKill(string on, string arms)
    {
        // The first of the shot's ten pellets kills, and the nine landing on the dead target gain nothing (R43), on every location.
        var head = on == "headshot" ? "1" : "0";
        Assert.Equal(10, MeanStacks(PelletFixture([PelletStacks(on)], arms, changes: [("practical_headshot_fraction", head), ("enemy_target_health", "100000")])), 9);
        Assert.Equal(1, MeanStacks(PelletFixture([PelletStacks(on)], arms, changes: [("practical_headshot_fraction", head), ("enemy_target_health", "0.001")])), 9);
    }

    [Theory]
    [InlineData("headshot", "body_hit", "0", "0.5")]
    [InlineData("torso_hit", "arm_hit", "0.5", "0")]
    [InlineData("torso_hit", "leg_hit", "0", "0")]
    public void AShotsLocationEventsComeOnlyFromPelletsOnALivingEnemy(string on, string also, string arms, string head)
    {
        // Ten pellets spread over two locations send both events; when the first kills, only its own location's comes, once a shot.
        var legs = also == "leg_hit" ? "0.5" : "0";
        double Stacks(string health) => MeanStacks(PelletFixture([PelletStacks(on, false, also)], arms, legs,
            ("practical_headshot_fraction", head), ("enemy_target_health", health)));
        Assert.Equal(2, Stacks("100000"), 9);
        Assert.Equal(1, Stacks("0.001"), 9);
    }

    [Fact]
    public void AShotCritsForItsRulesOnlyWithAPelletOnALivingEnemy()
    {
        // Each shot's first pellet kills, so a shot crits as often as that pellet does, not as often as any of its ten.
        double Stacks(string on) => Run(PelletFixture([PelletStacks(on, false)], changes: [("effective_critical_hit_chance", "0.5"), ("enemy_target_health", "0.001")]),
            Options with { Duration = 40, DriveSimpleBuffs = true }).TimedTriggerUptime["pellets"].MeanStacks!.Value;
        Assert.Equal(Stacks("crit_pellet"), Stacks("crit"), 9);
        Assert.InRange(Stacks("crit") / Stacks("hit"), 0.2, 0.8);
    }

    [Theory]
    [InlineData("body_hit", "torso_hit")]
    [InlineData("torso_hit", "torso_hit")]
    [InlineData("hit", "")]
    public void APerPelletRuleHearsDistinctLocationsWithNoPelletTwice(string on, string also)
    {
        var rule = PelletStacks(on, true, also.Length > 0 ? [also] : []);
        var (fixture, _) = PelletFixture([PelletStacks("body_hit")]);
        var bad = fixture.Pack with { Simulation = fixture.Pack.Simulation with { Triggers = [rule] } };
        Assert.Contains(PackValidator.Validate(bad).Diagnostics, d => d.Code == "bad-sim-trigger" && d.Path.EndsWith(".perPellet", StringComparison.Ordinal));
    }

    [Fact]
    public void APerPelletRuleValidatesOnlyAsPlainStacksAndRoundTrips()
    {
        var (fixture, _) = PelletFixture([PelletStacks("torso_hit", true, "arm_hit")]);
        Assert.DoesNotContain(PackValidator.Validate(fixture.Pack).Diagnostics, d => d.Code.StartsWith("bad-sim", StringComparison.Ordinal));
        var read = Assert.IsType<GamePack>(PackReader.Read(PackWriter.Write(fixture.Pack)).Pack);
        Assert.True(Assert.Single(read.Simulation.Triggers).PerPellet);
        foreach (var rule in new[] { PelletStacks("body_hit") with { Key = "buff", Kind = "buff", Max = 0, Duration = 1 }, PelletStacks("body_hit") with { Count = 2 },
            PelletStacks("body_hit") with { Chance = 0.5 }, PelletStacks("body_hit") with { Every = 1 } })
        {
            var bad = fixture.Pack with { Simulation = fixture.Pack.Simulation with { Triggers = [rule] } };
            Assert.Contains(PackValidator.Validate(bad).Diagnostics, d => d.Path.EndsWith(".perPellet", StringComparison.Ordinal));
        }
    }

    // Stacks of 3 on torso hits and, unless counted, every arm hit; a 1 s buff waits for them full and spends them.
    private static SimTriggerDefinition[] FullRules(long count = 0) =>
    [
        new() { Talent = "test", Key = "pellets", Kind = "stacks", On = "torso_hit", Max = 3, Also = [new() { On = "arm_hit", Gain = 1, Count = count }] },
        new() { Talent = "test", Key = "buff", Kind = "buff", On = "torso_hit", Duration = 1, SpendsStacks = "pellets", SpendsFull = true }
    ];

    [Fact]
    public void ASpendsFullBuffStartsOnWhicheverOfItsStacksEventsFillsThem()
    {
        // Every body hit on an arm, a shot a second: the third, at 2 s, fills the stacks on arm_hit and starts the buff for 1 s.
        var (pack, build) = PelletFixture(FullRules(), arms: "1", changes: ("equipped_weapon_pellets", "1"));
        var result = Run((pack, build), Options with { Duration = 4.5, DriveSimpleBuffs = true });
        Assert.Equal(1, result.TimedTriggerUptime["buff"].Seconds, 9);
        Assert.DoesNotContain(PackValidator.Validate(pack.Pack).Diagnostics, d => d.Code.StartsWith("bad-sim", StringComparison.Ordinal));
        // Stacks counting their also events can't be spent full.
        var (counted, _) = PelletFixture(FullRules(count: 2), arms: "1");
        Assert.Contains(PackValidator.Validate(counted.Pack).Diagnostics, d => d.Code.StartsWith("bad-sim", StringComparison.Ordinal));
    }
}
