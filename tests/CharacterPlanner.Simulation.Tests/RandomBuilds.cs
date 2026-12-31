using System.Collections.Immutable;
using System.Globalization;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;
using CharacterPlanner.Simulation;

namespace CharacterPlanner.Simulation.Tests;

/// <summary>Random whole builds and assumptions for the sweeps, each its seed's alone. The desktop's fight form sweep links this file too.</summary>
internal static class RandomBuilds
{
    // Most fights with these refuse, so a build picking them freely would seldom fight.
    private static readonly ImmutableHashSet<string> Refused = ["augment_echo", "augment_paradox"];

    internal sealed class Draw(int seed)
    {
        private readonly Random random = new(seed);
        public bool Chance(double chance) => random.NextDouble() < chance;
        public T Of<T>(params ReadOnlySpan<T> choices) => choices[random.Next(choices.Length)];
        public T From<T>(IReadOnlyList<T> choices) => choices[random.Next(choices.Count)];
        public int Whole(int from, int below) => random.Next(from, below);
        public double Fraction() => random.NextDouble();
    }

    internal static BuildSnapshot Build(GamePack game, Draw draw)
    {
        var build = BuildSnapshot.Create(game);
        var set = draw.Chance(0.6) ? draw.From(game.Sets).ID : "";
        var exotics = new HashSet<bool>();
        foreach (var slot in game.Slots)
        {
            if (slot.ID != "primary_weapon" && draw.Chance(0.1)) { continue; }
            var choices = game.Items.Where(item => item.Slot == slot.ID).ToArray();
            // A set's own pieces, or a weapon with a name, come up often enough to meet their rules.
            var liked = choices.Where(item => slot.Weapon ? item.Tags.Contains("named") || item.Tags.Contains("exotic") : item.Tags.Any(tag => set.Length > 0 && tag.EndsWith(set, StringComparison.Ordinal))).ToArray();
            var item = draw.From(liked.Length > 0 && draw.Chance(slot.Weapon ? 0.4 : 0.75) ? liked : choices);
            // One exotic weapon and one exotic piece of gear.
            if (item.Tags.Contains("exotic") && !exotics.Add(slot.Weapon)) { item = draw.From(choices.Where(other => !other.Tags.Contains("exotic")).ToArray()); }
            build = build.WithEquipment(slot.ID, item.ID);
            var prototype = PrototypeRules.Eligible(game, item, slot.ID) && draw.Chance(0.2);
            if (prototype)
            {
                var augment = draw.From(game.Prototype!.Augments.Where(entry => !Refused.Contains(entry.ID)).ToArray());
                build = build.WithPrototype(slot.ID, new(item.ID, augment.ID, draw.Whole(1, (int)augment.Levels + 1)));
            }
            if (item.Upgrade is { } upgrade && draw.Chance(0.4)) { build = build.WithEquipmentUpgrade(slot.ID, item.ID, upgrade.MaxRank); }
            foreach (var roll in item.AttributeSlots.Where(entry => !entry.Choices.IsEmpty && draw.Chance(0.9)))
            {
                var choice = draw.From(roll.Choices);
                var bounds = PrototypeRules.RollBounds(game.Attributes.Single(entry => entry.ID == choice.AttributeID), choice, prototype);
                build = build.WithAttributeRoll(slot.ID, roll.ID, new(choice.AttributeID, bounds.Highest()));
            }
            foreach (var talent in item.TalentSlots.Where(entry => !entry.Choices.IsEmpty)) { build = build.WithTalentSelection(slot.ID, talent.ID, draw.From(talent.Choices)); }
            foreach (var mod in item.ModSlots.Where(entry => entry.Choices.Any(choice => !Refused.Contains(choice)) && draw.Chance(0.6)))
            {
                var id = draw.From(mod.Choices.Where(entry => !Refused.Contains(entry)).ToArray());
                build = build.WithModSelection(slot.ID, mod.ID, id);
                if (game.Mods.Single(entry => entry.ID == id).RollAttributeID is { Length: > 0 } rolled) { build = build.WithModRoll(slot.ID, mod.ID, game.Attributes.Single(entry => entry.ID == rolled).Max); }
            }
        }
        var family = "";
        foreach (var slot in game.ActiveSkillSlots.Where(_ => draw.Chance(0.9)))
        {
            var skill = draw.From(game.ActiveSkills.Where(entry => slot.Choices.Contains(entry.ID) && entry.Family != family).ToArray());
            family = skill.Family;
            build = build.WithActiveSkillSelection(slot.ID, skill.ID);
            if (skill.Upgrade is { } upgrade && draw.Chance(0.4)) { build = build.WithSkillUpgrade(slot.ID, skill.ID, upgrade.MaxRank); }
            foreach (var mod in skill.ModSlots.Where(entry => !entry.Choices.IsEmpty && draw.Chance(0.5)))
            {
                var choice = draw.From(mod.Choices);
                build = build.WithSkillMod(slot.ID, skill.ID, mod.ID, new(choice.ID, choice.Max));
            }
        }
        if (draw.Chance(0.4)) { foreach (var upgrade in game.AccountUpgrades) { build = build.WithAccountUpgrade(upgrade.ID, Math.Min(upgrade.MaxRank, 50)); } }
        if (draw.Chance(0.2))
        {
            var allies = AllyEffectSource.In(game).Select(source => source.Effect).ToArray();
            PartyEffect Ally(AllyEffect effect) => new(effect.ID, effect.Modifiers.ToImmutableDictionary(modifier => modifier.Stat, _ => 0.1), true);
            build = build.WithParty([new("Ally", "", 1_000_000, [Ally(draw.From(allies))])]);
        }
        if (!draw.Chance(0.8)) { return build; }
        var specialization = draw.From(game.Specializations);
        build = build.WithSpecialization(specialization.ID);
        // As many nodes as the points buy, in no order but that each comes after those it needs.
        var spent = new Dictionary<string, long>();
        if (draw.Chance(0.6))
        {
            foreach (var node in specialization.Nodes.Where(_ => draw.Chance(0.7)))
            {
                var budgets = new List<SpecializationBudgetDefinition>();
                for (var id = node.BudgetID; id.Length > 0; id = budgets[^1].ParentID) { budgets.Add(specialization.Budgets.Single(budget => budget.ID == id)); }
                if (!node.Prerequisites.All(build.SpecializationNodeSelections.Contains) || budgets.Any(budget => spent.GetValueOrDefault(budget.ID) + node.Cost > budget.Points)) { continue; }
                foreach (var budget in budgets) { spent[budget.ID] = spent.GetValueOrDefault(budget.ID) + node.Cost; }
                build = build.WithSpecializationNode(node.ID, true);
            }
        }
        return build;
    }

    internal static ImmutableDictionary<string, string> Assumptions(GamePack game, Draw draw)
    {
        string Text(double value) => value.ToString(CultureInfo.InvariantCulture);
        var context = ImmutableDictionary<string, string>.Empty.SetItem(GamePack.WeaponSlotSelector, "primary_weapon").SetItem("enemy_target", Text(draw.Whole(1, 9))).SetItem("enemy_difficulty", Text(draw.Whole(1, 5)))
            .SetItem("practical_hit_rate", draw.Of("50", "90", "100")).SetItem("practical_headshot_share", draw.Of("0", "30", "100"));
        // Half the cases keep the defaults otherwise; the rest set some of the settings, or most of them.
        var share = draw.Of(0, 0, 0.2, 0.8);
        foreach (var selector in game.Selectors.Where(entry => entry.ID != "fight_context" && !entry.Values.IsEmpty && !context.ContainsKey(entry.ID)))
        { if (draw.Chance(share)) { context = context.SetItem(selector.ID, draw.From(selector.Values)); } }
        foreach (var input in game.NumericContextInputs.Where(entry => entry.ID != DummyFightOptions.AttackersInput && !context.ContainsKey(entry.ID)))
        {
            if (!draw.Chance(share)) { continue; }
            var value = input.Snap(input.Min + Math.Floor(draw.Fraction() * Math.Floor((input.Max - input.Min) / input.Step)) * input.Step);
            if (input.Accepts(value)) { context = context.SetItem(input.ID, Text(value)); }
        }
        return context;
    }
}
