using PersonalLearning.Domain.LearningSources;

namespace PersonalLearning.Application.LearningSources;

public interface ILearningSourceRepository
{
    Task AddAsync(LearningSource learningSource, CancellationToken cancellationToken);

    Task<LearningSourcePage> ListByUserAsync(
        string userId,
        int offset,
        int limit,
        CancellationToken cancellationToken);
}
