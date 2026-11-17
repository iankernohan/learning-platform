using PersonalLearning.Application.Identity;
using PersonalLearning.Domain.RetrievalItems;

namespace PersonalLearning.Application.RetrievalItems;

public sealed class RetrievalItemManagementService(
    ICurrentUser currentUser,
    IRetrievalItemRepository retrievalItemRepository,
    TimeProvider timeProvider)
{
    public Task<RetrievalItemMutationResult> UpdateAsync(
        Guid itemId,
        string prompt,
        RetrievalExerciseType exerciseType,
        string referenceAnswer,
        string evaluationRubric,
        CancellationToken cancellationToken)
    {
        return retrievalItemRepository.UpdateIfNotInUnfinishedSessionAsync(
            itemId,
            currentUser.Subject,
            prompt,
            exerciseType,
            referenceAnswer,
            evaluationRubric,
            timeProvider.GetUtcNow(),
            cancellationToken);
    }

    public Task<RetrievalItemMutationResult> SetActiveAsync(
        Guid itemId,
        bool isActive,
        CancellationToken cancellationToken) =>
        retrievalItemRepository.SetActiveIfNotInUnfinishedSessionAsync(
            itemId,
            currentUser.Subject,
            isActive,
            timeProvider.GetUtcNow(),
            cancellationToken);
}
