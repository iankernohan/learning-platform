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

    Task<bool> DeleteByIdAndUserAsync(
        Guid sourceId,
        string userId,
        CancellationToken cancellationToken);
}
