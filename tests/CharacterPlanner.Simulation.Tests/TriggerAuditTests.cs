using System.Collections.Concurrent;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>
/// Every talent's and gear set's committed rules in a fight where nothing sets them off. Tag Team's mark ran backwards for six weeks (R76 to
/// R286): a ready rule's key is on until its event, so the mark was on before any skill had hit.
/// </summary>
public sealed class TriggerAuditTests : FightTests
{
    // What still happens when every shot misses, with no skill, grenade, shield or enemy hit: shots, reloads and time.
    private static readonly HashSet<string> StillHappen = ["", "shot", "reload", "reload_empty", "reload_end", "reload_empty_end", "second"];

    // Keys on from the start and off after their event, as read: Unbreakable's save, Ablative Nano-Plating's and Resolved's readiness, and
    // Vigilance's bonus until the player is hit. A new key here needs its reading checked first.
    private static readonly string[] OnUntilTheirEvent = ["ablative_self_ready", "resolved_ready", "unbreakable_ready", "vigilance_active"];

    [Fact]
    public void NoRuleIsOnWithoutWhatSetsItOff()
    {
        var pack = CommittedPack();
        var game = pack.Pack;
        var cases = new List<(string Name, BuildSnapshot Build, string Weapon)>();
        foreach (var talent in game.Talents)
        {
            if (game.Items.FirstOrDefault(entry => entry.TalentSlots.Any(slot => slot.Choices.Contains(talent.ID))) is not { } item) { continue; }
            var build = R266M4Bare().WithEquipment(item.Slot, item.ID)
                .WithTalentSelection(item.Slot, item.TalentSlots.First(slot => slot.Choices.Contains(talent.ID)).ID, talent.ID);
            cases.Add((talent.ID, build, game.Slots.Single(slot => slot.ID == item.Slot).Weapon ? item.Slot : "primary_weapon"));
        }
        foreach (var set in game.Sets.Where(entry => entry.Bonuses.Any(bonus => bonus.Pieces == 4)))
        {
            var build = R266M4Bare();
            // The chest and backpack among the four, with their talents.
            foreach (var item in game.Items.Where(entry => set.Items.Contains(entry.ID)).OrderBy(entry => entry.Slot is "chest" or "backpack" ? 0 : 1).DistinctBy(entry => entry.Slot).Take(4))
            {
                build = build.WithEquipment(item.Slot, item.ID);
                foreach (var slot in item.TalentSlots.Where(entry => !entry.Choices.IsEmpty)) { build = build.WithTalentSelection(item.Slot, slot.ID, slot.Choices[0]); }
            }
            cases.Add((set.ID, build, "primary_weapon"));
        }
        var rules = game.Simulation.Triggers.ToLookup(rule => rule.Key);
        var on = new ConcurrentDictionary<string, string>();
        var cancel = TestContext.Current.CancellationToken;
        Parallel.ForEach(cases, new ParallelOptions { CancellationToken = cancel }, entry =>
        {
            var context = Context.SetItem("enemy_target", "4").SetItem("enemy_difficulty", "3").SetItem("enemy_hit_rate", "0").SetItem("practical_hit_rate", "0")
                .SetItem(GamePack.WeaponSlotSelector, entry.Weapon);
            var fight = DummyWeaponSimulator.RunAgainstTargets(pack, entry.Build, context,
                new() { Duration = 30, Mode = SimulationMode.Random, Iterations = 1, Seed = 1, DriveSimpleBuffs = true, IncludeIncoming = true, Distance = 15 }, cancellationToken: cancel);
            Assert.True(fight.ShotsFired > 0, entry.Name);
            foreach (var (key, uptime) in fight.TimedTriggerUptime.Where(pair => pair.Value.Fraction > 0 && rules.Contains(pair.Key)))
            {
                if (!rules[key].Any(rule => StillHappen.Contains(rule.On) || rule.Also.Any(also => StillHappen.Contains(also.On)))) { on.TryAdd(key, entry.Name); }
            }
        });
        // Most talents have an item, so the audit sees them.
        Assert.True(cases.Count > 350, $"{cases.Count} builds");
        Assert.Equal(OnUntilTheirEvent, on.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void RestrainedFiresWhenACommittedShieldBreaks()
    {
        var pack = CommittedPack();
        var item = pack.Pack.Items.First(entry => entry.TalentSlots.Any(slot => slot.Choices.Contains("weapon_talent_restrained")));
        var build = R266M4Bare().WithEquipment(item.Slot, item.ID)
            .WithTalentSelection(item.Slot, item.TalentSlots.First(slot => slot.Choices.Contains("weapon_talent_restrained")).ID, "weapon_talent_restrained")
            .WithActiveSkillSelection("skill_slot_1", "skill_bulwark_shield");
        DummyFightResult Fight(string enemyHits) => DummyWeaponSimulator.RunAgainstTargets(pack, build,
            Context.SetItem("enemy_target", "1").SetItem("enemy_difficulty", "4").SetItem("enemy_hit_rate", enemyHits).SetItem(GamePack.WeaponSlotSelector, item.Slot),
            new() { Duration = 60, Mode = SimulationMode.Random, Iterations = 5, Seed = 1, DriveSimpleBuffs = true, IncludeIncoming = true, IncludeShield = true, IncludeSkills = true },
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(0, Fight("0").TimedTriggerUptime["restrained_active"].Seconds);
        Assert.True(Fight("100").TimedTriggerUptime["restrained_active"].Seconds > 0);
    }
}
