namespace PersonalLearning.Application.RetrievalItems;

public sealed class UnavailableRetrievalItemGenerator : IRetrievalItemGenerator
{
    public Task<RetrievalItemGenerationContract> GenerateAsync(
        RetrievalItemGenerationRequest request,
        CancellationToken cancellationToken)
    {
        throw new RetrievalItemGeneratorUnavailableException();
    }
}

public sealed class RetrievalItemGeneratorUnavailableException : Exception
{
    public RetrievalItemGeneratorUnavailableException()
        : base("Retrieval item generation is not configured.")
    {
    }
}

public sealed class RetrievalItemProviderException(string code)
    : Exception("The configured retrieval provider request failed.")
{
    public string Code { get; } = code;
}
