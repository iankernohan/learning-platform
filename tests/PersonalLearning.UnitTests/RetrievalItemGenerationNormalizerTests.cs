using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Domain.RetrievalItems;

namespace PersonalLearning.UnitTests;

public sealed class RetrievalItemGenerationNormalizerTests
{
    private const string MarkdownSource =
        "## Memory Consolidation\r\n" +
        "- Long-term potentiation (LTP) strengthens\r\n" +
        "  - synaptic connections over time.\r\n" +
        "> Note: “Sleep” plays a key role — especially slow-wave sleep.\n\n" +
        "* Active recall reinforces retrieval paths.\n" +
        "+ Spaced repetition spaces reviews over days.\n" +
        "• Interleaving mixes related topics.\n" +
        "◦ Elaboration connects new ideas.\n" +
        "▪ Dual coding pairs words with visuals.";

    private static readonly ApprovedRetrievalConcept[] Concepts =
    [
        new(
            Guid.Parse("11111111-1111-1111-1111-111111111111"),
            "Long-term potentiation",
            "Strengthens synaptic connections over time.",
            null,
            "Long-term potentiation (LTP) strengthens\r\n  - synaptic connections over time."),
        new(
            Guid.Parse("22222222-2222-2222-2222-222222222222"),
            "Sleep consolidation",
            "Sleep supports memory consolidation.",
            null,
            "Note: “Sleep” plays a key role — especially slow-wave sleep."),
        new(
            Guid.Parse("33333333-3333-3333-3333-333333333333"),
            "Active recall",
            "Reinforces retrieval paths.",
            null,
            "Active recall reinforces retrieval paths.")
    ];

    private static readonly ApprovedRetrievalConnection[] Connections =
    [
        new(
            Guid.Parse("44444444-4444-4444-4444-444444444444"),
            Concepts[0].Id,
            Concepts[1].Id,
            KnowledgeRelationshipType.RelatedTo,
            "Note: “Sleep” plays a key role — especially slow-wave sleep.")
    ];

    private readonly RetrievalItemGenerationNormalizer _normalizer = new();
    private readonly PedagogicalRetrievalItemGenerationValidator _validator = new();

    [Fact]
    public void GroundsMarkdownWhitespaceAndUnicodePunctuationEvidenceBackToExactSourceSubstrings()
    {
        var contract = new RetrievalItemGenerationContract(
            RetrievalItemGenerationVersions.Current,
            [
                new GeneratedRetrievalItem(
                    "Explanation",
                    [Concepts[0].Id],
                    null,
                    "How does LTP change synapses?",
                    "LTP strengthens synaptic connections over time.",
                    "Mention synaptic strengthening.",
                    [
                        "Memory Consolidation Long-term potentiation (LTP) strengthens synaptic connections over time.",
                        "Long-term potentiation (LTP) strengthens synaptic connections over time."
                    ]),
                new GeneratedRetrievalItem(
                    "Connection",
                    [Concepts[0].Id, Concepts[1].Id],
                    Connections[0].Id,
                    "How do LTP and sleep relate?",
                    "Sleep plays a role in consolidating strengthened synapses.",
                    "Connect slow-wave sleep to consolidation.",
                    [
                        "> Note: \"Sleep\" plays a key role - especially slow-wave sleep.",
                        "Note: \"Sleep\" plays a key role - especially slow-wave sleep."
                    ]),
                new GeneratedRetrievalItem(
                    "Recall",
                    [Concepts[2].Id],
                    null,
                    "What does interleaving and dual coding do?",
                    "Interleaving mixes related topics and dual coding pairs visuals.",
                    "Mention both strategies.",
                    [
                        "Interleaving mixes related topics. Elaboration connects new ideas. Dual coding pairs words with visuals."
                    ])
            ]);

        var normalized = _normalizer.Normalize(contract, MarkdownSource, Concepts, Connections);
        _validator.Validate(normalized, MarkdownSource, Concepts, Connections);

        Assert.Equal(3, normalized.Items.Count);
        Assert.Equal(
            [
                "Memory Consolidation\r\n- Long-term potentiation (LTP) strengthens\r\n  - synaptic connections over time.",
                "Long-term potentiation (LTP) strengthens\r\n  - synaptic connections over time."
            ],
            normalized.Items[0].Evidence);
        // Both citations in item 1 normalize to the exact same verbatim span and are deduplicated.
        Assert.Equal(
            ["Note: “Sleep” plays a key role — especially slow-wave sleep."],
            normalized.Items[1].Evidence);
        Assert.Equal(
            ["Interleaving mixes related topics.\n◦ Elaboration connects new ideas.\n▪ Dual coding pairs words with visuals."],
            normalized.Items[2].Evidence);
        Assert.All(
            normalized.Items,
            item => Assert.All(
                item.Evidence!,
                ev => Assert.Contains(ev, MarkdownSource, StringComparison.Ordinal)));
    }

    [Fact]
    public void PrunesItemWhenAnyCitedEvidenceStringIsUngroundedOrParaphrased()
    {
        var contract = new RetrievalItemGenerationContract(
            RetrievalItemGenerationVersions.Current,
            [
                new GeneratedRetrievalItem(
                    "Recall",
                    [Concepts[0].Id],
                    null,
                    "What is LTP?",
                    "LTP strengthens synapses.",
                    "Mention synaptic strengthening.",
                    [
                        "Long-term potentiation (LTP) strengthens synaptic connections over time.",
                        "This paraphrased sentence does not exist in the notes."
                    ]),
                new GeneratedRetrievalItem(
                    "Recall",
                    [Concepts[2].Id],
                    null,
                    "What does active recall do?",
                    "It reinforces retrieval paths.",
                    "Mention retrieval paths.",
                    ["  Active recall  reinforces retrieval paths."])
            ]);

        var normalized = _normalizer.Normalize(contract, MarkdownSource, Concepts, Connections);
        _validator.Validate(normalized, MarkdownSource, Concepts, Connections);

        var kept = Assert.Single(normalized.Items);
        Assert.Equal([Concepts[2].Id], kept.ConceptIds);
        Assert.Equal(["Active recall reinforces retrieval paths."], kept.Evidence);
    }

    [Fact]
    public void DeduplicatesDuplicateExerciseTypeAndConceptSelectionKeepingFirstValidItem()
    {
        var contract = new RetrievalItemGenerationContract(
            RetrievalItemGenerationVersions.Current,
            [
                // Invalid first item for (Recall, c1) is pruned so the subsequent valid item for (Recall, c1) is kept.
                new GeneratedRetrievalItem(
                    "Recall",
                    [Concepts[0].Id],
                    null,
                    "What is LTP?",
                    "LTP strengthens synapses.",
                    "Mention synapses.",
                    ["Paraphrased evidence not in source."]),
                new GeneratedRetrievalItem(
                    "Recall",
                    [Concepts[0].Id],
                    null,
                    "First valid LTP prompt?",
                    "LTP strengthens synaptic connections over time.",
                    "Mention synaptic connections.",
                    ["Long-term potentiation (LTP) strengthens synaptic connections over time."]),
                new GeneratedRetrievalItem(
                    "Recall",
                    [Concepts[0].Id],
                    null,
                    "Duplicate LTP prompt?",
                    "Duplicate answer.",
                    "Duplicate rubric.",
                    ["Long-term potentiation (LTP) strengthens synaptic connections over time."]),
                // Duplicate Connection with reversed ConceptIds order represents the same unordered key.
                new GeneratedRetrievalItem(
                    "Connection",
                    [Concepts[0].Id, Concepts[1].Id],
                    Connections[0].Id,
                    "First connection prompt?",
                    "Sleep helps LTP.",
                    "Mention sleep.",
                    ["Note: \"Sleep\" plays a key role - especially slow-wave sleep."]),
                new GeneratedRetrievalItem(
                    "Connection",
                    [Concepts[1].Id, Concepts[0].Id],
                    Connections[0].Id,
                    "Duplicate reversed connection prompt?",
                    "Duplicate connection answer.",
                    "Duplicate rubric.",
                    ["Note: \"Sleep\" plays a key role - especially slow-wave sleep."])
            ]);

        var normalized = _normalizer.Normalize(contract, MarkdownSource, Concepts, Connections);
        _validator.Validate(normalized, MarkdownSource, Concepts, Connections);

        Assert.Equal(2, normalized.Items.Count);
        Assert.Equal("First valid LTP prompt?", normalized.Items[0].Prompt);
        Assert.Equal("First connection prompt?", normalized.Items[1].Prompt);
    }

    [Fact]
    public void PrunesIndividualMalformedItemsInSixteenConceptBatchWhilePreservingValidItems()
    {
        var sixteenConcepts = Enumerable.Range(0, 16)
            .Select(index => new ApprovedRetrievalConcept(
                Guid.Parse($"10000000-0000-0000-0000-{index + 1:000000000000}"),
                $"Concept {index + 1}",
                $"Definition for concept {index + 1}.",
                null,
                $"Fact {index + 1}: concept {index + 1} operates reliably."))
            .ToArray();
        var batchSource = string.Join(
            "\n",
            sixteenConcepts.Select(c => $"- {c.Evidence}"));
        var batchConnection = new ApprovedRetrievalConnection(
            Guid.Parse("20000000-0000-0000-0000-000000000001"),
            sixteenConcepts[0].Id,
            sixteenConcepts[1].Id,
            KnowledgeRelationshipType.Uses,
            sixteenConcepts[0].Evidence);

        var items = new List<GeneratedRetrievalItem>();
        foreach (var concept in sixteenConcepts)
        {
            items.Add(new GeneratedRetrievalItem(
                "Recall",
                [concept.Id],
                null,
                $"What is {concept.Name}?",
                concept.Definition,
                "Award credit for the approved definition.",
                [concept.Evidence]));
        }

        // Add malformed items that previously caused 422 rejection of the entire 16-concept batch.
        items.Add(new GeneratedRetrievalItem(
            "Recall",
            [sixteenConcepts[0].Id, sixteenConcepts[1].Id],
            null,
            "Invalid 2-concept Recall",
            "Answer",
            "Rubric",
            [sixteenConcepts[0].Evidence]));
        items.Add(new GeneratedRetrievalItem(
            "Explanation",
            [sixteenConcepts[2].Id],
            batchConnection.Id,
            "Stray relationshipId on Explanation",
            "Answer",
            "Rubric",
            [sixteenConcepts[2].Evidence]));
        items.Add(new GeneratedRetrievalItem(
            "Connection",
            [sixteenConcepts[0].Id, sixteenConcepts[3].Id],
            batchConnection.Id,
            "Mismatched Connection endpoints",
            "Answer",
            "Rubric",
            [sixteenConcepts[0].Evidence]));
        items.Add(new GeneratedRetrievalItem(
            "InvalidType",
            [sixteenConcepts[4].Id],
            null,
            "Invalid exercise type",
            "Answer",
            "Rubric",
            [sixteenConcepts[4].Evidence]));

        var contract = new RetrievalItemGenerationContract(RetrievalItemGenerationVersions.Current, items);

        var normalized = _normalizer.Normalize(contract, batchSource, sixteenConcepts, [batchConnection]);
        _validator.Validate(normalized, batchSource, sixteenConcepts, [batchConnection]);

        Assert.Equal(16, normalized.Items.Count);
        Assert.All(normalized.Items, item => Assert.Equal("Recall", item.ExerciseType));
    }

    [Fact]
    public void FailsClosedWhenZeroValidItemsRemainAndPreservesPrimaryReason()
    {
        var ungroundedContract = new RetrievalItemGenerationContract(
            RetrievalItemGenerationVersions.Current,
            [
                new GeneratedRetrievalItem(
                    "Recall",
                    [Concepts[0].Id],
                    null,
                    "What is LTP?",
                    "Answer",
                    "Rubric",
                    ["Paraphrased evidence missing from source."]),
                new GeneratedRetrievalItem(
                    "Explanation",
                    [Concepts[1].Id],
                    null,
                    "Explain sleep consolidation.",
                    "Answer",
                    "Rubric",
                    ["Another paraphrased quote."])
            ]);

        var ungroundedException = Assert.Throws<RetrievalItemGenerationValidationException>(() =>
            _normalizer.Normalize(ungroundedContract, MarkdownSource, Concepts, Connections));
        Assert.Equal(RetrievalItemGenerationValidationReason.ItemEvidenceNotFound, ungroundedException.Reason);

        var mismatchedConnectionContract = new RetrievalItemGenerationContract(
            RetrievalItemGenerationVersions.Current,
            [
                new GeneratedRetrievalItem(
                    "Connection",
                    [Concepts[0].Id, Concepts[2].Id],
                    Connections[0].Id,
                    "Mismatched?",
                    "Answer",
                    "Rubric",
                    ["Active recall reinforces retrieval paths."])
            ]);

        var connectionException = Assert.Throws<RetrievalItemGenerationValidationException>(() =>
            _normalizer.Normalize(mismatchedConnectionContract, MarkdownSource, Concepts, Connections));
        Assert.Equal(RetrievalItemGenerationValidationReason.InvalidConnectionSelection, connectionException.Reason);

        var missingApplicationEvidenceContract = new RetrievalItemGenerationContract(
            RetrievalItemGenerationVersions.Current,
            [
                new GeneratedRetrievalItem("Application", [Concepts[0].Id])
            ]);

        var applicationException = Assert.Throws<RetrievalItemGenerationValidationException>(() =>
            _normalizer.Normalize(missingApplicationEvidenceContract, MarkdownSource, Concepts, Connections));
        Assert.Equal(RetrievalItemGenerationValidationReason.MissingApplicationEvidence, applicationException.Reason);
    }

    [Fact]
    public void CapsNormalizedItemsAtFiftyWhenMoreThanFiftyValidItemsSurvive()
    {
        var fiftyFiveConcepts = Enumerable.Range(0, 55)
            .Select(index => new ApprovedRetrievalConcept(
                Guid.Parse($"30000000-0000-0000-0000-{index + 1:000000000000}"),
                $"Concept {index + 1}",
                $"Definition {index + 1}.",
                null,
                $"Evidence line {index + 1}."))
            .ToArray();
        var source = string.Join("\n", fiftyFiveConcepts.Select(c => c.Evidence));
        var items = fiftyFiveConcepts
            .Select(c => new GeneratedRetrievalItem(
                "Recall",
                [c.Id],
                null,
                $"What is {c.Name}?",
                c.Definition,
                "Award credit for the definition.",
                [c.Evidence]))
            .ToArray();
        var contract = new RetrievalItemGenerationContract(RetrievalItemGenerationVersions.Current, items);

        var normalized = _normalizer.Normalize(contract, source, fiftyFiveConcepts);
        _validator.Validate(normalized, source, fiftyFiveConcepts);

        Assert.Equal(50, normalized.Items.Count);
    }
}
