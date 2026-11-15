using PersonalLearning.Application.Identity;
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
    private const string SourceText = "Neural networks learn patterns. Backpropagation adjusts weights.";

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
        Assert.Single(generator.Requests);
        Assert.Equal([accepted.Id], generator.Requests[0].Concepts.Select(concept => concept.Id));
        Assert.Equal(SourceText, source.OriginalContent);
    }

    [Fact]
    public async Task ExistingGenerationIsReturnedWithoutRegenerating()
    {
        var source = new LearningSource(UserId, SourceText);
        var concept = CreateConcept(source.Id, "Neural network", "Neural networks learn patterns.", accepted: true);
        var generator = new FakeGenerator();
        var repository = new FakeRetrievalItemRepository();
        var service = CreateService(source, [concept], generator, repository);
        var fingerprint = RetrievalItemKnowledgeFingerprint.Create(source.Id, UserId, [concept]);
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

    private static RetrievalItemGenerationService CreateService(
        LearningSource? source,
        IReadOnlyList<KnowledgeConcept> concepts,
        FakeGenerator generator,
        FakeRetrievalItemRepository retrievalItems) =>
        new(
            new FakeCurrentUser(UserId),
            new FakeLearningSourceRepository(source),
            new FakeKnowledgeRepository(concepts),
            retrievalItems,
            generator,
            new RetrievalItemGenerationValidator());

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

    private sealed class FakeCurrentUser(string subject) : ICurrentUser
    {
        public string Subject => subject;
    }

    private sealed class FakeGenerator : IRetrievalItemGenerator
    {
        public List<RetrievalItemGenerationRequest> Requests { get; } = [];

        public Task<RetrievalItemGenerationContract> GenerateAsync(
            RetrievalItemGenerationRequest request,
            CancellationToken cancellationToken)
        {
            Requests.Add(request);
            var concept = request.Concepts[0];
            return Task.FromResult(new RetrievalItemGenerationContract(
                RetrievalItemGenerationVersions.Current,
                [
                    new GeneratedRetrievalItem(
                        $"What does this explain: {concept.Evidence}?",
                        "Recall",
                        concept.Evidence,
                        $"Award credit for explaining {concept.Evidence}.",
                        [new GeneratedRetrievalEvidence(concept.Id, concept.Evidence)],
                        Enum.GetValues<RetrievalItemGroundedField>()
                            .Select(field => new GeneratedRetrievalFieldGrounding(
                                field,
                                concept.Id,
                                concept.Evidence))
                            .ToArray())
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
    }

    private sealed class FakeKnowledgeRepository(IReadOnlyList<KnowledgeConcept> concepts) : IKnowledgeRepository
    {
        public Task<KnowledgeGraph> GetBySourceAndUserAsync(
            Guid sourceId,
            string userId,
            CancellationToken cancellationToken) =>
            Task.FromResult(new KnowledgeGraph(concepts, [], []));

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
            CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<RetrievalItem>?>(items);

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
