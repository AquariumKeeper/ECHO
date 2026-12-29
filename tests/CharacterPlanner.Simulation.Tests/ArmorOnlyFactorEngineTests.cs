using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// ADR 0061 stage 3d: a <see cref="SimTakenFactor"/> with <see cref="SimTakenFactor.ArmorOnly"/> multiplies what an enemy's armor takes and nothing its health
/// takes, whatever deals it. Here Mosquito Song's shape: a mark on each enemy the talent's weapon hits, ×1.5, held after a swap. Without the row the mark does nothing.
/// </summary>
public sealed class ArmorOnlyFactorEngineTests : FightTests
{
    private const string Key = "sledgehammer_target_marked", Talent = "weapon_talent_sledgehammer", Perfect = "weapon_talent_perfect_sledgehammer", Stat = "test_armor_taken_factor",
        Plenty = "1000000000";

    // The committed pack with the talent's mark on each hit and its factor stat (×1.5, the Perfect's ×2), with or without the row naming it.
    private static CompiledPackExpressions Pack(bool row = true, bool armorOnly = true, string armor = Plenty, string health = Plenty, double duration = 60)
    {
        var pack = CommittedPack().Pack;
        var changed = pack with
        {
            Stats = [.. pack.Stats.Select(stat => stat.ID switch { "enemy_target_armor" => stat with { Formula = armor }, "enemy_target_health" => stat with { Formula = health }, _ => stat }),
                new StatDefinition { ID = Stat, Name = Stat, Format = StatFormats.Percent, Formula = "1" }],
            Talents = [.. pack.Talents.Select(talent => talent.ID is Talent or Perfect ? talent with
            {
                Modifiers = [new StatModifier { Stat = Stat, Op = ModifierOps.Flat, Value = new(talent.ID == Talent ? 0.5 : 1), RequiresContext = ImmutableDictionary<string, string>.Empty.Add(Key, "true") }]
            } : talent)],
            Simulation = pack.Simulation with
            {
                Triggers = [.. pack.Simulation.Triggers.Select(rule => rule.Key == Key ? rule with { On = "hit", Duration = duration, AnyEnemy = false, NoRenew = false } : rule)],
                // The committed row on this key gives way to the test's.
                TakenFactors = [.. pack.Simulation.TakenFactors.Where(taken => taken.Key != Key), .. row ? [new SimTakenFactor { Key = Key, Stat = Stat, ArmorOnly = armorOnly }] : ImmutableArray<SimTakenFactor>.Empty]
            }
        };
        Assert.DoesNotContain(PackValidator.Validate(changed).Diagnostics, diagnostic => diagnostic.Severity == "error");
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
    }

    private static BuildSnapshot Rifle(string talent = Talent) => R266M4Bare().WithTalentSelection("primary_weapon", "talent", talent);

    private static DummyFightResult Fight(CompiledPackExpressions pack, BuildSnapshot build, double duration = 20, string first = "primary_weapon", string second = "", bool skills = false,
        string? grenade = null, int? enemies = null, bool dummy = false)
    {
        var context = ImmutableDictionary<string, string>.Empty.Add(GamePack.WeaponSlotSelector, first).Add("enemy_target", "4").Add("enemy_difficulty", "1")
            .Add("practical_hit_rate", "100").Add("practical_headshot_share", "0").Add("enemy_hit_rate", "0");
        DummyFightOptions options = new()
        {
            Duration = duration,
            Mode = SimulationMode.Random,
            Iterations = 1,
            Seed = 1,
            DriveSimpleBuffs = true,
            IncludeSkills = skills,
            IncludeIncoming = skills || enemies is not null,
            EnemiesAtOnce = enemies,
            EnemySpacing = enemies is null ? null : 1,
            Distance = 10,
            Grenade = grenade,
            Rotation = second.Length > 0 ? new(second) : null,
            CaptureFirstFightEvents = true
        };
        return dummy ? DummyWeaponSimulator.Run(pack, build, context, options, cancellationToken: TestContext.Current.CancellationToken)
            : DummyWeaponSimulator.RunAgainstTargets(pack, build, context, options, cancellationToken: TestContext.Current.CancellationToken);
    }

    private static double[] Damage(DummyFightResult result, double after, params DummyEventKind[] kinds) =>
        [.. result.FirstFightEvents.Where(entry => kinds.Contains(entry.Kind) && entry.Time > after).Select(entry => entry.Damage)];

    private static void Raised(double[] plain, double[] marked, double by)
    {
        Assert.True(plain.Length > 2 && plain[0] > 0, $"only {plain.Length} hits");
        Assert.Equal(plain.Length, marked.Length);
        for (var i = 0; i < plain.Length; i++) { Assert.Equal(1, marked[i] / (plain[i] * by), 1e-9); }
    }

    [Theory]
    [InlineData(Plenty, 1.5)]
    [InlineData("0", 1)]
    public void ItRaisesShotsOnArmorAndNotOnHealth(string armor, double by)
    {
        var (plain, marked) = (TakenShots(Fight(Pack(row: false, armor: armor), Rifle())), TakenShots(Fight(Pack(armor: armor), Rifle())));
        Assert.Equal(plain[0], marked[0], 1e-6);
        Raised(plain[1..], marked[1..], by);
        // Without armorOnly the factor takes health too.
        Raised(plain[1..], TakenShots(Fight(Pack(armorOnly: false, armor: armor), Rifle()))[1..], 1.5);
    }

    [Fact]
    public void AShotThroughTheLastArmorKeepsItsHealthDamage()
    {
        // An enemy with the armor of 1.75 unraised shots: the first, which marks it, takes one of them.
        var full = TakenShots(Fight(Pack(row: false), Rifle(), duration: 1));
        var onHealth = TakenShots(Fight(Pack(row: false, armor: "0"), Rifle(), duration: 1));
        double[] Shots(double armor, bool row) => TakenShots(Fight(Pack(row, armor: armor.ToString("R", System.Globalization.CultureInfo.InvariantCulture)), Rifle(), duration: 1));
        Assert.True(full.Length > 3 && Math.Abs(full[0] - full[1]) < 1e-6 && Math.Abs(full[1] - full[2]) < 1e-6, "these shots don't crit");
        var partly = Shots(full[0] * 1.75, true);
        // 0.75 of a shot's armor is left for the second, which a raised shot takes with half of itself; the other half is health's, unraised. Without the mark a quarter is.
        Assert.Equal(1, partly[1] / (full[0] * 0.75 + onHealth[1] * 0.5), 1e-9);
        Assert.Equal(1, Shots(full[0] * 1.75, false)[1] / (full[0] * 0.75 + onHealth[1] * 0.25), 1e-9);
        Assert.Equal(onHealth[2], partly[2], 1e-6);
    }

    [Fact]
    public void TheDummyHasNoArmorToRaise()
    {
        var plain = TakenShots(Fight(Pack(row: false), Rifle(), dummy: true));
        Assert.True(plain.Length > 10 && plain[1] > 0);
        Assert.Equal(plain, TakenShots(Fight(Pack(), Rifle(), dummy: true)));
    }

    [Theory]
    [InlineData("skill_assault_turret", Plenty, 1.5)]
    [InlineData("skill_stinger_hive", Plenty, 1.5)]
    [InlineData("skill_bombardier_drone", Plenty, 1.5)]
    [InlineData("skill_assault_turret", "0", 1)]
    [InlineData("skill_stinger_hive", "0", 1)]
    public void SkillsAndTheirStatusesTakeIt(string skill, string armor, double by)
    {
        // The mark is on from the first shot; a skill's rate, its explosions and its bleed all land after it.
        var build = Rifle().WithActiveSkillSelection("skill_slot_1", skill);
        double[] Hits(CompiledPackExpressions pack) => Damage(Fight(pack, build, duration: 40, skills: true), 1, DummyEventKind.SkillImpact, DummyEventKind.SkillTick);
        Raised(Hits(Pack(row: false, armor: armor)), Hits(Pack(armor: armor)), by);
    }

    [Fact]
    public void AGrenadeAndABleedTakeIt()
    {
        var build = Rifle().WithEquipment("chest", "chest_n_5_11_tactical_chest").WithTalentSelection("chest", "talent", "gear_talent_trauma");
        double[] Hits(CompiledPackExpressions pack, params DummyEventKind[] kinds) => Damage(Fight(pack, build, duration: 60, grenade: "grenade_concussion"), 1, kinds);
        foreach (var kind in new[] { DummyEventKind.BleedTick, DummyEventKind.GrenadeHit }) { Raised(Hits(Pack(row: false), kind), Hits(Pack(), kind), 1.5); }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheMarkOutlastsASwapAndIsReadWithItsWeaponInHand(bool talentFirst)
    {
        // The talent's rifle and a pistol, swapped when empty: the pistol's shots on the marked enemy are raised, though the talent's weapon is holstered, and with the pistol first the
        // factor is the talent's all the same.
        var build = Rifle().WithEquipment("sidearm", "sidearm_d50");
        var (first, second) = talentFirst ? ("primary_weapon", "sidearm") : ("sidearm", "primary_weapon");
        DummyEvent[] Shots(CompiledPackExpressions pack) => [.. Fight(pack, build, duration: 60, first: first, second: second).FirstFightEvents.Where(entry => entry.Kind == DummyEventKind.Shot)];
        var (plain, marked) = (Shots(Pack(row: false)), Shots(Pack()));
        var from = Array.FindIndex(plain, shot => shot.WeaponSlot == "primary_weapon") + 1;
        Assert.Equal(plain[..from].Select(shot => shot.Damage), marked[..from].Select(shot => shot.Damage));
        Assert.Contains(plain[from..], shot => shot.WeaponSlot == "sidearm");
        Raised([.. plain[from..].Select(shot => shot.Damage)], [.. marked[from..].Select(shot => shot.Damage)], 1.5);
    }

    [Theory]
    [InlineData("secondary_weapon_police_m4", Talent, 1.5)]
    [InlineData("secondary_weapon_stage_left", Perfect, 2)]
    public void OnBothWeaponsItIsOneMark(string weapon, string second, double by)
    {
        // One mark on the enemy, whichever weapon put it on, and its factor once: the larger where the two differ.
        var build = Rifle().WithEquipment("secondary_weapon", weapon).WithTalentSelection("secondary_weapon", "talent", second);
        DummyFightResult Run(CompiledPackExpressions pack) => Fight(pack, build, duration: 40, second: "secondary_weapon");
        var (plain, marked) = (Run(Pack(row: false)), Run(Pack()));
        Assert.Contains(marked.FirstFightEvents, entry => entry.Kind == DummyEventKind.Shot && entry.WeaponSlot == "secondary_weapon");
        Raised(TakenShots(plain)[1..], TakenShots(marked)[1..], by);
        // Its time is reported once, under the plain key, from the first hit to the end.
        Assert.DoesNotContain(marked.TimedTriggerUptime.Keys, key => key.StartsWith(Key + "@", StringComparison.Ordinal));
        Assert.InRange(marked.TimedTriggerUptime[Key].Seconds, 39, 40);
        if (second == Talent) { Assert.Contains(marked.Limitations, note => note.Contains($"{Key} is one mark on the enemy", StringComparison.Ordinal)); }
    }

    [Fact]
    public void AMarkThatTakesThreeHitsRaisesFromTheFourth()
    {
        // Mosquito Song's count: its own row, with the reset a factor's key needs.
        const string Song = "mosquito_song_active", Mosquito = "weapon_talent_mosquito_song";
        CompiledPackExpressions Counted(bool row)
        {
            var pack = Pack(row: false).Pack;
            return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with
            {
                Talents = [.. pack.Talents.Select(talent => talent.ID == Mosquito ? talent with
                {
                    Modifiers = [new StatModifier { Stat = Stat, Op = ModifierOps.Flat, Value = new(0.25), RequiresContext = ImmutableDictionary<string, string>.Empty.Add(Song, "true") }]
                } : talent)],
                Simulation = pack.Simulation with
                {
                    Triggers = [.. pack.Simulation.Triggers.Select(rule => rule.Key == Song ? rule with { ResetOn = "target_death" } : rule)],
                    TakenFactors = row ? [.. pack.Simulation.TakenFactors, new SimTakenFactor { Key = Song, Stat = Stat, ArmorOnly = true }] : pack.Simulation.TakenFactors
                }
            }).Compiled);
        }
        var build = R266M4Bare().WithEquipment("sidearm", "sidearm_mosquito").WithTalentSelection("sidearm", "talent", Mosquito);
        double[] Shots(bool row) => TakenShots(Fight(Counted(row), build, duration: 3, first: "sidearm"));
        var (plain, marked) = (Shots(false), Shots(true));
        Assert.Equal(plain[..3], marked[..3]);
        Raised(plain[3..], marked[3..], 1.25);
    }

    [Theory]
    [InlineData("shots", "gear_talent_trauma", "")]
    [InlineData("bombardier", "gear_talent_trauma", "")]
    [InlineData("seeker", "gear_talent_trauma", "")]
    [InlineData("cluster", "gear_talent_trauma", "grenade_cluster")]
    [InlineData("fireworks", "gear_talent_fireworks_show", "grenade_concussion")]
    [InlineData("delivery", "gear_talent_perfect_explosive_delivery", "")]
    [InlineData("bewildered", "gear_talent_bewildered", "")]
    [InlineData("binary", "weapon_talent_binary_trigger", "")]
    [InlineData("primers", "weapon_talent_geri_and_freki", "")]
    [InlineData("regicide", "weapon_talent_regicide", "")]
    [InlineData("negotiator", "gear_talent_crowd_control", "")]
    public void OnEnemiesThatAreAllArmorItIsTheWholeFactorWhateverDealsTheDamage(string which, string owner, string grenade)
    {
        // Enemies with 1 health: a factor on their armor and one on all they take give the same fight, on every way damage reaches them.
        const string Held = "opportunistic_target_active";
        CompiledPackExpressions With(bool row, bool armorOnly)
        {
            var pack = CommittedPack().Pack;
            var changed = pack with
            {
                Stats = [.. pack.Stats.Select(stat => stat.ID == "enemy_target_health" ? stat with { Formula = "1" } : stat), new StatDefinition { ID = Stat, Name = Stat, Format = StatFormats.Percent, Formula = "1.5" }],
                Simulation = pack.Simulation with
                {
                    Triggers = [.. pack.Simulation.Triggers.Where(rule => rule.Key != Held), new() { Talent = owner, Key = Held, On = "hit", Kind = "buff", Duration = 60, ResetOn = "target_death" }],
                    TakenFactors = [.. pack.Simulation.TakenFactors.Where(entry => entry.Key != Held), .. row ? [new SimTakenFactor { Key = Held, Stat = Stat, ArmorOnly = armorOnly }] : Array.Empty<SimTakenFactor>()]
                }
            };
            Assert.DoesNotContain(PackValidator.Validate(changed).Diagnostics, diagnostic => diagnostic.Severity == "error");
            return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(changed).Compiled);
        }
        static BuildSnapshot Wearing(BuildSnapshot build, string slot, string item, string talent) => build.WithEquipment(slot, item).WithTalentSelection(slot, "talent", talent);
        var trauma = Wearing(R266M4Bare(), "chest", "chest_n_5_11_tactical_chest", "gear_talent_trauma");
        var build = which switch
        {
            "bombardier" => trauma.WithActiveSkillSelection("skill_slot_1", "skill_bombardier_drone"),
            "seeker" => trauma.WithActiveSkillSelection("skill_slot_1", "skill_explosive_seeker_mine"),
            "fireworks" => Wearing(R266M4Bare(), "backpack", "backpack_festive_delivery", owner),
            "delivery" => Wearing(R266M4Bare(), "chest", "chest_combustor", owner).WithActiveSkillSelection("skill_slot_1", "skill_assault_turret"),
            "bewildered" => R227Build("primary_weapon_police_m4", "knees_turmoil"),
            "binary" => R227Build("primary_weapon_merciless"),
            "primers" => R227Build("primary_weapon_the_ravenous"),
            "regicide" => R227Build("sidearm_regulus"),
            "negotiator" => SetBuild(CommittedPack().Pack, "gear_set_negotiator_s_dilemma", 4),
            _ => trauma
        };
        double[] Totals(CompiledPackExpressions pack)
        {
            var fight = DummyWeaponSimulator.RunAgainstTargets(pack, build, ImmutableDictionary<string, string>.Empty.Add(GamePack.WeaponSlotSelector, which == "regicide" ? "sidearm" : "primary_weapon")
                .Add("enemy_target", "4").Add("enemy_difficulty", "3").Add("practical_hit_rate", "100").Add("practical_headshot_share", "50").Add("enemy_hit_rate", "0"),
                new()
                {
                    Duration = 60,
                    Mode = SimulationMode.Random,
                    Iterations = 5,
                    Seed = 1,
                    DriveSimpleBuffs = true,
                    IncludeIncoming = true,
                    IncludeSkills = build.ActiveSkillSelections.Count > 0,
                    EnemiesAtOnce = 3,
                    EnemySpacing = 2,
                    FocusSeconds = 1,
                    Distance = 10,
                    Grenade = grenade.Length > 0 ? grenade : null
                }, cancellationToken: TestContext.Current.CancellationToken);
            return [fight.TotalDps!.Mean, fight.WeaponDps.Mean, fight.TalentDps?.Mean ?? 0, fight.SkillDps?.Total.Mean ?? 0, fight.StatusDps?.Mean ?? 0, fight.GrenadeDps?.Mean ?? 0, fight.Kills];
        }
        var (whole, armor) = (Totals(With(true, false)), Totals(With(true, true)));
        for (var i = 0; i < whole.Length; i++) { Assert.Equal(whole[i], armor[i], 1e-9 * Math.Max(1, whole[i])); }
        Assert.True(armor[0] > Totals(With(false, false))[0] * 1.05, "the marks matter");
        if (which is "delivery" or "binary" or "primers" or "regicide" or "negotiator") { Assert.True(armor[2] > 0, "the talent deals damage"); }
    }

    [Fact]
    public void AnotherEnemyTakesItOnlyWhileItHoldsTheMark()
    {
        // An explosive reaching three enemies: only the one shot is marked, so the others' share is unraised.
        var build = Rifle();
        DummyFightResult Run(CompiledPackExpressions pack) => Fight(pack, build, duration: 20, grenade: "grenade_concussion", enemies: 3);
        double[] Hits(CompiledPackExpressions pack) => Damage(Run(pack), 1, DummyEventKind.GrenadeHit);
        var (plain, marked) = (Hits(Pack(row: false)), Hits(Pack()));
        Assert.Equal(plain.Length, marked.Length);
        var ratios = plain.Zip(marked, (before, after) => Math.Round(after / before, 6)).ToArray();
        Assert.Equal([1, 1.5], ratios.Distinct().Order());
    }
}
