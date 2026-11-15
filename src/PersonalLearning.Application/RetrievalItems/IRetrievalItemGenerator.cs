namespace PersonalLearning.Application.RetrievalItems;

public interface IRetrievalItemGenerator
{
    Task<RetrievalItemGenerationContract> GenerateAsync(
        RetrievalItemGenerationRequest request,
        CancellationToken cancellationToken);
}
