using PersonalLearning.Domain.RetrievalItems;

namespace PersonalLearning.Application.RetrievalItems;

public interface IRetrievalItemRepository
{
    Task<RetrievalItemMutationResult> UpdateIfNotInUnfinishedSessionAsync(
        Guid itemId,
        string userId,
        string prompt,
        RetrievalExerciseType exerciseType,
        string referenceAnswer,
        string evaluationRubric,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    Task<RetrievalItemMutationResult> SetActiveIfNotInUnfinishedSessionAsync(
        Guid itemId,
        string userId,
        bool isActive,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<RetrievalItem>> GetBySourceAndUserAsync(
        Guid sourceId,
        string userId,
        CancellationToken cancellationToken);

    Task<RetrievalItem?> FindByIdAndUserAsync(
        Guid itemId,
        string userId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<RetrievalItem>?> FindGenerationAsync(
        Guid sourceId,
        string userId,
        string knowledgeFingerprint,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<RetrievalItem>?> SaveGenerationAsync(
        Guid sourceId,
        string userId,
        string knowledgeFingerprint,
        IReadOnlyList<RetrievalItem> items,
        CancellationToken cancellationToken);
}

public enum RetrievalItemMutationResult
{
    Updated,
    NotFound,
    UnfinishedSessionConflict,
    InvalidExerciseType
}
