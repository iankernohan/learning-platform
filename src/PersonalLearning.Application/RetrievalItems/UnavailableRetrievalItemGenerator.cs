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

public sealed class RetrievalItemProviderException(
    string code,
    int? providerStatusCode = null,
    string? providerErrorType = null,
    string? providerErrorCode = null,
    string? providerErrorParam = null)
    : Exception("The configured retrieval provider request failed.")
{
    public string Code { get; } = code;

    public int? ProviderStatusCode { get; } = providerStatusCode;

    public string? ProviderErrorType { get; } = providerErrorType;

    public string? ProviderErrorCode { get; } = providerErrorCode;

    public string? ProviderErrorParam { get; } = providerErrorParam;
}
