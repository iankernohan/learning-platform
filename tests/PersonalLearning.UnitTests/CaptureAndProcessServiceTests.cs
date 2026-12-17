using PersonalLearning.Application.AiConsent;
using PersonalLearning.Application.Identity;
using PersonalLearning.Application.Knowledge;
using PersonalLearning.Application.LearningSources;
using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Domain.LearningSources;
using PersonalLearning.Domain.RetrievalItems;

namespace PersonalLearning.UnitTests;

public sealed class CaptureAndProcessServiceTests
{
    private const string OriginalText = "Neural networks learn patterns. Backpropagation adjusts weights.";

    [Fact]
    public async Task CaptureAndProcessCompletesFullPipelineWhenConsentAndProvidersSucceed()
    {
        var fixture = new Fixture();

        var result = await fixture.CreateService().CaptureAndProcessAsync(
            OriginalText,
            subject: null,
            topic: null,
            source: null,
            tags: null,
            CancellationToken.None);

        Assert.True(result.Saved);
        Assert.True(result.Extracted);
        Assert.Equal(1, result.ItemsGenerated);
        Assert.Equal(1, result.NeedsReviewCount);
        Assert.False(result.AiUnavailable);
        Assert.False(result.ConsentRequired);
        Assert.Null(result.ProcessingError);
        Assert.Equal(KnowledgeProcessingStatus.Completed, result.Source.ProcessingStatus);
        Assert.Null(result.Source.ProcessingErrorCode);
        Assert.Equal("Machine Learning", result.Source.Subject);
        Assert.Equal("Neural Networks", result.Source.Topic);
        Assert.NotNull(result.Source.Tags);
        Assert.Equal(["ml", "nn"], result.Source.Tags);
        Assert.Equal(1, fixture.Processor.CallCount);
        Assert.Equal(1, fixture.Generator.CallCount);
    }

    [Fact]
    public async Task CaptureAndProcessSkipsRetrievalGenerationWhenNoConceptIsAutoAccepted()
    {
        var fixture = new Fixture();
        fixture.Processor.OnlyNeedsReview = true;

        var result = await fixture.CreateService().CaptureAndProcessAsync(
            OriginalText,
            null,
            null,
            null,
            null,
            CancellationToken.None);

        Assert.True(result.Saved);
        Assert.True(result.Extracted);
        Assert.Equal(0, result.ItemsGenerated);
        Assert.Equal(1, result.NeedsReviewCount);
        Assert.False(result.AiUnavailable);
        Assert.False(result.ConsentRequired);
        Assert.Null(result.ProcessingError);
        Assert.Equal(0, fixture.Generator.CallCount);
    }

    [Fact]
    public async Task CaptureAndProcessPreservesSourceWhenExtractionValidationOrProviderFails()
    {
        var invalidFixture = new Fixture();
        invalidFixture.Processor.InvalidEvidence = true;

        var invalidResult = await invalidFixture.CreateService().CaptureAndProcessAsync(
            OriginalText, null, null, null, null, CancellationToken.None);

        Assert.True(invalidResult.Saved);
        Assert.False(invalidResult.Extracted);
        Assert.Equal(0, invalidResult.ItemsGenerated);
        Assert.False(invalidResult.AiUnavailable);
        Assert.False(invalidResult.ConsentRequired);
        Assert.NotNull(invalidResult.ProcessingError);
        Assert.Equal(KnowledgeExtractionValidationReason.ConceptEvidenceNotFound, invalidResult.ValidationReason);
        Assert.Equal(2, invalidFixture.Processor.CallCount);
        Assert.Equal(KnowledgeProcessingStatus.Failed, invalidResult.Source.ProcessingStatus);
        Assert.Equal("invalid_extraction", invalidResult.Source.ProcessingErrorCode);
        Assert.Equal(0, invalidFixture.Generator.CallCount);

        var unavailableFixture = new Fixture();
        unavailableFixture.Processor.ThrowUnavailable = true;

        var unavailableResult = await unavailableFixture.CreateService().CaptureAndProcessAsync(
            OriginalText, null, null, null, null, CancellationToken.None);

        Assert.True(unavailableResult.Saved);
        Assert.False(unavailableResult.Extracted);
        Assert.Equal(0, unavailableResult.ItemsGenerated);
        Assert.True(unavailableResult.AiUnavailable);
        Assert.False(unavailableResult.ConsentRequired);
        Assert.Null(unavailableResult.ProcessingError);
        Assert.Equal(KnowledgeProcessingStatus.Failed, unavailableResult.Source.ProcessingStatus);
        Assert.Equal("processor_unavailable", unavailableResult.Source.ProcessingErrorCode);
        Assert.Equal(0, unavailableFixture.Generator.CallCount);
    }

    [Fact]
    public async Task CaptureAndProcessPreservesExtractionWhenRetrievalGenerationFailsOrIsUnavailable()
    {
        var unavailableGen = new Fixture();
        unavailableGen.Generator.ThrowUnavailable = true;

        var unavailableResult = await unavailableGen.CreateService().CaptureAndProcessAsync(
            OriginalText, null, null, null, null, CancellationToken.None);

        Assert.True(unavailableResult.Saved);
        Assert.True(unavailableResult.Extracted);
        Assert.Equal(0, unavailableResult.ItemsGenerated);
        Assert.True(unavailableResult.AiUnavailable);
        Assert.False(unavailableResult.ConsentRequired);
        Assert.Null(unavailableResult.ProcessingError);

        var failedGen = new Fixture();
        failedGen.Generator.ThrowProviderError = true;

        var failedResult = await failedGen.CreateService().CaptureAndProcessAsync(
            OriginalText, null, null, null, null, CancellationToken.None);

        Assert.True(failedResult.Saved);
        Assert.True(failedResult.Extracted);
        Assert.Equal(0, failedResult.ItemsGenerated);
        Assert.False(failedResult.AiUnavailable);
        Assert.False(failedResult.ConsentRequired);
        Assert.NotNull(failedResult.ProcessingError);
    }

    [Fact]
    public async Task CaptureAndProcessPreservesSourceWhenConsentIsNotGranted()
    {
        var fixture = new Fixture();
        fixture.ConsentGate.RequireConsent = true;

        var result = await fixture.CreateService().CaptureAndProcessAsync(
            OriginalText, null, null, null, null, CancellationToken.None);

        Assert.True(result.Saved);
        Assert.False(result.Extracted);
        Assert.Equal(0, result.ItemsGenerated);
        Assert.True(result.ConsentRequired);
        Assert.False(result.AiUnavailable);
        Assert.Null(result.ProcessingError);
        Assert.Equal(KnowledgeProcessingStatus.Pending, result.Source.ProcessingStatus);
        Assert.Equal(0, fixture.Processor.CallCount);
        Assert.Equal(0, fixture.Generator.CallCount);
    }

    [Fact]
    public async Task CaptureAndProcessAutoAcceptsSynthesizedConceptsAndGroundedRelationships()
    {
        var fixture = new Fixture();
        fixture.Processor.CustomExtraction = new KnowledgeExtractionContract(
            KnowledgeExtractionVersions.Current,
            [
                new ExtractedConcept(
                    "c1",
                    "Neural network",
                    "A model composed of layers that learns patterns from data.",
                    null,
                    "Neural networks learn patterns.",
                    0.82,
                    []),
                new ExtractedConcept(
                    "c2",
                    "Backpropagation",
                    "An optimization algorithm that updates model weights.",
                    null,
                    "Backpropagation adjusts weights.",
                    0.80,
                    []),
                new ExtractedConcept(
                    "c3",
                    "Ambiguous term",
                    "Needs review.",
                    null,
                    "Backpropagation adjusts weights.",
                    0.90,
                    [KnowledgeReviewFlag.Ambiguous])
            ],
            [
                new ExtractedRelationship(
                    "c1",
                    "c2",
                    KnowledgeRelationshipType.Uses,
                    "Backpropagation adjusts weights.",
                    0.80,
                    []),
                new ExtractedRelationship(
                    "c2",
                    "c3",
                    KnowledgeRelationshipType.DependsOn,
                    "Backpropagation adjusts weights.",
                    0.75,
                    [])
            ]);

        var result = await fixture.CreateService().CaptureAndProcessAsync(
            OriginalText, null, null, null, null, CancellationToken.None);

        Assert.True(result.Extracted);
        Assert.Equal(1, result.NeedsReviewCount);

        var graph = await fixture.GetKnowledgeAsync(result.Source.Id);
        Assert.Equal(2, graph.Concepts.Count(c => c.ReviewStatus == KnowledgeReviewStatus.Accepted));
        Assert.Equal(1, graph.Concepts.Count(c => c.ReviewStatus == KnowledgeReviewStatus.NeedsReview));
        Assert.Single(graph.Relationships, r => r.ReviewStatus == KnowledgeReviewStatus.Accepted);
        Assert.Single(graph.Relationships, r => r.ReviewStatus == KnowledgeReviewStatus.NeedsReview);

        Assert.Equal(2, graph.ReviewHistory.Count(e => e.ConceptId is not null && e.Action == KnowledgeReviewAction.AutoAccept && e.Actor == KnowledgeReviewActor.System));
        Assert.Single(graph.ReviewHistory, e => e.RelationshipId is not null && e.Action == KnowledgeReviewAction.AutoAccept && e.Actor == KnowledgeReviewActor.System);
    }

    [Fact]
    public async Task CaptureAndProcessRecordsSafeRetrievalProviderDiagnosticsOnFailure()
    {
        var fixture = new Fixture();
        fixture.Generator.ProviderException = new RetrievalItemProviderException(
            "provider_request_failed",
            providerStatusCode: 400,
            providerErrorType: "invalid_request_error",
            providerErrorCode: "invalid_json_schema",
            providerErrorParam: "text.format.schema");

        var result = await fixture.CreateService().CaptureAndProcessAsync(
            OriginalText, null, null, null, null, CancellationToken.None);

        Assert.True(result.Saved);
        Assert.True(result.Extracted);
        Assert.Equal(0, result.ItemsGenerated);
        Assert.NotNull(result.ProcessingError);
        Assert.Equal("ProviderFailed", result.RetrievalFailureCode);
        Assert.NotNull(result.RetrievalProviderDiagnostics);
        Assert.Equal("provider_request_failed", result.RetrievalProviderDiagnostics!.ProviderCode);
        Assert.Equal(400, result.RetrievalProviderDiagnostics.ProviderStatusCode);
        Assert.Equal("invalid_request_error", result.RetrievalProviderDiagnostics.ProviderErrorType);
        Assert.Equal("invalid_json_schema", result.RetrievalProviderDiagnostics.ProviderErrorCode);
        Assert.Equal("text.format.schema", result.RetrievalProviderDiagnostics.ProviderErrorParam);
    }

    [Fact]
    public async Task CaptureAndProcessRecordsRetrievalValidationReasonOnValidationFailure()
    {
        var fixture = new Fixture();
        fixture.Generator.ValidationException = new RetrievalItemGenerationValidationException(
            RetrievalItemGenerationValidationReason.ItemEvidenceNotFound);

        var result = await fixture.CreateService().CaptureAndProcessAsync(
            OriginalText, null, null, null, null, CancellationToken.None);

        Assert.True(result.Saved);
        Assert.True(result.Extracted);
        Assert.Equal(0, result.ItemsGenerated);
        Assert.NotNull(result.ProcessingError);
        Assert.Equal("ValidationFailed", result.RetrievalFailureCode);
        Assert.Equal(RetrievalItemGenerationValidationReason.ItemEvidenceNotFound, result.RetrievalValidationReason);
        Assert.Null(result.RetrievalProviderDiagnostics);
    }

    private sealed class Fixture
    {
        private readonly InMemoryStore _store = new();
        private readonly FakeCurrentUser _currentUser = new();
        public FakeConsentGate ConsentGate { get; } = new();
        public FakeProcessor Processor { get; } = new();
        public FakeGenerator Generator { get; } = new();

        public Task<KnowledgeGraph> GetKnowledgeAsync(Guid sourceId) =>
            ((IKnowledgeRepository)_store).GetBySourceAndUserAsync(sourceId, _currentUser.Subject, CancellationToken.None);

        public CaptureAndProcessService CreateService()
        {
            var sourceService = new LearningSourceService(_currentUser, _store);
            var knowledgeService = new KnowledgeProcessingService(
                _currentUser,
                _store,
                _store,
                ConsentGate,
                Processor,
                new KnowledgeExtractionValidator(),
                new KnowledgeAutoAcceptancePolicy());
            var retrievalService = new RetrievalItemGenerationService(
                _currentUser,
                _store,
                _store,
                _store,
                ConsentGate,
                Generator,
                new PedagogicalRetrievalItemGenerationValidator());
            return new CaptureAndProcessService(
                _currentUser,
                sourceService,
                _store,
                knowledgeService,
                retrievalService);
        }
    }

    private sealed class FakeCurrentUser : ICurrentUser
    {
        public string Subject => "user-1";
    }

    private sealed class FakeConsentGate : IProviderConsentGate
    {
        public bool RequireConsent { get; set; }

        public Task EnsureGrantedAsync(CancellationToken cancellationToken)
        {
            if (RequireConsent)
            {
                throw new ProviderConsentRequiredException();
            }

            return Task.CompletedTask;
        }
    }

    private sealed class FakeProcessor : IKnowledgeProcessor
    {
        public int CallCount { get; private set; }
        public bool OnlyNeedsReview { get; set; }
        public bool InvalidEvidence { get; set; }
        public bool ThrowUnavailable { get; set; }
        public KnowledgeExtractionContract? CustomExtraction { get; set; }

        public Task<KnowledgeExtractionContract> ExtractAsync(
            KnowledgeExtractionRequest request,
            CancellationToken cancellationToken)
        {
            CallCount++;
            if (ThrowUnavailable)
            {
                throw new KnowledgeProcessorUnavailableException();
            }

            if (CustomExtraction is not null)
            {
                return Task.FromResult(CustomExtraction);
            }

            if (InvalidEvidence)
            {
                return Task.FromResult(new KnowledgeExtractionContract(
                    KnowledgeExtractionVersions.Current,
                    [new ExtractedConcept("c1", "Test", "Def", null, "not in source", 0.9, [])],
                    []));
            }

            var concepts = OnlyNeedsReview
                ? new[]
                {
                    new ExtractedConcept(
                        "c2",
                        "Backpropagation",
                        "Adjusts weights.",
                        null,
                        "Backpropagation adjusts weights.",
                        0.4,
                        [KnowledgeReviewFlag.Ambiguous])
                }
                : new[]
                {
                    new ExtractedConcept(
                        "c1",
                        "Neural network",
                        "Neural networks learn patterns.",
                        null,
                        "Neural networks learn patterns.",
                        0.95,
                        []),
                    new ExtractedConcept(
                        "c2",
                        "Backpropagation",
                        "Adjusts weights.",
                        null,
                        "Backpropagation adjusts weights.",
                        0.4,
                        [KnowledgeReviewFlag.Ambiguous])
                };

            return Task.FromResult(new KnowledgeExtractionContract(
                KnowledgeExtractionVersions.Current,
                concepts,
                [],
                "Machine Learning",
                "Neural Networks",
                ["ml", "nn"]));
        }
    }

    private sealed class FakeGenerator : IRetrievalItemGenerator
    {
        public int CallCount { get; private set; }
        public bool ThrowUnavailable { get; set; }
        public bool ThrowProviderError { get; set; }
        public RetrievalItemProviderException? ProviderException { get; set; }
        public RetrievalItemGenerationValidationException? ValidationException { get; set; }

        public Task<RetrievalItemGenerationContract> GenerateAsync(
            RetrievalItemGenerationRequest request,
            CancellationToken cancellationToken)
        {
            CallCount++;
            if (ThrowUnavailable)
            {
                throw new RetrievalItemGeneratorUnavailableException();
            }

            if (ProviderException is not null)
            {
                throw ProviderException;
            }

            if (ValidationException is not null)
            {
                throw ValidationException;
            }

            if (ThrowProviderError)
            {
                throw new RetrievalItemProviderException("provider_failed");
            }

            return Task.FromResult(new RetrievalItemGenerationContract(
                RetrievalItemGenerationVersions.Current,
                [new GeneratedRetrievalItem("Recall", [request.Concepts[0].Id])]));
        }
    }

    private sealed class InMemoryStore : ILearningSourceRepository, IKnowledgeRepository, IRetrievalItemRepository
    {
        private readonly Dictionary<Guid, LearningSource> _sources = new();
        private readonly List<KnowledgeConcept> _concepts = [];
        private readonly List<KnowledgeRelationship> _relationships = [];
        private readonly List<KnowledgeReviewEvent> _reviewEvents = [];
        private readonly List<RetrievalItem> _items = [];

        public Task AddAsync(LearningSource learningSource, CancellationToken cancellationToken)
        {
            _sources[learningSource.Id] = learningSource;
            return Task.CompletedTask;
        }

        Task<LearningSource?> ILearningSourceRepository.FindByIdAndUserAsync(Guid sourceId, string userId, CancellationToken cancellationToken) =>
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

        Task<KnowledgeGraph> IKnowledgeRepository.GetBySourceAndUserAsync(Guid sourceId, string userId, CancellationToken cancellationToken) =>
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

        public Task<IReadOnlyList<RetrievalItem>?> FindGenerationAsync(Guid sourceId, string userId, string knowledgeFingerprint, CancellationToken cancellationToken)
        {
            var matches = _items.Where(i => i.SourceId == sourceId && i.UserId == userId && i.KnowledgeFingerprint == knowledgeFingerprint).ToArray();
            return Task.FromResult<IReadOnlyList<RetrievalItem>?>(matches.Length > 0 ? matches : null);
        }

        public Task<IReadOnlyList<RetrievalItem>?> SaveGenerationAsync(Guid sourceId, string userId, string knowledgeFingerprint, IReadOnlyList<RetrievalItem> items, CancellationToken cancellationToken)
        {
            _items.AddRange(items);
            return Task.FromResult<IReadOnlyList<RetrievalItem>?>(items);
        }

        Task<IReadOnlyList<RetrievalItem>> IRetrievalItemRepository.GetBySourceAndUserAsync(Guid sourceId, string userId, CancellationToken cancellationToken) =>
            throw new NotImplementedException();

        Task<RetrievalItem?> IRetrievalItemRepository.FindByIdAndUserAsync(Guid itemId, string userId, CancellationToken cancellationToken) =>
            throw new NotImplementedException();

        public Task<RetrievalItemMutationResult> UpdateIfNotInUnfinishedSessionAsync(Guid itemId, string userId, string prompt, RetrievalExerciseType exerciseType, string referenceAnswer, string evaluationRubric, DateTimeOffset now, CancellationToken cancellationToken) =>
            throw new NotImplementedException();

        public Task<RetrievalItemMutationResult> SetActiveIfNotInUnfinishedSessionAsync(Guid itemId, string userId, bool isActive, DateTimeOffset now, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
    }
}
