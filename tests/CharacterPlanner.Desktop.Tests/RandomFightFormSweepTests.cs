using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Globalization;
using CharacterPlanner.Application.Commands;
using CharacterPlanner.Application.Sessions;
using CharacterPlanner.Desktop.ViewModels;
using CharacterPlanner.Simulation;
using CharacterPlanner.Simulation.Tests;

namespace CharacterPlanner.Desktop.Tests;

/// <summary>
/// Random Simulate forms on random builds: a form showing no problem describes a fight the engine runs, and one showing a problem describes a
/// fight it refuses. Each case is its seed's alone. RANDOM_SWEEP_FROM and RANDOM_SWEEP_COUNT choose other seeds, for a longer sweep.
/// </summary>
public sealed class RandomFightFormSweepTests
{
    private static void Fill(SimulateViewModel form, RandomBuilds.Draw draw)
    {
        form.FightLength = draw.Of("4", "9");
        form.Fights = "1";
        form.AverageFight = draw.Chance(0.1);
        form.DriveBuffs = draw.Chance(0.85);
        form.Incoming = draw.Chance(0.7);
        form.IncludeSkills = draw.Chance(0.7);
        form.IncludeShield = draw.Chance(0.15);
        if (draw.Chance(0.8)) { form.Distance = draw.Of("3", "14", "40"); }
        if (draw.Chance(0.3)) { form.Swaps = draw.From(form.SwapOptions); if (!form.SwapWeapons.IsEmpty) { form.SwapWeapon = draw.From(form.SwapWeapons); } }
        if (draw.Chance(0.3)) { form.ClearKills = draw.Of("1", "4", "9"); }
        if (draw.Chance(0.3))
        {
            (form.PeekSeconds, form.CoverSeconds) = (draw.Of("0.5", "3"), draw.Of("0.4", "2"));
            form.LeaveCover = draw.Chance(0.4);
            form.HoldReload = draw.Chance(0.4);
            if (draw.Chance(0.7)) { form.PeekHitPercent = "50"; }
        }
        if (draw.Chance(0.3))
        {
            form.EnemiesAtOnce = draw.Of("2", "5");
            form.EnemiesShrink = draw.Chance(0.3);
        }
        if (draw.Chance(0.2)) { form.FocusSeconds = "2"; }
        if (draw.Chance(0.2)) { form.EnemySpacing = "4"; }
        if (draw.Chance(0.2)) { (form.ArmorKits, form.ArmorKitAtPercent, form.InstantKits) = ("3", "60", draw.Chance(0.4)); }
        if (draw.Chance(0.2)) { form.Grenade = draw.From(form.GrenadeChoices); }
        if (draw.Chance(0.15)) { for (var target = 0; target < 3; target++) { form.SequenceProfile = draw.From(form.TargetProfiles); form.AddTargetCommand.Execute(null); } }
        if (draw.Chance(0.15)) { foreach (var meters in new[] { "8", "30" }) { form.DistanceEntry = meters; form.AddDistanceCommand.Execute(null); } }
        foreach (var use in form.SkillUses.Append(form.GrenadeUse).Where(_ => draw.Chance(0.3)))
        {
            use.When = draw.From(use.WhenChoices);
            if (use.TakesValue) { use.Value = draw.Of("1", "2", "6", ""); }
            else if (use.TakesKey && !use.Keys.IsEmpty) { use.Key = draw.From(use.Keys); }
        }
    }

    // Limits of a build or of its data that only the engine finds. Each says what to change, or what fights can't do yet.
    private static readonly ImmutableHashSet<string> Known = ["distance-required", "incoming-repair-unsupported", "incoming-state-unsupported", "rotation-shared-talent-unsupported", "shield-required",
        "shield-weapon-unsupported", "shot-mechanic-unsupported", "skill-shield-unsupported", "trigger-key-conflict"];

    [Fact]
    public void AFormWithoutAProblemRunsAndOneWithAProblemWouldNot()
    {
        static int Setting(string name, int otherwise) => int.TryParse(Environment.GetEnvironmentVariable(name), out var value) ? value : otherwise;
        var (from, count) = (Setting("RANDOM_SWEEP_FROM", 1), Setting("RANDOM_SWEEP_COUNT", 1000));
        var applier = new OperationApplier(Division);
        var (wrong, limits) = (new ConcurrentBag<string>(), new ConcurrentDictionary<string, int>());
        var ran = 0;
        Parallel.For(from, from + count, seed =>
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            var draw = new RandomBuilds.Draw(seed);
            var build = RandomBuilds.Build(Division.Pack, draw);
            var session = new PlannerSession(Division, PlannerState.Of(build) with { Assumptions = RandomBuilds.Assumptions(Division.Pack, draw) }, applier);
            using var form = new SimulateViewModel(session, new TestPack.QueueDispatcher());
            Fill(form, draw);
            // A "use when" row's own problem leaves nothing to run it by: the row has no time, count or key yet.
            var unfinished = form.Problem is { } text && form.SkillUses.Append(form.GrenadeUse).Any(use => text.StartsWith(use.Name, StringComparison.Ordinal) || text.StartsWith("Choose the talent rule", StringComparison.Ordinal));
            if (unfinished) { return; }
            string? refusal = null;
            try { new SimulationRequest(form.Options()).Run(Division, session.Snapshot.State); Interlocked.Increment(ref ran); }
            catch (SimulationException error) { refusal = $"{error.Code}: {error.Message}"; if (form.Problem is null && Known.Contains(error.Code)) { limits.AddOrUpdate(refusal, 1, (_, times) => times + 1); return; } }
            catch (ArgumentException error) { refusal = error.Message; }
            // Only with the grenade's row unfinished, below another problem.
            catch (InvalidOperationException) when (form.Problem is not null) { return; }
            if (form.Problem is null != refusal is null) { wrong.Add($"seed {seed}: the form says {form.Problem ?? "nothing"}, the fight {refusal ?? "runs"}"); }
        });
        foreach (var (what, times) in limits.OrderBy(pair => pair.Key, StringComparer.Ordinal)) { TestContext.Current.TestOutputHelper?.WriteLine($"plain {times} {what}"); }
        Assert.True(wrong.IsEmpty, $"{wrong.Count} of {count}:\n{string.Join("\n", wrong.Order(StringComparer.Ordinal).Take(20))}");
        Assert.True(ran > count / 8, $"{ran} of {count} ran");
    }
}
