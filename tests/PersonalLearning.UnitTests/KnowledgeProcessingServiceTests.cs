using PersonalLearning.Application.AiConsent;
using PersonalLearning.Application.Identity;
using PersonalLearning.Application.Knowledge;
using PersonalLearning.Application.LearningSources;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Domain.LearningSources;

namespace PersonalLearning.UnitTests;

public sealed class KnowledgeProcessingServiceTests
{
    private const string MarkdownSource =
        "## Memory Consolidation\n" +
        "- Long-term potentiation strengthens\n" +
        "  synaptic connections.\n" +
        "Active recall reinforces retrieval paths.";

    [Fact]
    public async Task ProcessAsyncRetriesOnceOnValidationFailureAndSucceedsWhenSecondAttemptIsValid()
    {
        var store = new InMemoryProcessingStore();
        var source = new LearningSource("user-1", MarkdownSource);
        await store.AddAsync(source, CancellationToken.None);

        var processor = new QueueProcessor(
        [
            new KnowledgeExtractionContract(
                KnowledgeExtractionVersions.Current,
                [new ExtractedConcept("c1", "Fabricated", "Def", null, "not present in source", 0.95, [])],
                []),
            new KnowledgeExtractionContract(
                KnowledgeExtractionVersions.Current,
                [new ExtractedConcept("c1", "Active recall", "Reinforces retrieval.", null, "Active recall reinforces retrieval paths.", 0.95, [])],
                [])
        ]);

        var service = CreateService(store, processor);
        var graph = await service.ProcessAsync(source.Id, CancellationToken.None);

        Assert.NotNull(graph);
        Assert.Equal(2, processor.CallCount);
        Assert.Equal(KnowledgeProcessingStatus.Completed, source.ProcessingStatus);
        Assert.Null(source.ProcessingErrorCode);
        var concept = Assert.Single(graph!.Concepts);
        Assert.Equal(KnowledgeReviewStatus.Accepted, concept.ReviewStatus);
    }

    [Fact]
    public async Task ProcessAsyncStopsAfterOneRetryAndFailsWithInvalidExtraction()
    {
        var store = new InMemoryProcessingStore();
        var source = new LearningSource("user-1", MarkdownSource);
        await store.AddAsync(source, CancellationToken.None);

        var invalid = new KnowledgeExtractionContract(
            KnowledgeExtractionVersions.Current,
            [new ExtractedConcept("c1", "Fabricated", "Def", null, "completely ungrounded evidence", 0.95, [])],
            []);
        var processor = new QueueProcessor([invalid, invalid, invalid]);

        var service = CreateService(store, processor);
        var exception = await Assert.ThrowsAsync<KnowledgeExtractionValidationException>(
            () => service.ProcessAsync(source.Id, CancellationToken.None));

        Assert.Equal(KnowledgeExtractionValidationReason.ConceptEvidenceNotFound, exception.Reason);
        Assert.Equal(2, processor.CallCount);
        Assert.Equal(KnowledgeProcessingStatus.Failed, source.ProcessingStatus);
        Assert.Equal("invalid_extraction", source.ProcessingErrorCode);
    }

    [Fact]
    public async Task ProcessAsyncRoutesNormalizedFallbackItemsToNeedsReviewWhileAutoAcceptingExactMatches()
    {
        var store = new InMemoryProcessingStore();
        var source = new LearningSource("user-1", MarkdownSource);
        await store.AddAsync(source, CancellationToken.None);

        var processor = new QueueProcessor(
        [
            new KnowledgeExtractionContract(
                KnowledgeExtractionVersions.Current,
                [
                    new ExtractedConcept(
                        "c1",
                        "Long-term potentiation",
                        "Strengthens synaptic connections.",
                        "   ",
                        "Long-term potentiation strengthens synaptic connections.",
                        0.96,
                        []),
                    new ExtractedConcept(
                        "c2",
                        "Active recall",
                        "Reinforces retrieval paths.",
                        null,
                        "Active recall reinforces retrieval paths.",
                        0.96,
                        [])
                ],
                [
                    new ExtractedRelationship(
                        "c1",
                        "c2",
                        KnowledgeRelationshipType.ContrastsWith,
                        "synaptic connections. Active recall reinforces retrieval paths.",
                        0.95,
                        []),
                    new ExtractedRelationship(
                        "c2",
                        "c1",
                        KnowledgeRelationshipType.Uses,
                        "Active recall reinforces retrieval paths.",
                        0.95,
                        []),
                    new ExtractedRelationship(
                        "c2",
                        "c2",
                        KnowledgeRelationshipType.Uses,
                        "Active recall reinforces retrieval paths.",
                        0.95,
                        []),
                    new ExtractedRelationship(
                        "c2",
                        "dangling",
                        KnowledgeRelationshipType.Uses,
                        "Active recall reinforces retrieval paths.",
                        0.95,
                        [])
                ],
                SuggestedSubject: " ",
                SuggestedTopic: "",
                SuggestedTags: ["neuroscience", "Neuroscience", "  "])
        ]);

        var service = CreateService(store, processor);
        var graph = await service.ProcessAsync(source.Id, CancellationToken.None);

        Assert.NotNull(graph);
        Assert.Equal(1, processor.CallCount);
        Assert.Equal(KnowledgeProcessingStatus.Completed, source.ProcessingStatus);
        Assert.Null(source.Subject);
        Assert.Null(source.Topic);
        Assert.NotNull(source.Tags);
        Assert.Equal(["neuroscience"], source.Tags);

        var normalizedConcept = graph!.Concepts.Single(c => c.Name == "Long-term potentiation");
        var exactConcept = graph.Concepts.Single(c => c.Name == "Active recall");
        Assert.Equal("Long-term potentiation strengthens\n  synaptic connections.", normalizedConcept.Evidence);
        Assert.Null(normalizedConcept.Explanation);
        Assert.Equal(KnowledgeReviewStatus.NeedsReview, normalizedConcept.ReviewStatus);
        Assert.Equal(KnowledgeReviewStatus.Accepted, exactConcept.ReviewStatus);

        Assert.Equal(2, graph.Relationships.Count);
        var normalizedRel = graph.Relationships.Single(r => r.Type == KnowledgeRelationshipType.ContrastsWith);
        var exactRel = graph.Relationships.Single(r => r.Type == KnowledgeRelationshipType.Uses);
        Assert.Equal("synaptic connections.\nActive recall reinforces retrieval paths.", normalizedRel.Evidence);
        Assert.Equal(KnowledgeReviewStatus.NeedsReview, normalizedRel.ReviewStatus);
        Assert.Equal(KnowledgeReviewStatus.Accepted, exactRel.ReviewStatus);
    }

    private static KnowledgeProcessingService CreateService(
        InMemoryProcessingStore store,
        IKnowledgeProcessor processor) =>
        new(
            new FakeCurrentUser(),
            store,
            store,
            new PermissiveConsentGate(),
            processor,
            new KnowledgeExtractionValidator(),
            new KnowledgeAutoAcceptancePolicy(),
            new KnowledgeExtractionNormalizer());

    private sealed class FakeCurrentUser : ICurrentUser
    {
        public string Subject => "user-1";
    }

    private sealed class PermissiveConsentGate : IProviderConsentGate
    {
        public Task EnsureGrantedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class QueueProcessor(IEnumerable<KnowledgeExtractionContract> responses) : IKnowledgeProcessor
    {
        private readonly Queue<KnowledgeExtractionContract> _responses = new(responses);

        public int CallCount { get; private set; }

        public Task<KnowledgeExtractionContract> ExtractAsync(
            KnowledgeExtractionRequest request,
            CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult(_responses.Dequeue());
        }
    }

    private sealed class InMemoryProcessingStore : ILearningSourceRepository, IKnowledgeRepository
    {
        private readonly Dictionary<Guid, LearningSource> _sources = new();
        private readonly List<KnowledgeConcept> _concepts = [];
        private readonly List<KnowledgeRelationship> _relationships = [];
        private readonly List<KnowledgeReviewEvent> _reviewEvents = [];

        public Task AddAsync(LearningSource learningSource, CancellationToken cancellationToken)
        {
            _sources[learningSource.Id] = learningSource;
            return Task.CompletedTask;
        }

        public Task<LearningSource?> FindByIdAndUserAsync(Guid sourceId, string userId, CancellationToken cancellationToken) =>
            Task.FromResult(_sources.TryGetValue(sourceId, out var s) && s.UserId == userId ? s : null);

        public Task<LearningSource?> TryStartProcessingAsync(Guid sourceId, string userId, Guid attemptId, DateTimeOffset now, TimeSpan leaseDuration, CancellationToken cancellationToken)
        {
            if (_sources.TryGetValue(sourceId, out var s) && s.UserId == userId)
            {
                s.StartProcessing(attemptId, now, now + leaseDuration);
                return Task.FromResult<LearningSource?>(s);
            }

            return Task.FromResult<LearningSource?>(null);
        }

        public Task FailProcessingAsync(Guid sourceId, string userId, Guid attemptId, string errorCode, DateTimeOffset now, CancellationToken cancellationToken)
        {
            if (_sources.TryGetValue(sourceId, out var s) && s.UserId == userId && s.ProcessingAttemptId == attemptId)
            {
                s.FailProcessing(attemptId, errorCode, now);
            }

            return Task.CompletedTask;
        }

        public Task<LearningSourcePage> ListByUserAsync(string userId, int offset, int limit, CancellationToken cancellationToken) =>
            throw new NotImplementedException();

        public Task<bool> DeleteByIdAndUserAsync(Guid sourceId, string userId, CancellationToken cancellationToken) =>
            throw new NotImplementedException();

        public Task<KnowledgeGraph> GetBySourceAndUserAsync(Guid sourceId, string userId, CancellationToken cancellationToken) =>
            Task.FromResult(new KnowledgeGraph(
                _concepts.Where(c => c.SourceId == sourceId && c.UserId == userId).ToArray(),
                _relationships.Where(r => r.SourceId == sourceId && r.UserId == userId).ToArray(),
                _reviewEvents.Where(e => e.SourceId == sourceId && e.UserId == userId).ToArray()));

        public Task<KnowledgeConcept?> FindConceptByIdAndUserAsync(Guid conceptId, string userId, CancellationToken cancellationToken) =>
            throw new NotImplementedException();

        public Task<KnowledgeRelationship?> FindRelationshipByIdAndUserAsync(Guid relationshipId, string userId, CancellationToken cancellationToken) =>
            throw new NotImplementedException();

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
            CancellationToken cancellationToken)
        {
            if (_sources.TryGetValue(sourceId, out var s) && s.UserId == userId && s.ProcessingAttemptId == attemptId)
            {
                s.CompleteProcessing(attemptId, DateTimeOffset.UtcNow);
                s.ApplyInferredMetadata(subject, topic, tags);
            }

            _concepts.AddRange(concepts);
            _relationships.AddRange(relationships);
            _reviewEvents.AddRange(reviewHistory);
            return Task.CompletedTask;
        }

        public Task SaveConceptReviewAsync(KnowledgeConcept concept, KnowledgeReviewEvent reviewEvent, CancellationToken cancellationToken) =>
            throw new NotImplementedException();

        public Task SaveRelationshipReviewAsync(KnowledgeRelationship relationship, KnowledgeReviewEvent reviewEvent, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
    }
}
