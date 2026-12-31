using CharacterPlanner.Application.Commands;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Application.Tests.Commands;

/// <summary>Random edits to a build on a pack, each its seed's alone: mostly ones the build takes, some it must refuse. The Desktop tests link this file.</summary>
internal sealed class RandomEdits(GamePack pack, int seed)
{
    private readonly Random random = new(seed);
    public bool Chance(double chance) => random.NextDouble() < chance;
    public T From<T>(IReadOnlyList<T> choices) => choices[random.Next(choices.Count)];
    public int Whole(int from, int below) => random.Next(from, below);
    public double Fraction() => random.NextDouble();
    /// <summary>An ID from the list, or now and then one that isn't in it.</summary>
    public string Id(IEnumerable<string> ids) => ids.ToArray() is { Length: > 0 } all && !Chance(0.03) ? From(all) : From(["", "no_such_id", "primary_weapon", " "]);
    /// <summary>No roll, one in or near the range, or a number no roll takes.</summary>
    public double? Roll(double min, double max) => Whole(0, 10) switch
    {
        < 5 => null,
        < 9 => min + (max - min) * (Fraction() * 1.1 - 0.05),
        _ => From([0, -1, 1e300, double.NaN, double.PositiveInfinity, double.Epsilon])
    };
    public long Rank(long max) => From([0, 1, max, max, max + 1, -1, Whole(0, (int)Math.Min(max, 1000) + 1)]);

    private static readonly string[] Names = ["Sam", "sam ", "Alex", "Kim", "İpek", "  ", "🙂"];

    public BuildOperation Operation(PlannerState state, IReadOnlyList<string> codes)
    {
        var build = state.Build;
        var clear = Chance(0.12);
        var slot = Id(pack.Slots.Select(entry => entry.ID));
        var item = pack.Items.FirstOrDefault(entry => entry.ID == build.Equipment.GetValueOrDefault(slot));
        var skillSlot = Id(pack.ActiveSkillSlots.Select(entry => entry.ID));
        var skill = pack.ActiveSkills.FirstOrDefault(entry => entry.ID == build.ActiveSkillSelections.GetValueOrDefault(skillSlot));
        var tree = pack.Specializations.FirstOrDefault(entry => entry.ID == build.SpecializationId);
        switch (Whole(0, 24))
        {
            case 0: return Chance(0.5) ? new NameOperation(From(["My build", "", "  ", "İ\"\\\n🙂", new string('x', 300)])) : new NotesOperation(From(["", "Some notes\r\n– here", "\u0001"]));
            case 1 or 2 or 3 or 4: return clear ? EquipmentOperation.Cleared(slot) : new EquipmentOperation(slot, Id(pack.Items.Where(entry => entry.Slot == slot || Chance(0.0005)).Select(entry => entry.ID)));
            case 5 or 6 or 7:
                var rolled = item?.AttributeSlots is { Length: > 0 } rolls ? From(rolls) : null;
                if (clear) { return AttributeOperation.Cleared(slot, rolled?.ID ?? "core_1"); }
                var attribute = pack.Attributes.FirstOrDefault(entry => entry.ID == Id(rolled?.Choices.Select(choice => choice.AttributeID) ?? []));
                return new AttributeOperation(slot, rolled?.ID ?? "core_1", attribute?.ID ?? "no_such_id", Roll(attribute?.Min ?? 0, attribute?.Max ?? 1));
            case 8 or 9:
                var modded = item?.ModSlots is { Length: > 0 } modSlots ? From(modSlots) : null;
                return clear ? ModOperation.Cleared(slot, modded?.ID ?? "mod") : new ModOperation(slot, modded?.ID ?? "mod", Id(modded?.Choices ?? []));
            case 10:
                var target = item?.ModSlots is { Length: > 0 } targets ? From(targets).ID : "mod";
                return clear ? ModRollOperation.Cleared(slot, target) : new ModRollOperation(slot, target, Roll(0, 0.2));
            case 11 or 12:
                var talent = item?.TalentSlots is { Length: > 0 } talents ? From(talents) : null;
                return clear ? TalentOperation.Cleared(slot, talent?.ID ?? "talent") : new TalentOperation(slot, talent?.ID ?? "talent", Id(talent?.Choices ?? []));
            case 13 or 14: return clear ? ActiveSkillOperation.Cleared(skillSlot) : new ActiveSkillOperation(skillSlot, Id(pack.ActiveSkills.Select(entry => entry.ID)));
            case 15: return clear ? SkillUpgradeOperation.Cleared(skillSlot) : new SkillUpgradeOperation(skillSlot, Rank(skill?.Upgrade?.MaxRank ?? 30));
            case 16:
                var place = skill?.ModSlots is { Length: > 0 } places ? From(places) : null;
                if (clear) { return SkillModOperation.Cleared(skillSlot, place?.ID ?? "mod"); }
                var choice = Id(place?.Choices.Select(entry => entry.ID) ?? []);
                var definition = place?.Choices.FirstOrDefault(entry => entry.ID == choice);
                return new SkillModOperation(skillSlot, place?.ID ?? "mod", choice, Roll(definition?.Min ?? 0, definition?.Max ?? 1));
            case 17: return clear ? SpecializationOperation.Cleared() : new SpecializationOperation(Id(pack.Specializations.Select(entry => entry.ID)));
            case 18: return new SpecializationNodeOperation(Id(tree?.Nodes.Select(node => node.ID) ?? []), Chance(0.8));
            case 19:
                if (Chance(0.5)) { return new EquipmentUpgradeOperation(slot, item?.ID ?? "no_such_id", Rank(item?.Upgrade?.MaxRank ?? 30)); }
                var watch = From(pack.AccountUpgrades);
                return new AccountUpgradeOperation(Id([watch.ID]), Rank(watch.MaxRank));
            case 20:
                var augment = From(pack.Prototype!.Augments);
                return clear ? PrototypeOperation.Cleared(slot) : new PrototypeOperation(slot, Chance(0.2) ? null : Id([augment.ID]), Chance(0.5) ? null : Rank(augment.Levels));
            case 21 or 22:
                if (Chance(0.5))
                {
                    var selector = From(pack.Selectors);
                    return clear ? ContextOperation.Cleared(selector.ID) : new ContextOperation(selector.ID, null, Id(selector.Values));
                }
                var input = From(pack.NumericContextInputs);
                return clear ? ContextOperation.Cleared(input.ID) : new ContextOperation(input.ID, Chance(0.7) ? input.Snap(input.Min + Fraction() * (input.Max - input.Min)) : Roll(input.Min, input.Max));
            default:
                var name = From(Names);
                if (Chance(0.5)) { return new PartyBuffOperation(name, Id(PartyEffectSelection.Definitions(pack).Keys), Chance(0.7)); }
                return clear ? PartyMemberOperation.Cleared(name) : Whole(0, 3) switch
                {
                    0 => new PartyMemberOperation(name, From([.. codes, "not a code"])),
                    1 => new PartyMemberOperation(name, null, Roll(0, 2_000_000)),
                    _ => new PartyMemberOperation(name)
                };
        }
    }
}
