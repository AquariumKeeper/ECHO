using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>Frenzy and On Empty after a reload from empty only, and Close &amp; Personal to 9 m: the committed rows, on ShadeTech's figures (EMPTY_RELOAD_HANDOFF.md).</summary>
public sealed class EmptyReloadRowsTests : FightTests
{
    private const string Frenzy = "weapon_talent_frenzy", PerfectFrenzy = "weapon_talent_perfect_frenzy", ClosePersonal = "weapon_talent_close_personal",
        PerfectClosePersonal = "weapon_talent_perfect_close_personal", OnEmpty = "weapon_talent_on_empty", M60 = "primary_weapon_military_m60_e4", Pouch = "weapon_mod_magazine_large_pouch";

    // The committed pack as before these rows: any reload's end counts, Frenzy rounds down to whole tens (eights), and a kill counts within 7 m.
    private static readonly Lazy<CompiledPackExpressions> Before = new(() =>
    {
        var pack = CommittedPack().Pack;
        return Assert.IsType<CompiledPackExpressions>(PackExpressionCompiler.Compile(pack with
        {
            Talents = [.. pack.Talents.Select(talent => talent.ID is Frenzy or PerfectFrenzy
                ? talent with { Modifiers = [.. talent.Modifiers.Select(modifier => modifier with { Value = new($"0.03 * floor(equipped_weapon_magazine_size / {(talent.ID == Frenzy ? 10 : 8)})") })] }
                : talent)],
            Simulation = pack.Simulation with
            {
                Triggers = [.. pack.Simulation.Triggers.Select(row => row.Key switch
                {
                    "frenzy_active" or "on_empty_active" => row with { On = "reload_end" },
                    "close_personal_active" => row with { Within = 7 },
                    _ => row
                })]
            }
        }).Compiled);
    });

    private static DummyFightResult Fight(CompiledPackExpressions pack, BuildSnapshot build, string difficulty, double distance, string cycle = "", int iterations = 200, bool hold = false) =>
        DummyWeaponSimulator.RunAgainstTargets(pack, build, Context.Add("enemy_target", "1").Add("enemy_difficulty", difficulty),
            new()
            {
                Duration = 120,
                Mode = SimulationMode.Random,
                Iterations = iterations,
                Seed = 1,
                DriveSimpleBuffs = true,
                Distance = distance,
                PeekSeconds = cycle == "peek" ? 4 : null,
                OpenSeconds = cycle == "open" ? 8 : null,
                CoverSeconds = cycle switch { "peek" => 4, "open" => 6, _ => null },
                HoldReload = hold
            }, cancellationToken: TestContext.Current.CancellationToken);

    // A gun with its damage core at 15%, an assault rifle's health damage at 21% too, and nothing else.
    private static BuildSnapshot Gun(string weapon, string core, string talent, string magazine = "")
    {
        var build = BuildSnapshot.Create(CommittedPack().Pack).WithEquipment("primary_weapon", weapon).WithAttributeRoll("primary_weapon", "core_1", new AttributeRoll(core, 0.15));
        if (core == "assault_rifle_damage_weapon_core") { build = build.WithAttributeRoll("primary_weapon", "core_2", new AttributeRoll("health_damage_weapon_core", 0.21)); }
        if (magazine.Length > 0) { build = build.WithModSelection("primary_weapon", "magazine", magazine); }
        return talent.Length > 0 ? build.WithTalentSelection("primary_weapon", "talent", talent) : build;
    }

    private static double Total(CompiledPackExpressions pack, BuildSnapshot build, string difficulty, double distance, string cycle = "") =>
        Math.Round(Fight(pack, build, difficulty, distance, cycle).TotalDps!.Mean);

    [Theory]
    [InlineData(M60, Pouch, "", "1", 252_661, 272_524, 272_846)]
    [InlineData(M60, Pouch, "peek", "1", 153_267, 178_235, 153_267)]
    [InlineData(M60, Pouch, "open", "1", 165_220, 200_639, 165_220)]
    [InlineData(M60, Pouch, "peek", "4", 239_722, 320_546, 239_722)]
    [InlineData("primary_weapon_stoner_lamg", "", "", "1", 262_737, 279_509, 279_509)]
    [InlineData("primary_weapon_stoner_lamg", "", "peek", "1", 146_020, 170_646, 146_020)]
    [InlineData("primary_weapon_stoner_lamg", "", "open", "4", 246_490, 378_257, 246_490)]
    [InlineData("primary_weapon_military_rpk_74", "", "peek", "1", 163_084, 173_189, 163_084)]
    [InlineData("primary_weapon_military_rpk_74", "", "open", "1", 163_485, 175_227, 169_214)]
    public void FrenzyNeedsAReloadFromEmptyAsShadeTechFound(string weapon, string magazine, string cycle, string difficulty, double none, double before, double now)
    {
        const string Core = "lmg_damage_weapon_core";
        Assert.Equal((none, before, now), (Total(CommittedPack(), Gun(weapon, Core, "", magazine), difficulty, 20, cycle),
            Total(Before.Value, Gun(weapon, Core, Frenzy, magazine), difficulty, 20, cycle), Total(CommittedPack(), Gun(weapon, Core, Frenzy, magazine), difficulty, 20, cycle)));
    }

    [Theory]
    [InlineData("primary_weapon_sleipner", "", 248_262, 248_683)]
    [InlineData("primary_weapon_sleipner", "peek", 170_708, 162_715)]
    [InlineData("primary_weapon_huntsman", "", 217_391, 218_460)]
    public void PerfectFrenzyDoesTooAsShadeTechFound(string weapon, string cycle, double before, double now)
    {
        var build = Gun(weapon, weapon == "primary_weapon_huntsman" ? "assault_rifle_damage_weapon_core" : "lmg_damage_weapon_core", PerfectFrenzy);
        Assert.Equal((before, now), (Total(Before.Value, build, "1", 20, cycle), Total(CommittedPack(), build, "1", 20, cycle)));
    }

    [Theory]
    [InlineData("primary_weapon_spas_12", ClosePersonal, "1", 8, 261_339, 292_822)]
    [InlineData("primary_weapon_spas_12", ClosePersonal, "4", 8, 360_176, 424_348)]
    [InlineData("primary_weapon_savage_wolverine", PerfectClosePersonal, "1", 8, 229_891, 262_209)]
    [InlineData("primary_weapon_savage_wolverine", PerfectClosePersonal, "4", 8, 329_474, 410_394)]
    public void ClosePersonalCountsAKillWithinNineMetresAsShadeTechFound(string weapon, string talent, string difficulty, double distance, double before, double now)
    {
        var build = Gun(weapon, weapon.Contains("spas", StringComparison.Ordinal) ? "shotgun_damage_weapon_core" : "assault_rifle_damage_weapon_core", talent);
        Assert.Equal((before, now), (Total(Before.Value, build, difficulty, distance), Total(CommittedPack(), build, difficulty, distance)));
        // Within 7 m and past 9 m nothing moves.
        foreach (var other in new[] { 6, 9.5 }) { Assert.Equal(Total(Before.Value, build, difficulty, other), Total(CommittedPack(), build, difficulty, other)); }
    }

    /// <summary>Held, a reload comes from empty, so Frenzy runs, but it falls while peeking and not behind cover. Only the Heroic fight gains by it.</summary>
    [Theory]
    [InlineData(M60, Pouch, "peek", "1", 153_267, 140_265, 144_744)]
    [InlineData(M60, Pouch, "open", "1", 165_220, 150_374, 156_028)]
    [InlineData(M60, Pouch, "peek", "4", 239_722, 204_724, 243_755)]
    [InlineData("primary_weapon_stoner_lamg", "", "peek", "1", 146_020, 140_990, 144_717)]
    [InlineData("primary_weapon_military_rpk_74", "", "peek", "1", 163_084, 143_626, 149_094)]
    public void HoldingTheReloadRunsFrenzyAtThePriceOfReloadsWhilePeeking(string weapon, string magazine, string cycle, string difficulty, double topped, double none, double held)
    {
        double With(string talent, bool hold) => Math.Round(Fight(CommittedPack(), Gun(weapon, "lmg_damage_weapon_core", talent, magazine), difficulty, 20, cycle, hold: hold).TotalDps!.Mean);
        Assert.Equal((topped, none, held), (With(Frenzy, false), With("", true), With(Frenzy, true)));
    }

    [Fact]
    public void OnEmptyIsOnLessBehindCoverAndTheSameInTheOpen()
    {
        var build = R266M4Bare().WithTalentSelection("primary_weapon", "talent", OnEmpty);
        double Share(CompiledPackExpressions pack, string cycle) => Math.Round(Fight(pack, build, "1", 15, cycle, 60).TimedTriggerUptime["on_empty_active"].Seconds / 120, 2);
        Assert.Equal((0.60, 0.51), (Share(Before.Value, "peek"), Share(CommittedPack(), "peek")));
        Assert.Equal(Share(Before.Value, ""), Share(CommittedPack(), ""));
    }
}
