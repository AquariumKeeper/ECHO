using System.Collections.Concurrent;
using System.Collections.Immutable;
using CharacterPlanner.Application.Commands;
using CharacterPlanner.Application.Sessions;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;

namespace CharacterPlanner.Application.Tests.Commands;

/// <summary>
/// Random edits through a session on the committed pack: an edit is taken or refused with a reason, reports exactly what it changed, undoes and
/// redoes to the same state, and leaves a build that resolves, saves and shares. Each case is its seed's alone, so a failure names the seed
/// to run again. RANDOM_SWEEP_FROM and RANDOM_SWEEP_COUNT choose other seeds, for a longer sweep.
/// </summary>
public sealed class RandomEditSweepTests
{
    private static readonly GamePack Pack = Division.Rules;

    private static string Text(PlannerState state) => string.Join("\n", DocumentPaths.Flatten(state).OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{pair.Key}: {pair.Value}"));

    private static void Same(string expected, string actual, string what) { if (expected != actual) { throw new InvalidOperationException($"{what}:\n{string.Join("\n", expected.Split('\n').Except(actual.Split('\n')).Select(line => "- " + line).Concat(actual.Split('\n').Except(expected.Split('\n')).Select(line => "+ " + line)))}"); } }

    private static void Case(int seed, ConcurrentDictionary<string, int> seen)
    {
        var draw = new RandomEdits(Pack, seed);
        var session = new PlannerSession(Division.Pack, Division.State(), Division.Applier);
        var states = new List<string> { Text(session.Snapshot.State) };
        var codes = new List<string>();
        for (var step = 0; step < 90; step++)
        {
            var before = session.Snapshot;
            ImmutableArray<BuildOperation> batch = [.. Enumerable.Range(0, draw.Chance(0.1) ? 3 : 1).Select(_ => draw.Operation(before.State, codes))];
            var what = $"step {step}, {string.Join(" + ", batch)}";
            var result = session.Apply(batch, before.Revision, EditOrigin.Desktop);
            var after = session.Snapshot;
            foreach (var kind in batch.Select(operation => operation.Kind)) { seen.AddOrUpdate($"{(result.Succeeded ? "ok" : "no")} {kind}", 1, (_, count) => count + 1); }
            if (!result.Succeeded)
            {
                foreach (var error in result.OperationErrors) { seen.AddOrUpdate($"refused {error.Code}", 1, (_, count) => count + 1); }
                if (!ReferenceEquals(before, after)) { throw new InvalidOperationException($"{what}: a refused edit changed the session"); }
                continue;
            }
            // The report names exactly what changed.
            var (set, cleared) = DocumentPaths.Diff(DocumentPaths.Flatten(before.State), DocumentPaths.Flatten(after.State));
            var reported = result.Changes.SelectMany(change => change.Set.Concat(change.Cleared)).ToHashSet();
            if (set.Concat(cleared).FirstOrDefault(path => !reported.Contains(path)) is { } missed) { throw new InvalidOperationException($"{what}: {missed} changed unreported"); }
            if (batch.Length == 1 && !reported.SetEquals(set.Concat(cleared))) { throw new InvalidOperationException($"{what}: reported a change that didn't happen"); }
            // The same edit again leaves the build as it is, but for a clear, which may have nothing left to clear.
            if (batch.Length == 1 && Division.Applier.Apply(after.State, batch) is { Succeeded: true } again) { Same(Text(after.State), Text(again.State), $"{what}, twice"); }
            states.Add(Text(after.State));
            if (step % 9 == 0) { Check(after.State, what, seen); if (codes.Count < 4) { codes.Add(ShareCode.Encode(after.State.Build)); } }
        }
        Check(session.Snapshot.State, "at the end", seen);
        for (var index = states.Count - 2; index >= 0; index--)
        {
            Assert.True(session.Undo(session.Snapshot.Revision).Succeeded);
            Same(states[index], Text(session.Snapshot.State), $"undo to {index}");
        }
        for (var index = 1; index < states.Count; index++)
        {
            Assert.True(session.Redo(session.Snapshot.Revision).Succeeded);
            Same(states[index], Text(session.Snapshot.State), $"redo to {index}");
        }
    }

    private static void Check(PlannerState state, string what, ConcurrentDictionary<string, int> seen)
    {
        var text = Text(PlannerState.Of(state.Build));
        Same(text, Text(PlannerState.Of(BuildDocument.Decode(BuildDocument.Encode(state.Build)))), $"{what}, saved and opened");
        Same(Text(PlannerState.Of(state.Build with { Party = [] })), Text(PlannerState.Of(ShareCode.Decode(ShareCode.Encode(state.Build)) with { Party = [] })), $"{what}, shared");
        var resolved = BuildResolver.Resolve(Division.Pack, state.Build, state.Assumptions);
        foreach (var diagnostic in resolved.Diagnostics) { seen.AddOrUpdate($"diagnostic {diagnostic.Severity} {diagnostic.Code}", 1, (_, count) => count + 1); }
        if (resolved.Calculation.Stats.FirstOrDefault(stat => !double.IsFinite(stat.Value)) is { Key: { } bad }) { throw new InvalidOperationException($"{what}: {bad} isn't finite"); }
        if (resolved.BuildOutputs.FirstOrDefault(output => !double.IsFinite(output.Value)) is { } output) { throw new InvalidOperationException($"{what}: {output.Id} isn't finite"); }
        foreach (var tile in resolved.ActiveSkillPreviews.Values.SelectMany(preview => preview.Outputs).Where(tile => !double.IsFinite(tile.Value))) { throw new InvalidOperationException($"{what}: {tile.Id} isn't finite"); }
    }

    [Fact]
    public void RandomEditsHoldTogether()
    {
        static int Setting(string name, int otherwise) => int.TryParse(Environment.GetEnvironmentVariable(name), out var value) ? value : otherwise;
        var (from, count) = (Setting("RANDOM_SWEEP_FROM", 1), Setting("RANDOM_SWEEP_COUNT", 150));
        var seen = new ConcurrentDictionary<string, int>();
        var failures = new ConcurrentBag<string>();
        Parallel.For(from, from + count, seed =>
        {
            try { Case(seed, seen); }
            catch (Exception error) { failures.Add($"seed {seed}: {error.GetType().Name}: {error.Message}"); }
        });
        foreach (var (what, times) in seen.OrderBy(pair => pair.Key, StringComparer.Ordinal)) { TestContext.Current.TestOutputHelper?.WriteLine($"plain {what}: {times}"); }
        Assert.True(failures.IsEmpty, $"{failures.Count} of {count} failed:\n{string.Join("\n", failures.Order(StringComparer.Ordinal).Take(20))}");
    }
}
