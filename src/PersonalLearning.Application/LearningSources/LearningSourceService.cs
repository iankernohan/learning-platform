using PersonalLearning.Application.Identity;
using PersonalLearning.Domain.LearningSources;

namespace PersonalLearning.Application.LearningSources;

public sealed class LearningSourceService(
    ICurrentUser currentUser,
    ILearningSourceRepository repository)
{
    public async Task<LearningSource> CreateAsync(
        string originalContent,
        string? subject,
        string? topic,
        string? source,
        string[]? tags,
        CancellationToken cancellationToken)
    {
        var learningSource = new LearningSource(
            currentUser.Subject,
            originalContent,
            subject,
            topic,
            source,
            tags);

        await repository.AddAsync(learningSource, cancellationToken);
        return learningSource;
    }

    public Task<LearningSourcePage> ListAsync(
        int offset,
        int limit,
        CancellationToken cancellationToken)
    {
        return repository.ListByUserAsync(currentUser.Subject, offset, limit, cancellationToken);
    }

    public Task<LearningSourceSummaryPage> ListSummariesAsync(
        int offset,
        int limit,
        LearningSourceListFilter? filter,
        CancellationToken cancellationToken)
    {
        return repository.ListSummariesByUserAsync(currentUser.Subject, offset, limit, filter, cancellationToken);
    }

    public Task<bool> DeleteAsync(
        Guid sourceId,
        CancellationToken cancellationToken)
    {
        return repository.DeleteByIdAndUserAsync(sourceId, currentUser.Subject, cancellationToken);
    }
}
