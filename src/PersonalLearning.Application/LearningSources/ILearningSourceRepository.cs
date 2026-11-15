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
        DateTimeOffset now,
        CancellationToken cancellationToken);

    Task SaveAsync(LearningSource learningSource, CancellationToken cancellationToken);

    Task<LearningSourcePage> ListByUserAsync(
        string userId,
        int offset,
        int limit,
        CancellationToken cancellationToken);
}
