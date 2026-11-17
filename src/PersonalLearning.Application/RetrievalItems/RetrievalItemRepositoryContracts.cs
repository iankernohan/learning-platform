using PersonalLearning.Domain.RetrievalItems;

namespace PersonalLearning.Application.RetrievalItems;

public interface IRetrievalItemRepository
{
    Task<IReadOnlyList<RetrievalItem>> GetBySourceAndUserAsync(
        Guid sourceId,
        string userId,
        CancellationToken cancellationToken);

    Task<RetrievalItem?> FindByIdAndUserAsync(
        Guid itemId,
        string userId,
        CancellationToken cancellationToken);

    Task<RetrievalItem?> FindByIdAndUserForUpdateAsync(
        Guid itemId,
        string userId,
        CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);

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
