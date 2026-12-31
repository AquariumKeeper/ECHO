using System.Collections.Immutable;
using CharacterPlanner.Core.Builds;
using CharacterPlanner.Core.Engine;
using CharacterPlanner.Core.Packs;
using static CharacterPlanner.Core.Tests.TestPacks;

namespace CharacterPlanner.Core.Tests;

/// <summary>Ally effects on specialization nodes (the tactical links): what the node gives the other members of a party, as a talent's.</summary>
public sealed class NodeAllyEffectTests
{
    private const string LinkPath = "specializations.gunner.nodes.node_b.allyEffects.gunner_link";

    private static AllyEffect Link(string id = "gunner_link", ModifierValue? value = null) => new()
    {
        ID = id,
        Stack = "gunner_link",
        Name = "Gunner Link",
        Description = "While near.",
        Modifiers = [new() { Stat = "weapon_damage", Op = ModifierOps.Flat, Value = value ?? new("0.1 + 0.01 * skill_tier") }]
    };

    /// <summary>The test pack with the link on Node B, which needs Node A, and <paramref name="first"/> on Node A.</summary>
    private static GamePack Linked(AllyEffect link, params AllyEffect[] first) => Tiny with
    {
        Specializations = [.. Tiny.Specializations.Select(specialization => specialization with
        { Nodes = [.. specialization.Nodes.Select(node => node with { AllyEffects = node.ID == "node_b" ? [link] : [.. first] })] })]
    };

    private static CompiledPackExpressions Compile(GamePack pack)
    {
        var result = PackValidator.Validate(pack);
        Assert.Empty(result.Diagnostics);
        return Assert.IsType<CompiledPackExpressions>(result.Compiled);
    }

    private static BuildSnapshot Giver(GamePack pack, string specialization, params string[] nodes) =>
        nodes.Aggregate(BuildSnapshot.Create(pack, "Giver").WithSpecialization(specialization), (build, node) => build.WithSpecializationNode(node, true));

    [Fact]
    public void ANodesEffectValidatesAndRoundTrips()
    {
        var pack = Linked(Link());
        Assert.Contains(LinkPath + ".modifiers[0].value", Compile(pack).AllyEffectExpressions.Keys);

        var files = Files(pack);
        var read = Assert.IsType<GamePack>(PackReader.Read(files).Pack);
        Assert.Equal(Canonicalize(pack), Canonicalize(read));
        Assert.Equal(Text(files, "rules.json"), Text(Files(read), "rules.json"));
        // A pack without one writes nothing for it.
        Assert.DoesNotContain("gunner_link", Text(Files(), "rules.json"), StringComparison.Ordinal);
    }

    /// <summary>A node's effect alone makes a pack use the party capability.</summary>
    [Fact]
    public void ANodesEffectUsesThePartyCapability()
    {
        var talents = Tiny.Talents.Select(talent => talent with { AllyEffects = [] }).ToImmutableArray();
        Assert.DoesNotContain(PackCapabilities.Party, PackCapabilities.Used(Tiny with { Talents = talents }));
        Assert.Contains(PackCapabilities.Party, PackCapabilities.Used(Linked(Link()) with { Talents = talents }));
    }

    public static TheoryData<string, string, string> Refusals => new()
    {
        { "op", "bad-ally-effect", LinkPath + ".modifiers[0]" },
        { "none", "bad-ally-effect", LinkPath + ".modifiers" },
        { "stat", "unknown-stat", LinkPath + ".modifiers[0].stat" },
        { "function", "function-unavailable", LinkPath + ".modifiers[0].value" },
        { "stack", "invalid-id", LinkPath + ".stack" },
        { "talent's id", "duplicate-id", "specializations.gunner.nodes.node_b.allyEffects.party_boost" },
        { "node's id", "duplicate-id", LinkPath }
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public void ABadNodeEffectIsRefusedWhereItStands(string what, string code, string path)
    {
        var link = Link();
        var modifier = link.Modifiers[0];
        var pack = what switch
        {
            "op" => Linked(link with { Modifiers = [modifier with { Op = ModifierOps.Mult }] }),
            "none" => Linked(link with { Modifiers = [] }),
            "stat" => Linked(link with { Modifiers = [modifier with { Stat = "missing" }] }),
            "function" => Linked(link with { Modifiers = [modifier with { Value = new("context_value('stacks')") }] }),
            "stack" => Linked(link with { Stack = "" }),
            "talent's id" => Linked(Link("party_boost")),
            _ => Linked(link, link)
        };
        var result = PackValidator.Validate(pack);
        Assert.Null(result.Compiled);
        Assert.Equal((code, path), Assert.Single(result.Diagnostics.Select(diagnostic => (diagnostic.Code, diagnostic.Path)).Distinct()));
    }

    /// <summary>As its own effects, a node's ally effect needs the node allocated with every node it needs, in the giver's specialization.</summary>
    [Fact]
    public void AnActiveNodeOffersItsEffect()
    {
        var compiled = Compile(Linked(Link()));
        var pack = compiled.Pack;
        Assert.Empty(PartyEffectSelection.EffectsOf(compiled, BuildSnapshot.Create(pack, "Giver")));
        Assert.Empty(PartyEffectSelection.EffectsOf(compiled, Giver(pack, "gunner")));
        Assert.Empty(PartyEffectSelection.EffectsOf(compiled, Giver(pack, "gunner", "node_a")));
        Assert.Empty(PartyEffectSelection.EffectsOf(compiled, Giver(pack, "gunner", "node_b")));

        var giver = Giver(pack, "gunner", "node_a", "node_b");
        var tier = BuildResolver.Resolve(compiled, giver).Calculation.Stats.GetValueOrDefault("skill_tier");
        var effect = Assert.Single(PartyEffectSelection.EffectsOf(compiled, giver));
        Assert.Equal(("gunner_link", "gunner_link", "Gunner Link", "While near.", "Gunner"), (effect.Id, effect.Stack, effect.Name, effect.Description, effect.Source));
        Assert.Equal([new("weapon_damage", 0.1 + 0.01 * tier)], effect.Modifiers);
    }

    /// <summary>A ticked link reaches the receiver, two members' links count once, and the giver's own stats don't have it.</summary>
    [Fact]
    public void ATickedLinkReachesTheReceiverOnce()
    {
        var compiled = Compile(Linked(Link(value: new(0.1))));
        var receiver = BuildSnapshot.Create(compiled.Pack, "Receiver");
        double Damage(BuildSnapshot build) => BuildResolver.Resolve(compiled, build).Calculation.Stats["weapon_damage"];
        PartyMember Member(string name, bool on) => new(name, "", 0, [new("gunner_link", ImmutableDictionary<string, double>.Empty.Add("weapon_damage", 0.1), on)]);

        var plain = Damage(receiver);
        Assert.Equal(plain, Damage(receiver.WithParty([Member("A", false)])));
        Assert.Equal(plain + 0.1, Damage(receiver.WithParty([Member("A", true)])), 12);
        Assert.Equal(plain + 0.1, Damage(receiver.WithParty([Member("A", true), Member("B", true)])), 12);
        Assert.Equal("Gunner", Assert.Single(PartyEffectSelection.Select(compiled.Pack, receiver.WithParty([Member("A", true)]))).Effect.Source);

        var giver = Giver(compiled.Pack, "gunner", "node_a", "node_b");
        Assert.Equal(BuildResolver.Resolve(Compile(Tiny), Giver(Tiny, "gunner", "node_a", "node_b")).Calculation.Stats["weapon_damage"], Damage(giver));
    }
}
