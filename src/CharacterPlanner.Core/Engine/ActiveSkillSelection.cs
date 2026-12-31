using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Packs;
using static CharacterPlanner.Core.Diagnostics.ReferenceText;

namespace CharacterPlanner.Core.Engine;

/// <summary>
/// The equipped skills. <paramref name="Inputs"/> holds each slot's own mod rolls and grade, which its skill's modifiers and previews
/// read; a roll or grade that doesn't fit counts as 0 and is reported in <paramref name="InputDiagnostics"/>.
/// </summary>
public sealed record SelectedActiveSkills(
    ImmutableDictionary<string, ActiveSkillDefinition> Accepted,
    ImmutableArray<ModifierBatch> Batches,
    ImmutableArray<BuildDiagnostic> Diagnostics,
    ImmutableDictionary<string, ImmutableDictionary<string, double>> Inputs,
    ImmutableArray<BuildDiagnostic> InputDiagnostics);

public static class ActiveSkillSelection
{
    public static SelectedActiveSkills Select(GamePack pack, BuildSnapshot build)
    {
        var diagnostics = ImmutableArray.CreateBuilder<BuildDiagnostic>();
        var batches = ImmutableArray.CreateBuilder<ModifierBatch>();
        var accepted = ImmutableDictionary.CreateBuilder<string, ActiveSkillDefinition>(StringComparer.Ordinal);
        var index = PackIndex.Of(pack);
        var slots = index.ActiveSkillSlotIds;
        foreach (var id in build.ActiveSkillSelections.Keys.Where(id => !slots.Contains(id)).Order(StringComparer.Ordinal))
        { diagnostics.Add(new("error", "unknown-active-skill-slot", $"Unknown active skill slot {Quote(id)}", id)); }
        var skills = index.ActiveSkills;
        var families = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var slot in pack.ActiveSkillSlots)
        {
            var id = build.ActiveSkillSelections.GetValueOrDefault(slot.ID, "");
            if (id.Length == 0)
            { diagnostics.Add(new("warning", "active-skill-unconfigured", $"{slot.Name} has no selected active skill", slot.ID)); continue; }
            if (!skills.TryGetValue(id, out var skill))
            { diagnostics.Add(new("error", "unknown-active-skill", $"Unknown active skill {Quote(id)}", slot.ID)); continue; }
            if (!slot.Choices.Contains(id))
            { diagnostics.Add(new("error", "active-skill-not-allowed", $"{skill.Name} is not allowed in {slot.Name}", slot.ID)); continue; }
            if (skill.Family.Length > 0 && families.TryGetValue(skill.Family, out var earlier))
            { diagnostics.Add(new("error", "duplicate-active-skill-family", $"{skill.Name} can't be equipped alongside {earlier}: both are {skill.Family} variants", slot.ID)); continue; }
            if (skill.Family.Length > 0) { families[skill.Family] = skill.Name; }
            accepted[slot.ID] = skill;
        }
        var chosen = accepted.ToImmutable();
        var (inputs, problems) = Inputs(build, chosen);
        foreach (var slot in pack.ActiveSkillSlots.Where(slot => chosen.ContainsKey(slot.ID))) { batches.Add(ModifierBatch.ActiveSkill(chosen[slot.ID], inputs[slot.ID])); }
        return new(chosen, batches.ToImmutable(), diagnostics.ToImmutable(), inputs, problems);
    }

    private static (ImmutableDictionary<string, ImmutableDictionary<string, double>> Inputs, ImmutableArray<BuildDiagnostic> Problems) Inputs(BuildSnapshot build,
        ImmutableDictionary<string, ActiveSkillDefinition> accepted)
    {
        var diagnostics = ImmutableArray.CreateBuilder<BuildDiagnostic>();
        var ranks = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var (slot, upgrade) in build.SkillUpgrades.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            if (!accepted.TryGetValue(slot, out var skill) || skill.Upgrade is null || upgrade.SkillId != skill.ID || upgrade.Rank < 0 || upgrade.Rank > skill.Upgrade.MaxRank)
            { diagnostics.Add(new("error", "invalid-skill-upgrade", $"Skill upgrade in {Quote(slot)} requires an accepted matching skill and a supported integer rank", slot)); continue; }
            ranks[slot] = upgrade.Rank;
        }
        var mods = SkillModInputSelection.Select(build, accepted);
        diagnostics.AddRange(mods.Diagnostics);
        return (mods.Inputs.ToImmutableDictionary(pair => pair.Key, pair => pair.Value.SetItem(GamePack.SkillUpgradeRankInput, ranks.GetValueOrDefault(pair.Key)), StringComparer.Ordinal),
            diagnostics.ToImmutable());
    }
}
