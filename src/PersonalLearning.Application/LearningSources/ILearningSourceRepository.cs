using PersonalLearning.Domain.LearningSources;

namespace PersonalLearning.Application.LearningSources;

public interface ILearningSourceRepository
{
    Task AddAsync(LearningSource learningSource, CancellationToken cancellationToken);

    Task<LearningSource?> FindByIdAndUserAsync(
        Guid sourceId,
        string userId,
        CancellationToken cancellationToken);

    Task<LearningSource?> TryStartProcessingAsync(
        Guid sourceId,
        string userId,
        Guid attemptId,
        DateTimeOffset now,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken);

    Task FailProcessingAsync(
        Guid sourceId,
        string userId,
        Guid attemptId,
        string errorCode,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    Task<LearningSourcePage> ListByUserAsync(
        string userId,
        int offset,
        int limit,
        CancellationToken cancellationToken);

    async Task<LearningSourceSummaryPage> ListSummariesByUserAsync(
        string userId,
        int offset,
        int limit,
        LearningSourceListFilter? filter,
        CancellationToken cancellationToken)
    {
        var page = await ListByUserAsync(userId, offset, limit, cancellationToken);
        return new LearningSourceSummaryPage(
            page.Items.Select(source => new LearningSourceSummary(source)).ToArray(),
            page.Offset,
            page.Limit,
            page.TotalCount);
    }

    Task<bool> DeleteByIdAndUserAsync(
        Guid sourceId,
        string userId,
        CancellationToken cancellationToken);
}
