using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Globalization;
using System.Reflection;
using CharacterPlanner.Application.Commands;
using CharacterPlanner.Application.Sessions;
using CharacterPlanner.Application.Tests.Commands;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Desktop.ViewModels;
using CharacterPlanner.Infrastructure.Storage;

namespace CharacterPlanner.Desktop.Tests;

/// <summary>
/// Random edits, undo and redo under an open editor: whatever came before, it shows just what a newly opened editor shows for the same build.
/// Each case is its seed's alone. RANDOM_SWEEP_FROM and RANDOM_SWEEP_COUNT choose other seeds, for a longer sweep.
/// </summary>
public sealed class RandomEditorSweepTests
{
    // The window's own state, and the swap weapon, which stays as chosen while it can.
    private static readonly HashSet<string> Skipped = ["Host", "Message", "CanUndo", "CanRedo", "IsDirty", "Artwork", "SwapWeapon"];

    /// <summary>Every value the editor's view models show, by where it is.</summary>
    private static SortedDictionary<string, string> Shown(object root)
    {
        var values = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var seen = new Dictionary<object, string>(ReferenceEqualityComparer.Instance);
        void Visit(string path, object? value, int depth)
        {
            switch (value)
            {
                case null: values[path] = "null"; return;
                case string text: values[path] = text; return;
                case bool or Enum: values[path] = value.ToString()!; return;
                case IFormattable number when value.GetType().IsPrimitive || value is decimal: values[path] = number.ToString("R", CultureInfo.InvariantCulture); return;
            }
            if (value is Delegate or Task or System.Windows.Input.ICommand || depth > 14) { return; }
            var type = value.GetType();
            if (value is IEnumerable list)
            {
                if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ImmutableArray<>) && (bool)type.GetProperty("IsDefault")!.GetValue(value)!) { values[path] = "default"; return; }
                var index = 0;
                foreach (var entry in list) { Visit($"{path}[{index++}]", entry, depth + 1); }
                values[path + ".#"] = index.ToString(CultureInfo.InvariantCulture);
                return;
            }
            if (type.Namespace?.StartsWith("CharacterPlanner.Desktop.ViewModels", StringComparison.Ordinal) != true) { return; }
            if (value is ViewModelBase && !seen.TryAdd(value, path)) { values[path] = "^" + seen[value]; return; }
            values[path] = type.Name;
            // What isn't on screen may keep its last values: a hidden figure, a slot that isn't inspected, the tree without a specialization.
            if (type.GetProperty("IsVisible")?.GetValue(value) is false) { values[path + ".IsVisible"] = "False"; return; }
            bool Hidden(string name) => value is SlotViewModel && name is "CoreStats" or "HasCoreStats" or "BrandBonuses" or "HasBrandBonuses" && path != ".Inspected"
                || value is SkillUseViewModel { TakesKey: false } && name is "Key" or "Keys"
                || value is SpecializationTreeViewModel { HubTitle: "" } && name is "HubLeft" or "HubTop";
            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(property => property.GetIndexParameters().Length == 0 && !Skipped.Contains(property.Name) && !Hidden(property.Name)).OrderBy(property => property.Name, StringComparer.Ordinal))
            { Visit($"{path}.{property.Name}", property.GetValue(value), depth + 1); }
        }
        Visit("", root, 0);
        return values;
    }

    /// <summary>Works one of the editor's own controls: picks a choice, ticks a box or presses a button.</summary>
    private static string Use(EditorViewModel editor, RandomEdits draw)
    {
        object part = draw.Whole(0, 9) switch
        {
            < 4 => draw.From([.. editor.SlotGroups.SelectMany(group => group.Slots)]),
            4 or 5 => draw.From(editor.SkillSlots),
            6 => editor.Specialization,
            7 => draw.From([.. editor.AssumptionSections.SelectMany(section => section.Assumptions)]),
            _ => draw.From<object>([editor.Party, .. editor.AccountUpgrades, .. editor.WeaponTabs])
        };
        // Down to one of its parts, now and then.
        while (draw.Chance(0.6))
        {
            ViewModelBase[] parts = [.. part.GetType().GetProperties().Where(property => property.GetIndexParameters().Length == 0).Select(property => property.GetValue(part))
                .SelectMany(value => value is ViewModelBase one ? [one] : value is IEnumerable list and not string ? list.OfType<ViewModelBase>() : []).Where(inner => inner is not EditorViewModel)];
            if (parts.Length == 0) { break; }
            part = draw.From(parts);
        }
        var uses = new List<(string Name, Action Do)>();
        foreach (var property in part.GetType().GetProperties().Where(property => property.GetIndexParameters().Length == 0))
        {
            var name = $"{part.GetType().Name}.{property.Name}";
            if (property.PropertyType == typeof(Choice) && property.SetMethod?.IsPublic == true)
            {
                var choices = part.GetType().GetProperty(property.Name + "s") ?? part.GetType().GetProperty("Choices") ?? part.GetType().GetProperty("BuffChoices");
                if (choices?.GetValue(part) is ImmutableArray<Choice> { IsDefaultOrEmpty: false } all) { var pick = draw.From(all); uses.Add(($"{name} = {pick.Id}", () => property.SetValue(part, pick))); }
            }
            else if (property.PropertyType == typeof(bool) && property.SetMethod?.IsPublic == true) { var tick = draw.Chance(0.5); uses.Add(($"{name} = {tick}", () => property.SetValue(part, tick))); }
            else if (property.GetValue(part) is CommunityToolkit.Mvvm.Input.IRelayCommand command and not CommunityToolkit.Mvvm.Input.IAsyncRelayCommand && !command.GetType().IsGenericType && command.CanExecute(null))
            { uses.Add((name, () => command.Execute(null))); }
        }
        if (uses.Count == 0) { return ""; }
        var use = draw.From(uses);
        use.Do();
        return use.Name;
    }

    private static async Task Settle(EditorViewModel editor, TestPack.QueueDispatcher dispatcher)
    {
        // Showing one result can start the next, so it's settled once a pass starts nothing.
        Task[] Running() => [editor.Resolution, editor.InspectedResolution, editor.PreviewResolution, editor.Picker?.Comparison ?? Task.CompletedTask];
        for (Task[] awaited = []; !awaited.SequenceEqual(Running()) || dispatcher.PendingCount > 0;)
        {
            dispatcher.RunPending();
            await Task.WhenAll(awaited = Running());
            dispatcher.RunPending();
        }
    }

    private static async Task Case(int seed, string folder, ConcurrentDictionary<string, int> differences, ConcurrentDictionary<string, int> uses)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        var draw = new RandomEdits(Division.Pack, seed);
        var applier = new OperationApplier(Division);
        var session = new PlannerSession(Division, PlannerState.Of(BuildSnapshot.Create(Division.Pack)), applier);
        var dispatcher = new TestPack.QueueDispatcher();
        using var editor = new EditorViewModel(session, new FileBuildLibrary(folder), dispatcher);
        (editor.Simulate.IncludeSkills, editor.Simulate.Incoming) = (true, true);
        var codes = new List<string>();
        for (var round = 0; round < 6; round++)
        {
            for (var step = 0; step < 15; step++)
            {
                var revision = session.Snapshot.Revision;
                if (editor.Picker is { } open && draw.Chance(0.4))
                {
                    if (draw.Chance(0.6) && !open.Rows.IsEmpty) { open.Highlighted = draw.From(open.Rows); }
                    else if (draw.Chance(0.3)) { open.Search = draw.From(["", "ar", "zzz"]); }
                    else if (draw.Chance(0.3)) { open.SortBy = draw.From(open.SortOptions); }
                    else if (draw.Chance(0.5) && !open.Rarities.IsEmpty) { open.Rarity = draw.From(open.Rarities); }
                    else { editor.Browse(null); }
                }
                else if (draw.Chance(0.1))
                {
                    var use = draw.From(editor.Simulate.SkillUses);
                    use.When = draw.From(use.WhenChoices);
                    if (use.TakesValue) { use.Value = draw.From(["", "2", "9"]); }
                }
                else if (draw.Chance(0.4)) { var used = Use(editor, draw); if (used.Length > 0) { uses.AddOrUpdate(used.Split(' ')[0], 1, (_, count) => count + 1); } }
                else if (draw.Chance(0.15)) { session.Undo(revision); }
                else if (draw.Chance(0.1)) { session.Redo(revision); }
                else { session.Apply([draw.Operation(session.Snapshot.State, codes)], revision, EditOrigin.Session); }
                if (draw.Chance(0.5)) { dispatcher.RunPending(); }
                if (draw.Chance(0.2)) { await Settle(editor, dispatcher); }
                // The open picker takes the tiles' place.
                if (editor.Picker is null && draw.Chance(0.2)) { editor.Inspect(draw.From<object>([.. editor.SlotGroups.SelectMany(group => group.Slots), .. editor.SkillSlots, editor.Specialization])); }
            }
            codes.Add(ShareCode.Encode(session.Snapshot.State.Build));
            await Settle(editor, dispatcher);
            var other = new TestPack.QueueDispatcher();
            using var fresh = new EditorViewModel(new PlannerSession(Division, session.Snapshot.State, applier), new FileBuildLibrary(folder), other);
            switch (editor.Inspected)
            {
                case SlotViewModel slot: fresh.Inspect(fresh.Slot(slot.Id)); break;
                case SkillSlotViewModel skill: fresh.Inspect(fresh.SkillSlots.Single(entry => entry.Id == skill.Id)); break;
                case SpecializationViewModel: fresh.Inspect(fresh.Specialization); break;
            }
            (fresh.Simulate.IncludeSkills, fresh.Simulate.Incoming) = (true, true);
            foreach (var (use, copy) in editor.Simulate.SkillUses.Zip(fresh.Simulate.SkillUses)) { (copy.When, copy.Value, copy.Key) = (use.When, use.Value, use.Key); }
            if (editor.Picker is { } picker)
            {
                fresh.Browse(fresh.Slot(picker.SlotId));
                (fresh.Picker!.Search, fresh.Picker.Rarity, fresh.Picker.Family, fresh.Picker.SortBy) = (picker.Search, picker.Rarity, picker.Family, picker.SortBy);
                await Settle(fresh, other);
                if (picker.Highlighted is { } row) { fresh.Picker.Highlighted = fresh.Picker.Rows.Single(entry => entry.Id == row.Id); }
            }
            await Settle(fresh, other);
            var (expected, actual) = (Shown(fresh), Shown(editor));
            foreach (var path in expected.Keys.Union(actual.Keys).Where(path => expected.GetValueOrDefault(path) != actual.GetValueOrDefault(path)))
            {
                var place = System.Text.RegularExpressions.Regex.Replace(path, @"\[\d+\]", "[]");
                if (differences.AddOrUpdate(place, 1, (_, count) => count + 1) == 1)
                { TestContext.Current.TestOutputHelper?.WriteLine($"plain seed {seed} round {round} {path}: fresh '{expected.GetValueOrDefault(path)}', open '{actual.GetValueOrDefault(path)}'"); }
            }
        }
    }

    [Fact]
    public async Task AnOpenEditorShowsWhatANewOneWould()
    {
        static int Setting(string name, int otherwise) => int.TryParse(Environment.GetEnvironmentVariable(name), out var value) ? value : otherwise;
        var (from, count) = (Setting("RANDOM_SWEEP_FROM", 1), Setting("RANDOM_SWEEP_COUNT", 12));
        var folder = Path.Combine(Path.GetTempPath(), "editor-sweep-" + Guid.NewGuid().ToString("N"));
        var differences = new ConcurrentDictionary<string, int>();
        var uses = new ConcurrentDictionary<string, int>();
        await Parallel.ForAsync(from, from + count, async (seed, _) =>
        {
            try { await Case(seed, folder, differences, uses); }
            catch (Exception error) { throw new InvalidOperationException($"seed {seed}", error); }
        });
        foreach (var (what, times) in uses.OrderBy(pair => pair.Key, StringComparer.Ordinal)) { TestContext.Current.TestOutputHelper?.WriteLine($"plain used {what}: {times}"); }
        Assert.True(differences.IsEmpty, string.Join("\n", differences.OrderByDescending(pair => pair.Value).Take(60).Select(pair => $"{pair.Value} {pair.Key}")));
    }
}
