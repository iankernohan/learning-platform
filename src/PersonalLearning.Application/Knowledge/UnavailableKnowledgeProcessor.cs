namespace PersonalLearning.Application.Knowledge;

public sealed class UnavailableKnowledgeProcessor : IKnowledgeProcessor
{
    public Task<KnowledgeExtractionContract> ExtractAsync(
        KnowledgeExtractionRequest request,
        CancellationToken cancellationToken)
    {
        throw new KnowledgeProcessorUnavailableException();
    }
}

public sealed class KnowledgeProcessorUnavailableException : Exception
{
    public KnowledgeProcessorUnavailableException()
        : base("No knowledge processor has been approved and configured.")
    {
    }
}
