using PersonalLearning.Application.Identity;
using PersonalLearning.Domain.RetrievalItems;

namespace PersonalLearning.Application.RetrievalItems;

public sealed class RetrievalItemManagementService(
    ICurrentUser currentUser,
    IRetrievalItemRepository retrievalItemRepository,
    TimeProvider timeProvider)
{
    public async Task<bool> UpdateAsync(
        Guid itemId,
        string prompt,
        RetrievalExerciseType exerciseType,
        string referenceAnswer,
        string evaluationRubric,
        CancellationToken cancellationToken)
    {
        var item = await retrievalItemRepository.FindByIdAndUserForUpdateAsync(
            itemId,
            currentUser.Subject,
            cancellationToken);
        if (item is null)
        {
            return false;
        }

        item.Update(prompt, exerciseType, referenceAnswer, evaluationRubric, timeProvider.GetUtcNow());
        await retrievalItemRepository.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> SetActiveAsync(
        Guid itemId,
        bool isActive,
        CancellationToken cancellationToken)
    {
        var item = await retrievalItemRepository.FindByIdAndUserForUpdateAsync(
            itemId,
            currentUser.Subject,
            cancellationToken);
        if (item is null)
        {
            return false;
        }

        item.SetActive(isActive, timeProvider.GetUtcNow());
        await retrievalItemRepository.SaveChangesAsync(cancellationToken);
        return true;
    }
}
