using System.Text.Json;
using PersonalLearning.Application.Identity;
using PersonalLearning.Application.Knowledge;
using PersonalLearning.Application.LearningSources;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Domain.LearningSources;

namespace PersonalLearning.UnitTests;

public sealed class KnowledgeReviewServiceTests
{
    private const string UserId = "owner";
    private const string OriginalContent = "The source contains an exact application example.";

    [Fact]
    public async Task CorrectConceptRecordsReviewedSourceEvidenceAndRequiresAcceptance()
    {
        var (service, concept, repository) = CreateService();

        var corrected = await service.CorrectConceptAsync(
            concept.Id,
            concept.Name,
            concept.Definition,
            concept.Explanation,
            "exact application example",
            true,
            CancellationToken.None);

        Assert.True(corrected);
        Assert.Equal("exact application example", concept.ApplicationEvidence);
        Assert.Equal(KnowledgeReviewStatus.NeedsReview, concept.ReviewStatus);
        var reviewEvent = Assert.Single(repository.ReviewEvents);
        Assert.Equal(KnowledgeReviewAction.Correct, reviewEvent.Action);
        Assert.Equal(KnowledgeReviewActor.User, reviewEvent.Actor);
        Assert.Contains("\"ApplicationEvidence\":null", reviewEvent.OldValue, StringComparison.Ordinal);
        using var newValue = JsonDocument.Parse(reviewEvent.NewValue);
        Assert.Equal(
            "exact application example",
            newValue.RootElement.GetProperty("ApplicationEvidence").GetString());
    }

    [Theory]
    [InlineData("not present in the source")]
    [InlineData("")]
    [InlineData(" ")]
    public async Task CorrectConceptRejectsInvalidEvidenceWithoutMutation(string applicationEvidence)
    {
        var (service, concept, repository) = CreateService();
        concept.SetReviewStatus(KnowledgeReviewStatus.Accepted, DateTimeOffset.UtcNow);
        var originalUpdatedAt = concept.UpdatedAt;

        await Assert.ThrowsAsync<KnowledgeApplicationEvidenceValidationException>(() =>
            service.CorrectConceptAsync(
                concept.Id,
                "Corrected name",
                "Corrected definition.",
                null,
                applicationEvidence,
                true,
                CancellationToken.None));

        Assert.Equal("Concept", concept.Name);
        Assert.Equal("Original definition.", concept.Definition);
        Assert.Equal(KnowledgeReviewStatus.Accepted, concept.ReviewStatus);
        Assert.Equal(originalUpdatedAt, concept.UpdatedAt);
        Assert.Empty(repository.ReviewEvents);
    }

    [Fact]
    public async Task CorrectConceptRejectsEvidenceBeyondTheDocumentedLimit()
    {
        var (service, concept, repository) = CreateService();

        await Assert.ThrowsAsync<KnowledgeApplicationEvidenceValidationException>(() =>
            service.CorrectConceptAsync(
                concept.Id,
                concept.Name,
                concept.Definition,
                concept.Explanation,
                new string('x', KnowledgeConcept.MaxApplicationEvidenceLength + 1),
                true,
                CancellationToken.None));

        Assert.Null(concept.ApplicationEvidence);
        Assert.Empty(repository.ReviewEvents);
    }

    [Fact]
    public async Task CorrectionWithoutApplicationEvidencePreservesExistingEvidence()
    {
        const string applicationEvidence = "exact application example";
        var (service, concept, repository) = CreateService(applicationEvidence);
        concept.SetReviewStatus(KnowledgeReviewStatus.Accepted, DateTimeOffset.UtcNow);

        var corrected = await service.CorrectConceptAsync(
            concept.Id,
            "Corrected name",
            concept.Definition,
            concept.Explanation,
            null,
            false,
            CancellationToken.None);

        Assert.True(corrected);
        Assert.Equal(applicationEvidence, concept.ApplicationEvidence);
        Assert.Equal(KnowledgeReviewStatus.NeedsReview, concept.ReviewStatus);
        var reviewEvent = Assert.Single(repository.ReviewEvents);
        using var oldValue = JsonDocument.Parse(reviewEvent.OldValue);
        using var newValue = JsonDocument.Parse(reviewEvent.NewValue);
        Assert.Equal(applicationEvidence, oldValue.RootElement.GetProperty("ApplicationEvidence").GetString());
        Assert.Equal(applicationEvidence, newValue.RootElement.GetProperty("ApplicationEvidence").GetString());
    }

    [Fact]
    public async Task ExplicitNullApplicationEvidenceClearsExistingEvidence()
    {
        const string applicationEvidence = "exact application example";
        var (service, concept, repository) = CreateService(applicationEvidence);

        var corrected = await service.CorrectConceptAsync(
            concept.Id,
            concept.Name,
            concept.Definition,
            concept.Explanation,
            null,
            true,
            CancellationToken.None);

        Assert.True(corrected);
        Assert.Null(concept.ApplicationEvidence);
        var reviewEvent = Assert.Single(repository.ReviewEvents);
        using var oldValue = JsonDocument.Parse(reviewEvent.OldValue);
        using var newValue = JsonDocument.Parse(reviewEvent.NewValue);
        Assert.Equal(applicationEvidence, oldValue.RootElement.GetProperty("ApplicationEvidence").GetString());
        Assert.Null(newValue.RootElement.GetProperty("ApplicationEvidence").GetString());
    }

    private static (KnowledgeReviewService Service, KnowledgeConcept Concept, FakeKnowledgeRepository Repository)
        CreateService(string? applicationEvidence = null)
    {
        var source = new LearningSource(UserId, OriginalContent);
        var concept = new KnowledgeConcept(
            UserId,
            source.Id,
            "Concept",
            "Original definition.",
            null,
            "The source contains",
            0.9,
            [],
            DateTimeOffset.UtcNow,
            applicationEvidence);
        var knowledgeRepository = new FakeKnowledgeRepository(concept);
        return (
            new KnowledgeReviewService(
                new FakeCurrentUser(),
                new FakeLearningSourceRepository(source),
                knowledgeRepository),
            concept,
            knowledgeRepository);
    }

    private sealed class FakeCurrentUser : ICurrentUser
    {
        public string Subject => UserId;
    }

    private sealed class FakeLearningSourceRepository(LearningSource source) : ILearningSourceRepository
    {
        public Task<LearningSource?> FindByIdAndUserAsync(
            Guid sourceId,
            string userId,
            CancellationToken cancellationToken) =>
            Task.FromResult(source.Id == sourceId && source.UserId == userId ? source : null);

        public Task AddAsync(LearningSource learningSource, CancellationToken cancellationToken) =>
            throw new NotImplementedException();

        public Task<LearningSource?> TryStartProcessingAsync(
            Guid sourceId,
            string userId,
            Guid attemptId,
            DateTimeOffset now,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken) =>
            throw new NotImplementedException();

        public Task FailProcessingAsync(
            Guid sourceId,
            string userId,
            Guid attemptId,
            string errorCode,
            DateTimeOffset now,
            CancellationToken cancellationToken) =>
            throw new NotImplementedException();

        public Task<LearningSourcePage> ListByUserAsync(
            string userId,
            int offset,
            int limit,
            CancellationToken cancellationToken) =>
            throw new NotImplementedException();

        public Task<bool> DeleteByIdAndUserAsync(
            Guid sourceId,
            string userId,
            CancellationToken cancellationToken) =>
            throw new NotImplementedException();
    }

    private sealed class FakeKnowledgeRepository(KnowledgeConcept concept) : IKnowledgeRepository
    {
        public List<KnowledgeReviewEvent> ReviewEvents { get; } = [];

        public Task<KnowledgeConcept?> FindConceptByIdAndUserAsync(
            Guid conceptId,
            string userId,
            CancellationToken cancellationToken) =>
            Task.FromResult(concept.Id == conceptId && concept.UserId == userId ? concept : null);

        public Task SaveConceptReviewAsync(
            KnowledgeConcept correctedConcept,
            KnowledgeReviewEvent reviewEvent,
            CancellationToken cancellationToken)
        {
            ReviewEvents.Add(reviewEvent);
            return Task.CompletedTask;
        }

        public Task<KnowledgeGraph> GetBySourceAndUserAsync(
            Guid sourceId,
            string userId,
            CancellationToken cancellationToken) =>
            throw new NotImplementedException();

        public Task<KnowledgeRelationship?> FindRelationshipByIdAndUserAsync(
            Guid relationshipId,
            string userId,
            CancellationToken cancellationToken) =>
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
            CancellationToken cancellationToken) =>
            throw new NotImplementedException();

        public Task SaveRelationshipReviewAsync(
            KnowledgeRelationship relationship,
            KnowledgeReviewEvent reviewEvent,
            CancellationToken cancellationToken) =>
            throw new NotImplementedException();
    }
}
