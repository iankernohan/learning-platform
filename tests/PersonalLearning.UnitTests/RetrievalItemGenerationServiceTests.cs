using PersonalLearning.Application.Identity;
using PersonalLearning.Application.AiConsent;
using PersonalLearning.Application.Knowledge;
using PersonalLearning.Application.LearningSources;
using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Domain.LearningSources;
using PersonalLearning.Domain.RetrievalItems;

namespace PersonalLearning.UnitTests;

public sealed class RetrievalItemGenerationServiceTests
{
    private const string UserId = "owner";
    private const string SourceText =
        "Neural networks learn patterns. Backpropagation adjusts weights. Neural networks classify examples with learned patterns.";

    [Fact]
    public async Task GeneratorReceivesOnlyAcceptedConcepts()
    {
        var source = new LearningSource(UserId, SourceText);
        var accepted = CreateConcept(source.Id, "Neural network", "Neural networks learn patterns.", accepted: true);
        var needsReview = CreateConcept(source.Id, "Backpropagation", "Backpropagation adjusts weights.", accepted: false);
        var generator = new FakeGenerator();
        var service = CreateService(source, [accepted, needsReview], generator, new FakeRetrievalItemRepository());

        var result = await service.GenerateAsync(source.Id, CancellationToken.None);

        Assert.NotNull(result);
        var generatedItem = Assert.Single(result);
        Assert.Single(generator.Requests);
        Assert.Equal([accepted.Id], generator.Requests[0].Concepts.Select(concept => concept.Id));
        Assert.Equal("What is Neural network?", generatedItem.Prompt);
        Assert.Contains(accepted.Definition, generatedItem.ReferenceAnswer, StringComparison.Ordinal);
        Assert.DoesNotContain(accepted.Evidence, generatedItem.ReferenceAnswer, StringComparison.Ordinal);
        Assert.Equal(
            "Award credit when the answer accurately states the approved definition.",
            generatedItem.EvaluationRubric);
        Assert.DoesNotContain("not ", generatedItem.ReferenceAnswer, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(SourceText, source.OriginalContent);
    }

    [Fact]
    public async Task CorrectedAndAcceptedConceptUsesCurrentMeaningAndKeepsSourceEvidenceAsProvenance()
    {
        var source = new LearningSource(UserId, SourceText);
        var concept = CreateConcept(source.Id, "Neural network", "Neural networks learn patterns.", accepted: true);
        concept.Correct("Neural network", "A corrected approved definition.", null, DateTimeOffset.UtcNow);
        concept.SetReviewStatus(KnowledgeReviewStatus.Accepted, DateTimeOffset.UtcNow);
        var service = CreateService(source, [concept], new FakeGenerator(), new FakeRetrievalItemRepository());

        var result = await service.GenerateAsync(source.Id, CancellationToken.None);

        Assert.NotNull(result);
        var item = Assert.Single(result);
        Assert.Contains("A corrected approved definition.", item.ReferenceAnswer, StringComparison.Ordinal);
        Assert.DoesNotContain(concept.Evidence, item.ReferenceAnswer, StringComparison.Ordinal);
        Assert.Equal(concept.Evidence, Assert.Single(item.ConceptLinks).Evidence);
    }

    [Fact]
    public async Task GeneratorReceivesOnlyAcceptedRelationshipsBetweenAcceptedConcepts()
    {
        var source = new LearningSource(UserId, SourceText);
        var firstConcept = CreateConcept(source.Id, "Neural network", "Neural networks learn patterns.", accepted: true);
        var secondConcept = CreateConcept(source.Id, "Backpropagation", "Backpropagation adjusts weights.", accepted: true);
        var acceptedRelationship = CreateRelationship(
            source.Id,
            firstConcept.Id,
            secondConcept.Id,
            KnowledgeReviewStatus.Accepted);
        var needsReviewRelationship = CreateRelationship(
            source.Id,
            firstConcept.Id,
            secondConcept.Id,
            KnowledgeReviewStatus.NeedsReview);
        var generator = new FakeGenerator
        {
            ContractFactory = request => new RetrievalItemGenerationContract(
                RetrievalItemGenerationVersions.Current,
                [
                    new GeneratedRetrievalItem(
                        "Connection",
                        [firstConcept.Id, secondConcept.Id],
                        request.Connections.Single().Id)
                ])
        };
        var service = CreateService(
            source,
            [firstConcept, secondConcept],
            generator,
            new FakeRetrievalItemRepository(),
            [acceptedRelationship, needsReviewRelationship]);

        var result = await service.GenerateAsync(source.Id, CancellationToken.None);

        Assert.NotNull(result);
        var item = Assert.Single(result);
        Assert.Equal(RetrievalExerciseType.Connection, item.ExerciseType);
        Assert.Equal("Neural network uses Backpropagation.", item.ReferenceAnswer);
        Assert.Equal(acceptedRelationship.Id, item.RelationshipId);
        Assert.Equal(acceptedRelationship.Evidence, item.RelationshipEvidence);
        Assert.Contains(
            "Do not award credit for denying the relationship",
            item.EvaluationRubric,
            StringComparison.Ordinal);
        Assert.Equal([acceptedRelationship.Id], generator.Requests.Single().Connections.Select(connection => connection.Id));
    }

    [Fact]
    public async Task ApplicationGenerationUsesOnlyAcceptedApplicationEvidence()
    {
        const string applicationEvidence = "Neural networks classify examples with learned patterns.";
        var source = new LearningSource(UserId, SourceText);
        var accepted = CreateConcept(source.Id, "Neural network", "Neural networks learn patterns.", accepted: true);
        accepted.Correct(
            accepted.Name,
            accepted.Definition,
            accepted.Explanation,
            DateTimeOffset.UtcNow,
            applicationEvidence);
        accepted.SetReviewStatus(KnowledgeReviewStatus.Accepted, DateTimeOffset.UtcNow);
        var needsReview = CreateConcept(source.Id, "Backpropagation", "Backpropagation adjusts weights.", accepted: false);
        needsReview.Correct(
            needsReview.Name,
            needsReview.Definition,
            needsReview.Explanation,
            DateTimeOffset.UtcNow,
            "Neural networks learn patterns.");
        var generator = new FakeGenerator
        {
            ContractFactory = request => new RetrievalItemGenerationContract(
                RetrievalItemGenerationVersions.Current,
                [new GeneratedRetrievalItem("Application", [request.Concepts.Single().Id])])
        };
        var service = CreateService(
            source,
            [accepted, needsReview],
            generator,
            new FakeRetrievalItemRepository());

        var result = await service.GenerateAsync(source.Id, CancellationToken.None);

        var generatedItem = Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<RetrievalItem>>(result));
        var requestedConcept = Assert.Single(generator.Requests.Single().Concepts);
        Assert.Equal(accepted.Id, requestedConcept.Id);
        Assert.Equal(applicationEvidence, requestedConcept.ApplicationEvidence);
        Assert.Equal(RetrievalExerciseType.Application, generatedItem.ExerciseType);
        Assert.Contains(applicationEvidence, generatedItem.Prompt, StringComparison.Ordinal);
        Assert.Contains(applicationEvidence, generatedItem.ReferenceAnswer, StringComparison.Ordinal);
        Assert.Contains(applicationEvidence, generatedItem.EvaluationRubric, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplicationSelectionWithoutEvidenceIsRejectedBeforePersistence()
    {
        var source = new LearningSource(UserId, SourceText);
        var concept = CreateConcept(source.Id, "Neural network", "Neural networks learn patterns.", accepted: true);
        var generator = new FakeGenerator
        {
            ContractFactory = request => new RetrievalItemGenerationContract(
                RetrievalItemGenerationVersions.Current,
                [new GeneratedRetrievalItem("Application", [request.Concepts.Single().Id])])
        };
        var repository = new FakeRetrievalItemRepository();
        var service = CreateService(source, [concept], generator, repository);

        var exception = await Assert.ThrowsAsync<RetrievalItemGenerationValidationException>(() =>
            service.GenerateAsync(source.Id, CancellationToken.None));

        Assert.Equal(RetrievalItemGenerationValidationReason.MissingApplicationEvidence, exception.Reason);
        Assert.Equal(0, repository.SaveCount);
    }

    [Fact]
    public async Task NormalizesMarkdownEvidenceAndPrunesMalformedItemsBeforePersistingValidItems()
    {
        const string markdownSource =
            "## Neural Networks\r\n" +
            "- Neural networks learn patterns\r\n" +
            "  - from training examples.\r\n" +
            "> Backpropagation adjusts weights — using gradients.";
        var source = new LearningSource(UserId, markdownSource);
        var first = CreateConcept(
            source.Id,
            "Neural network",
            "Neural networks learn patterns\r\n  - from training examples.",
            accepted: true);
        var second = CreateConcept(
            source.Id,
            "Backpropagation",
            "Backpropagation adjusts weights — using gradients.",
            accepted: true);
        var generator = new FakeGenerator
        {
            ContractFactory = _ => new RetrievalItemGenerationContract(
                RetrievalItemGenerationVersions.Current,
                [
                    new GeneratedRetrievalItem(
                        "Recall",
                        [first.Id],
                        null,
                        "How do neural networks learn?",
                        "They learn patterns from training examples.",
                        "Mention learning patterns from training examples.",
                        ["Neural networks learn patterns from training examples."]),
                    new GeneratedRetrievalItem(
                        "Recall",
                        [first.Id],
                        null,
                        "Duplicate question?",
                        "Duplicate answer.",
                        "Duplicate rubric.",
                        ["Neural networks learn patterns from training examples."]),
                    new GeneratedRetrievalItem(
                        "Explanation",
                        [second.Id],
                        null,
                        "Explain backpropagation.",
                        "It adjusts weights using gradients.",
                        "Mention gradient-based weight adjustment.",
                        ["Paraphrased evidence that does not exist."])
                ])
        };
        var repository = new FakeRetrievalItemRepository();
        var service = CreateService(source, [first, second], generator, repository);

        var result = await service.GenerateAsync(source.Id, CancellationToken.None);

        var items = Assert.IsAssignableFrom<IReadOnlyList<RetrievalItem>>(result);
        var persisted = Assert.Single(items);
        Assert.Equal("How do neural networks learn?", persisted.Prompt);
        Assert.Equal(1, repository.SaveCount);
    }

    [Fact]
    public async Task AllItemsFailingGroundingFailsClosedWithItemEvidenceNotFoundAndPersistsZeroItems()
    {
        var source = new LearningSource(UserId, SourceText);
        var accepted = CreateConcept(source.Id, "Neural network", "Neural networks learn patterns.", accepted: true);
        var generator = new FakeGenerator
        {
            ContractFactory = _ => new RetrievalItemGenerationContract(
                RetrievalItemGenerationVersions.Current,
                [
                    new GeneratedRetrievalItem(
                        "Recall",
                        [accepted.Id],
                        null,
                        "What is a neural network?",
                        "A model that learns patterns.",
                        "Mention patterns.",
                        ["Completely fabricated quote not in source."])
                ])
        };
        var repository = new FakeRetrievalItemRepository();
        var service = CreateService(source, [accepted], generator, repository);

        var exception = await Assert.ThrowsAsync<RetrievalItemGenerationValidationException>(() =>
            service.GenerateAsync(source.Id, CancellationToken.None));

        Assert.Equal(RetrievalItemGenerationValidationReason.ItemEvidenceNotFound, exception.Reason);
        Assert.Equal(0, repository.SaveCount);
    }

    [Fact]
    public void ApplicationEvidenceChangesApprovedKnowledgeFingerprint()
    {
        var source = new LearningSource(UserId, SourceText);
        var now = DateTimeOffset.UtcNow;
        var concept = new KnowledgeConcept(
            UserId,
            source.Id,
            "Neural network",
            "Neural networks learn patterns.",
            null,
            "Neural networks learn patterns.",
            0.99,
            [],
            now);
        concept.SetReviewStatus(KnowledgeReviewStatus.Accepted, now);
        var originalFingerprint = RetrievalItemKnowledgeFingerprint.Create(source.Id, UserId, [concept], []);

        concept.Correct(
            concept.Name,
            concept.Definition,
            concept.Explanation,
            now,
            "Neural networks classify examples with learned patterns.");
        concept.SetReviewStatus(KnowledgeReviewStatus.Accepted, now);

        Assert.NotEqual(
            originalFingerprint,
            RetrievalItemKnowledgeFingerprint.Create(source.Id, UserId, [concept], []));
    }

    [Fact]
    public async Task ExistingGenerationIsReturnedWithoutRegenerating()
    {
        var source = new LearningSource(UserId, SourceText);
        var concept = CreateConcept(source.Id, "Neural network", "Neural networks learn patterns.", accepted: true);
        var generator = new FakeGenerator();
        var repository = new FakeRetrievalItemRepository();
        var service = CreateService(source, [concept], generator, repository);
        var fingerprint = RetrievalItemKnowledgeFingerprint.Create(source.Id, UserId, [concept], []);
        var existingItem = CreateItem(source, concept, fingerprint);
        repository.Existing = [existingItem];

        var result = await service.GenerateAsync(source.Id, CancellationToken.None);

        Assert.Same(repository.Existing, result);
        Assert.Empty(generator.Requests);
    }

    [Fact]
    public async Task UnknownSourceIsNotPassedToGenerator()
    {
        var generator = new FakeGenerator();
        var service = CreateService(null, [], generator, new FakeRetrievalItemRepository());

        var result = await service.GenerateAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.Null(result);
        Assert.Empty(generator.Requests);
    }

    [Fact]
    public async Task SourceWithoutAcceptedConceptsIsRejectedBeforeGeneratorInvocation()
    {
        var source = new LearningSource(UserId, SourceText);
        var needsReview = CreateConcept(source.Id, "Backpropagation", "Backpropagation adjusts weights.", accepted: false);
        var generator = new FakeGenerator();
        var service = CreateService(source, [needsReview], generator, new FakeRetrievalItemRepository());

        await Assert.ThrowsAsync<NoApprovedRetrievalConceptsException>(() =>
            service.GenerateAsync(source.Id, CancellationToken.None));

        Assert.Empty(generator.Requests);
    }

    [Fact]
    public async Task UngroundedAcceptedKnowledgeIsRejectedBeforeGeneratorInvocation()
    {
        var source = new LearningSource(UserId, SourceText);
        var ungrounded = CreateConcept(
            source.Id,
            "Neural network",
            "Evidence that is not in the source.",
            accepted: true);
        var generator = new FakeGenerator();
        var service = CreateService(source, [ungrounded], generator, new FakeRetrievalItemRepository());

        var exception = await Assert.ThrowsAsync<RetrievalItemGenerationValidationException>(() =>
            service.GenerateAsync(source.Id, CancellationToken.None));

        Assert.Equal(RetrievalItemGenerationValidationReason.ConceptEvidenceNotFound, exception.Reason);
        Assert.Empty(generator.Requests);
    }

    [Fact]
    public async Task MissingConsentBlocksGenerationBeforeTheProviderIsCalled()
    {
        var source = new LearningSource(UserId, SourceText);
        var accepted = CreateConcept(source.Id, "Neural network", "Neural networks learn patterns.", accepted: true);
        var generator = new FakeGenerator();
        var repository = new FakeRetrievalItemRepository();
        var service = CreateService(
            source,
            [accepted],
            generator,
            repository,
            consentGate: new FakeConsentGate(isGranted: false));

        await Assert.ThrowsAsync<ProviderConsentRequiredException>(() =>
            service.GenerateAsync(source.Id, CancellationToken.None));

        Assert.Empty(generator.Requests);
        Assert.Equal(0, repository.SaveCount);
        Assert.Equal(SourceText, source.OriginalContent);
    }

    private static RetrievalItemGenerationService CreateService(
        LearningSource? source,
        IReadOnlyList<KnowledgeConcept> concepts,
        FakeGenerator generator,
        FakeRetrievalItemRepository retrievalItems,
        IReadOnlyList<KnowledgeRelationship>? relationships = null,
        IProviderConsentGate? consentGate = null) =>
        new(
            new FakeCurrentUser(UserId),
            new FakeLearningSourceRepository(source),
            new FakeKnowledgeRepository(concepts, relationships ?? []),
            retrievalItems,
            consentGate ?? new FakeConsentGate(isGranted: true),
            generator,
            new PedagogicalRetrievalItemGenerationValidator());

    private static KnowledgeConcept CreateConcept(
        Guid sourceId,
        string name,
        string evidence,
        bool accepted)
    {
        var concept = new KnowledgeConcept(
            UserId,
            sourceId,
            name,
            $"Definition of {name}.",
            null,
            evidence,
            accepted ? 0.99 : 0.5,
            [],
            DateTimeOffset.UtcNow);
        if (accepted)
        {
            concept.SetReviewStatus(KnowledgeReviewStatus.Accepted, DateTimeOffset.UtcNow);
        }

        return concept;
    }

    private static RetrievalItem CreateItem(
        LearningSource source,
        KnowledgeConcept concept,
        string fingerprint) =>
        new(
            UserId,
            source.Id,
            "What does the concept explain?",
            RetrievalExerciseType.Recall,
            "A grounded answer.",
            "Look for the key idea.",
            fingerprint,
            0,
            [new RetrievalItemConcept(concept.Id, concept.Evidence)],
            DateTimeOffset.UtcNow);

    private static KnowledgeRelationship CreateRelationship(
        Guid sourceId,
        Guid fromConceptId,
        Guid toConceptId,
        KnowledgeReviewStatus reviewStatus)
    {
        var relationship = new KnowledgeRelationship(
            UserId,
            sourceId,
            fromConceptId,
            toConceptId,
            KnowledgeRelationshipType.Uses,
            "Neural networks learn patterns.",
            0.99,
            [],
            DateTimeOffset.UtcNow);
        relationship.SetReviewStatus(reviewStatus, DateTimeOffset.UtcNow);
        return relationship;
    }

    private sealed class FakeCurrentUser(string subject) : ICurrentUser
    {
        public string Subject => subject;
    }

    private sealed class FakeConsentGate(bool isGranted) : IProviderConsentGate
    {
        public Task EnsureGrantedAsync(CancellationToken cancellationToken) =>
            isGranted
                ? Task.CompletedTask
                : Task.FromException(new ProviderConsentRequiredException());
    }

    private sealed class FakeGenerator : IRetrievalItemGenerator
    {
        public List<RetrievalItemGenerationRequest> Requests { get; } = [];

        public Func<RetrievalItemGenerationRequest, RetrievalItemGenerationContract>? ContractFactory { get; init; }

        public Task<RetrievalItemGenerationContract> GenerateAsync(
            RetrievalItemGenerationRequest request,
            CancellationToken cancellationToken)
        {
            Requests.Add(request);
            var concept = request.Concepts[0];
            return Task.FromResult(ContractFactory?.Invoke(request) ?? new RetrievalItemGenerationContract(
                RetrievalItemGenerationVersions.Current,
                [
                    new GeneratedRetrievalItem("Recall", [concept.Id])
                ]));
        }
    }

    private sealed class FakeLearningSourceRepository(LearningSource? source) : ILearningSourceRepository
    {
        public Task<LearningSource?> FindByIdAndUserAsync(Guid sourceId, string userId, CancellationToken cancellationToken) =>
            Task.FromResult(source is not null && source.Id == sourceId && source.UserId == userId ? source : null);

        public Task AddAsync(LearningSource learningSource, CancellationToken cancellationToken) => throw new NotImplementedException();

        public Task<LearningSource?> TryStartProcessingAsync(
            Guid sourceId,
            string userId,
            Guid attemptId,
            DateTimeOffset now,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken) => throw new NotImplementedException();

        public Task FailProcessingAsync(
            Guid sourceId,
            string userId,
            Guid attemptId,
            string errorCode,
            DateTimeOffset now,
            CancellationToken cancellationToken) => throw new NotImplementedException();

        public Task<LearningSourcePage> ListByUserAsync(
            string userId,
            int offset,
            int limit,
            CancellationToken cancellationToken) => throw new NotImplementedException();

        public Task<bool> DeleteByIdAndUserAsync(
            Guid sourceId,
            string userId,
            CancellationToken cancellationToken) => throw new NotImplementedException();
    }

    private sealed class FakeKnowledgeRepository(
        IReadOnlyList<KnowledgeConcept> concepts,
        IReadOnlyList<KnowledgeRelationship> relationships) : IKnowledgeRepository
    {
        public Task<KnowledgeGraph> GetBySourceAndUserAsync(
            Guid sourceId,
            string userId,
            CancellationToken cancellationToken) =>
            Task.FromResult(new KnowledgeGraph(concepts, relationships, []));

        public Task<KnowledgeConcept?> FindConceptByIdAndUserAsync(
            Guid conceptId,
            string userId,
            CancellationToken cancellationToken) => throw new NotImplementedException();

        public Task<KnowledgeRelationship?> FindRelationshipByIdAndUserAsync(
            Guid relationshipId,
            string userId,
            CancellationToken cancellationToken) => throw new NotImplementedException();

        public Task SaveExtractionAsync(
            Guid sourceId,
            string userId,
            Guid attemptId,
            IReadOnlyList<KnowledgeConcept> concepts,
            IReadOnlyList<KnowledgeRelationship> relationships,
            IReadOnlyList<KnowledgeReviewEvent> reviewHistory,
            string? subject,
            string? topic,
            string[]? tags,
            CancellationToken cancellationToken) => throw new NotImplementedException();

        public Task SaveConceptReviewAsync(
            KnowledgeConcept concept,
            KnowledgeReviewEvent reviewEvent,
            CancellationToken cancellationToken) => throw new NotImplementedException();

        public Task SaveRelationshipReviewAsync(
            KnowledgeRelationship relationship,
            KnowledgeReviewEvent reviewEvent,
            CancellationToken cancellationToken) => throw new NotImplementedException();
    }

    private sealed class FakeRetrievalItemRepository : IRetrievalItemRepository
    {
        public IReadOnlyList<RetrievalItem>? Existing { get; set; }

        public int SaveCount { get; private set; }

        public Task<RetrievalItemMutationResult> UpdateIfNotInUnfinishedSessionAsync(
            Guid itemId,
            string userId,
            string prompt,
            RetrievalExerciseType exerciseType,
            string referenceAnswer,
            string evaluationRubric,
            DateTimeOffset now,
            CancellationToken cancellationToken) =>
            Task.FromResult(RetrievalItemMutationResult.NotFound);

        public Task<RetrievalItemMutationResult> SetActiveIfNotInUnfinishedSessionAsync(
            Guid itemId,
            string userId,
            bool isActive,
            DateTimeOffset now,
            CancellationToken cancellationToken) =>
            Task.FromResult(RetrievalItemMutationResult.NotFound);

        public Task<IReadOnlyList<RetrievalItem>?> FindGenerationAsync(
            Guid sourceId,
            string userId,
            string knowledgeFingerprint,
            CancellationToken cancellationToken) => Task.FromResult(Existing);

        public Task<IReadOnlyList<RetrievalItem>?> SaveGenerationAsync(
            Guid sourceId,
            string userId,
            string knowledgeFingerprint,
            IReadOnlyList<RetrievalItem> items,
            CancellationToken cancellationToken)
        {
            SaveCount++;
            return Task.FromResult<IReadOnlyList<RetrievalItem>?>(items);
        }

        public Task<IReadOnlyList<RetrievalItem>> GetBySourceAndUserAsync(
            Guid sourceId,
            string userId,
            CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<RetrievalItem>>([]);

        public Task<RetrievalItem?> FindByIdAndUserAsync(
            Guid itemId,
            string userId,
            CancellationToken cancellationToken) => Task.FromResult<RetrievalItem?>(null);
    }
}
