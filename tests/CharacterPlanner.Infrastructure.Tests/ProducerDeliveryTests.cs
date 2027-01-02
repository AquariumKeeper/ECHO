using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CharacterPlanner.Infrastructure.Tests;

public sealed class ProducerDeliveryTests
{
    private static readonly string Data = typeof(ProducerDeliveryTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(attribute => attribute.Key == "CommittedDataRoot").Value!;
    private static string Pack => Path.Combine(Data, "packs", "division-2");
    private static string Delivery => Path.Combine(Data, "deliveries", "division-2");

    // The assembly's source evidence (whatever the latest candidate cites: extracted game files, reviews, earlier handoffs) stays in the data project; only its hashes are pinned here,
    // through assembly.json and the evidence packet.
    private const string Evidence = "support/evidence/";

    [Theory]
    [InlineData("IN_GAME_CHECKLIST.md")]
    [InlineData("CLEAN_MACHINE_CHECK.md")]
    public void ReleaseDocsNameTheBundledPack(string document)
    {
        // These ship or guide a release, and by hand they drift a candidate at a time.
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Pack, "manifest.json")));
        var version = manifest.RootElement.GetProperty("version").GetString()!;
        var candidate = string.Join('.', version.Split('.')[^3..]);
        var text = File.ReadAllText(Path.Combine(Data, "..", "docs", document));
        Assert.Contains(candidate, text, StringComparison.Ordinal);
        // A doc that gives the whole version, date and all, gives this one: the date moves with the candidate too.
        foreach (System.Text.RegularExpressions.Match named in System.Text.RegularExpressions.Regex.Matches(text, @"y8s\d+(\.\d+)?-pve\.\d{4}-\d{2}-\d{2}\.[\w-]+\.candidate\.\d+"))
        { Assert.Equal(version, named.Value); }
    }

    [Fact]
    public void AdoptedDeliveryMatchesItsPinnedManifestAndEveryOutput()
    {
        Assert.Equal("25c0683e7e6dfa6939c211a2f9228467a80982d6bb2ab4d1a061bf4d9b90716b", Hash(Path.Combine(Pack, "manifest.json")));
        Assert.Equal("9131d877f88f45fafb90e0fef5ba53e36dd4d277712f7a6ca5f63389c1bbc51e", Hash(Path.Combine(Delivery, "assembly.json")));
        using var assembly = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Delivery, "assembly.json")));
        Assert.True(assembly.RootElement.GetProperty("complete_pack_assembled").GetBoolean());
        Assert.False(assembly.RootElement.GetProperty("complete_native_source_derivation").GetBoolean());
        var outputs = assembly.RootElement.GetProperty("outputs").EnumerateObject().ToArray();
        Assert.Equal(78, outputs.Length);
        var evidence = outputs.Where(output => output.Name.StartsWith(Evidence, StringComparison.Ordinal)).ToArray();
        Assert.Equal(53, evidence.Length);
        Assert.Equal("d0c841b786891a727e2d54faf1e14979c075298fabe9a5fa2bb197cfc5e18787",
            evidence.Single(output => output.Name == Evidence + "packet.json").Value.GetProperty("sha256").GetString());
        var adopted = outputs.Except(evidence).ToArray();
        foreach (var output in adopted)
        {
            var inPack = output.Name.StartsWith("pack/", StringComparison.Ordinal);
            var root = inPack ? Pack : Delivery;
            var relative = inPack ? output.Name[5..] : output.Name;
            var path = Path.GetFullPath(Path.Combine(root, relative));
            Assert.StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar, path, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(output.Value.GetProperty("bytes").GetInt64(), new FileInfo(path).Length);
            Assert.Equal(output.Value.GetProperty("sha256").GetString(), Hash(path));
        }
        var actual = Directory.EnumerateFiles(Pack, "*", SearchOption.AllDirectories).Select(path => "pack/" + Relative(Pack, path))
            .Concat(Directory.EnumerateFiles(Delivery, "*", SearchOption.AllDirectories).Select(path => Relative(Delivery, path)))
            .Where(path => path != "assembly.json").Order(StringComparer.Ordinal);
        Assert.Equal(adopted.Select(output => output.Name).Order(StringComparer.Ordinal), actual);
    }

    [Fact]
    public void TheTalentOverlayReportPinsItsInputsAndOwnerDecisions()
    {
        using var report = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Delivery, "reports", "talent-overlay.json")));
        var root = report.RootElement;
        Assert.True(root.GetProperty("ok").GetBoolean());
        Assert.Equal("25c0683e7e6dfa6939c211a2f9228467a80982d6bb2ab4d1a061bf4d9b90716b", root.GetProperty("pack_manifest_sha256").GetString());
        // This sits on weapon-sockets.candidate.1, adopted with it.
        Assert.Equal("effcdba9e249db4dd80f6b49c9255ae4ac56e76a4559ec5e0ebb17df774b622b", root.GetProperty("base_manifest_sha256").GetString());
        Assert.Equal(Hash(Path.Combine(Delivery, "overlay-plan.json")), root.GetProperty("overlay_plan_sha256").GetString());
        // Seven new items, Run and Gun's settings and triggers, the Bulldog holster gone, and corrections to five pieces of gear, four named weapons and pistols' talents.
        Assert.Equal(66, root.GetProperty("changes").GetArrayLength());
        Assert.True(root.GetProperty("assets_sha256_unchanged").GetBoolean());
        Assert.True(root.GetProperty("presentation_and_share_bytes_unchanged").GetBoolean());
        // Every row of these collections that differs from the base or is new is one the plan names, and every one it names does; a row is gone exactly when the
        // plan removes it, and the base's others keep their order. That nothing else in either document moved is ADocumentChangesOnlyByItsOverlayRows's to say.
        var plan = JsonNode.Parse(File.ReadAllBytes(Path.Combine(Delivery, "overlay-plan.json")))!["changes"]!.AsArray();
        // The report says stats, and talents, are unchanged exactly when the plan names no row of theirs (this one names both).
        bool Names(string collection) => plan.Any(change => change!["document"]!.GetValue<string>() == "rules.json" && change["collection"]!.GetValue<string>() == collection);
        Assert.Equal(!Names("stats"), root.GetProperty("stats_unchanged").GetBoolean());
        Assert.Equal(!Names("talents"), root.GetProperty("talent_modifiers_unchanged").GetBoolean());
        foreach (var collection in new[] { "stats", "talents", "sets", "mods", "items", "numericInputs", "selectors" })
        {
            JsonArray Rows(string path) => JsonNode.Parse(File.ReadAllBytes(Path.Combine(path, "rules.json")))![collection]!.AsArray();
            var (before, after) = (Rows(Path.Combine(Delivery, "support", "base-pack")), Rows(Pack));
            var ids = before.Select(row => row!["id"]!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
            var removed = plan.Where(change => change!["document"]!.GetValue<string>() == "rules.json" && change["collection"]!.GetValue<string>() == collection
                    && change["op"]!.GetValue<string>() == "remove")
                .Select(change => change!["before"]!["id"]!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
            var afterIDs = after.Select(row => row!["id"]!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
            Assert.Equal(removed.Order(StringComparer.Ordinal), ids.Where(id => !afterIDs.Contains(id)).Order(StringComparer.Ordinal));
            Assert.Equal(before.Select(row => row!["id"]!.GetValue<string>()).Where(id => !removed.Contains(id)),
                after.Select(row => row!["id"]!.GetValue<string>()).Where(ids.Contains));
            var old = before.ToDictionary(row => row!["id"]!.GetValue<string>(), row => row, StringComparer.Ordinal);
            var differing = after.Where(row => !old.TryGetValue(row!["id"]!.GetValue<string>(), out var was) || !JsonNode.DeepEquals(was, row))
                .Select(row => row!["id"]!.GetValue<string>()).Order(StringComparer.Ordinal);
            var named = plan.Where(change => change!["document"]!.GetValue<string>() == "rules.json" && change["collection"]!.GetValue<string>() == collection
                    && change["op"]!.GetValue<string>() != "remove")
                .Select(change => change!["after"]!["id"]!.GetValue<string>()).Order(StringComparer.Ordinal);
            Assert.Equal(named, differing);
        }
        Assert.False(root.GetProperty("runtime_verified").GetBoolean());
    }

    [Theory]
    [InlineData("rules.json")]
    [InlineData("simulation.json")]
    [InlineData("presentation.json")]
    public void ADocumentChangesOnlyByItsOverlayRows(string file)
    {
        // The delivery holds the pack this overlay was built on, and that pack was adopted by its own hash, so undoing this overlay's rows
        // must give it back. Nothing else may have moved.
        var adopted = JsonNode.Parse(File.ReadAllBytes(Path.Combine(Pack, file)))!;
        var before = JsonNode.Parse(File.ReadAllBytes(Path.Combine(Delivery, "support", "base-pack", file)))!;
        var plan = JsonNode.Parse(File.ReadAllBytes(Path.Combine(Delivery, "overlay-plan.json")))!;
        foreach (var change in plan["changes"]!.AsArray().Where(change => change!["document"]!.GetValue<string>() == file).Reverse())
        {
            // A dotted name is a path (templates.attributeSlots.gloves_6): its last part is the collection, in the object the rest lead to.
            var path = change!["collection"]!.GetValue<string>().Split('.');
            var name = path[^1];
            var holder = path[..^1].Aggregate(adopted, (node, part) => node[part]!).AsObject();
            var original = path.Aggregate((JsonNode?)before, (node, part) => node?[part]);
            // A template that lost its last row is gone from the pack.
            var collection = holder[name] ??= new JsonArray();
            // A single object (the armor kit, R127) is replaced whole, matched by nothing; one an overlay created goes.
            if (collection is JsonObject whole && change["match"]!.AsObject().Count == 0)
            {
                Assert.True(JsonNode.DeepEquals(whole, change["after"]));
                if (change["before"] is { } prior) { holder[name] = prior.DeepClone(); }
                else { holder.Remove(name); }
                continue;
            }
            // Curves are keyed by id, each holding its points.
            if (collection is JsonObject keyed)
            {
                var id = change["match"]!["id"]!.GetValue<string>();
                Assert.True(JsonNode.DeepEquals(keyed[id], change["after"]!["points"]));
                if (change["op"]!.GetValue<string>() == "append") { keyed.Remove(id); }
                else { keyed[id] = change["before"]!["points"]!.DeepClone(); }
                continue;
            }
            var rows = collection.AsArray();
            // A row an overlay removed goes back where it was: after the rows that came before it, when those here are all the base's.
            if (change["op"]!.GetValue<string>() == "remove")
            {
                Assert.DoesNotContain(rows, row => JsonNode.DeepEquals(row, change["before"]));
                var source = original!.AsArray();
                var at = source.Select((row, at) => (row, at)).Single(entry => JsonNode.DeepEquals(entry.row, change["before"])).at;
                bool Here(JsonNode? row) => rows.Any(present => JsonNode.DeepEquals(present, row));
                rows.Insert(rows.All(present => source.Any(row => JsonNode.DeepEquals(row, present))) ? source.Take(at).Count(Here) : at, change["before"]!.DeepClone());
                continue;
            }
            var index = rows.Select((row, at) => (row, at)).Single(entry => JsonNode.DeepEquals(entry.row, change["after"])).at;
            if (change["op"]!.GetValue<string>() == "append") { rows.RemoveAt(index); }
            else { rows[index] = change["before"]!.DeepClone(); }
            // A collection an overlay created (R88 to R91's blasts, spreads and passOns, or an attribute template) goes with its last row.
            if (rows.Count == 0 && original is null) { holder.Remove(name); }
        }
        Assert.True(JsonNode.DeepEquals(before, adopted), $"{file} changed beyond its overlay's rows");
    }

    [Fact]
    public void EverySelectorSaysWhatItIsAndWhereItGoes()
    {
        var selectors = JsonNode.Parse(File.ReadAllBytes(Path.Combine(Pack, "rules.json")))!["selectors"]!.AsArray();
        // R133 added Salvage's refill key, R143 the Demolisher Firefly's setting, R151 the hives' keys, R154 the Defender's and
        // Fortified's, R157 the Precision's, and R159 the Trophy's; R176 put Virtuoso's three keys in place of one; R180 added True Patriot's clock and White;
        // R183 Hostile Negotiations' mark, R186 Rules of Engagement's, R202 Ground Control's full-armor pass, R207 Camaraderie's mark and
        // R208 In Plain Sight's Decoy reset; R220 Combat Medic's +1 skill tier and Overcharge;
        // R221 the Perfect Precision Strike's bonus and Precision Strike's 20 m reach; R226 Ostracize's three keys
        // (its count, mark and either-mark) in place of one setting, and R227 Agonizing Bite's crit run. R229 and R234 added none: their
        // counts are numeric inputs. R235 added Boomerang's bonus shot, R243 The Chatterbox's refill,
        // and R245 St. Elmo's Engine's shock rounds; R262 Reassigned's four kinds of rounds, and
        // catharsis-apex.candidate.1 Vicious Cycle's cloud and its repair, and r279.candidate.1 Apex Engine's cooldown cut.
        // y8s4-gear.candidate.1 added Helping Hand's mark and Strike Order's three keys, and y8s4-weapons.candidate.1 Convergent's four and
        // Technophobia's target, and sentinel-blizzard.candidate.1 Subjugate's three.
        // nearby-skills.candidate.1 added Companion's and Bond's own-skill settings (R291).
        // missing-items.candidate.2 added Run and Gun's setting for moving and its two keys, and Perfectly Rooted's key.
        Assert.Equal(194, selectors.Count);
        using var presentation = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Pack, "presentation.json")));
        var sections = presentation.RootElement.GetProperty("layout").GetProperty("assumptionSections")
            .EnumerateArray().Select(section => section.GetProperty("name").GetString()).ToArray();
        foreach (var selector in selectors)
        {
            foreach (var field in new[] { "name", "section", "description" }) { Assert.False(string.IsNullOrWhiteSpace(selector![field]!.GetValue<string>())); }
            Assert.Contains(selector!["section"]!.GetValue<string>(), sections);
        }
    }

    private static string Hash(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
    private static string Relative(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');
}
