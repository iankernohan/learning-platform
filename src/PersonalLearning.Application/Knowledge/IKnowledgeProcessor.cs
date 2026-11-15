namespace PersonalLearning.Application.Knowledge;

public interface IKnowledgeProcessor
{
    Task<KnowledgeExtractionContract> ExtractAsync(
        KnowledgeExtractionRequest request,
        CancellationToken cancellationToken);
}
