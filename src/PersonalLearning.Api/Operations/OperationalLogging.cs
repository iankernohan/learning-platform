namespace PersonalLearning.Api.Operations;

internal static partial class OperationalLogging
{
    public const string CategoryName = "PersonalLearning.Api.Operations";

    [LoggerMessage(
        EventId = 1000,
        Level = LogLevel.Information,
        Message = "API startup configuration: Environment={EnvironmentName}, AuthMode={AuthMode}, DatabaseConfigured={DatabaseConfigured}, ForwardedHeadersForwardLimit={ForwardLimit}, ForwardedHeadersTrustAnyProxy={TrustAnyProxy}, ForwardedHeadersKnownProxies={KnownProxyCount}, ForwardedHeadersKnownNetworks={KnownNetworkCount}, OpenApiEnabled={OpenApiEnabled}, CorsAllowedOrigins={CorsAllowedOriginCount}")]
    public static partial void LogStartupConfiguration(
        ILogger logger,
        string environmentName,
        string authMode,
        bool databaseConfigured,
        int forwardLimit,
        bool trustAnyProxy,
        int knownProxyCount,
        int knownNetworkCount,
        bool openApiEnabled,
        int corsAllowedOriginCount);

    [LoggerMessage(
        EventId = 1001,
        Level = LogLevel.Information,
        Message = "AI workflow startup configuration: Workflow={Workflow}, Enabled={Enabled}, Provider={Provider}, Model={Model}")]
    public static partial void LogStartupWorkflowConfiguration(
        ILogger logger,
        string workflow,
        bool enabled,
        string provider,
        string model);

    [LoggerMessage(
        EventId = 1002,
        Level = LogLevel.Warning,
        Message = "Readiness check unavailable: Endpoint={Endpoint}, StatusCode={StatusCode}, Reason={Reason}, ExceptionType={ExceptionType}")]
    public static partial void LogReadinessUnavailable(
        ILogger logger,
        string endpoint,
        int statusCode,
        string reason,
        string exceptionType);

    [LoggerMessage(
        EventId = 1003,
        Level = LogLevel.Error,
        Message = "Unhandled server exception: ErrorCode={ErrorCode}, StatusCode={StatusCode}, HttpMethod={HttpMethod}, Route={Route}, ExceptionType={ExceptionType}, TraceId={TraceId}")]
    public static partial void LogUnhandledException(
        ILogger logger,
        string errorCode,
        int statusCode,
        string httpMethod,
        string route,
        string exceptionType,
        string traceId);

    [LoggerMessage(
        EventId = 1004,
        Level = LogLevel.Warning,
        Message = "Workflow request did not complete: Workflow={Workflow}, ErrorCode={ErrorCode}, StatusCode={StatusCode}, TraceId={TraceId}")]
    public static partial void LogWorkflowWarning(
        ILogger logger,
        string workflow,
        string errorCode,
        int statusCode,
        string traceId);

    [LoggerMessage(
        EventId = 1008,
        Level = LogLevel.Warning,
        Message = "Workflow request did not complete: Workflow={Workflow}, ErrorCode={ErrorCode}, Reason={Reason}, StatusCode={StatusCode}, TraceId={TraceId}")]
    public static partial void LogWorkflowValidationWarning(
        ILogger logger,
        string workflow,
        string errorCode,
        string reason,
        int statusCode,
        string traceId);

    [LoggerMessage(
        EventId = 1005,
        Level = LogLevel.Error,
        Message = "Workflow provider failure: Workflow={Workflow}, ErrorCode={ErrorCode}, StatusCode={StatusCode}, TraceId={TraceId}")]
    public static partial void LogWorkflowError(
        ILogger logger,
        string workflow,
        string errorCode,
        int statusCode,
        string traceId);

    [LoggerMessage(
        EventId = 1009,
        Level = LogLevel.Error,
        Message = "Workflow provider failure: Workflow={Workflow}, ErrorCode={ErrorCode}, ProviderCode={ProviderCode}, ProviderStatusCode={ProviderStatusCode}, ProviderErrorType={ProviderErrorType}, ProviderErrorCode={ProviderErrorCode}, ProviderErrorParam={ProviderErrorParam}, StatusCode={StatusCode}, TraceId={TraceId}")]
    public static partial void LogWorkflowProviderError(
        ILogger logger,
        string workflow,
        string errorCode,
        string providerCode,
        int? providerStatusCode,
        string? providerErrorType,
        string? providerErrorCode,
        string? providerErrorParam,
        int statusCode,
        string traceId);

    [LoggerMessage(
        EventId = 1010,
        Level = LogLevel.Warning,
        Message = "Workflow provider did not complete: Workflow={Workflow}, ErrorCode={ErrorCode}, ProviderCode={ProviderCode}, ProviderStatusCode={ProviderStatusCode}, ProviderErrorType={ProviderErrorType}, ProviderErrorCode={ProviderErrorCode}, ProviderErrorParam={ProviderErrorParam}, StatusCode={StatusCode}, TraceId={TraceId}")]
    public static partial void LogWorkflowProviderWarning(
        ILogger logger,
        string workflow,
        string errorCode,
        string providerCode,
        int? providerStatusCode,
        string? providerErrorType,
        string? providerErrorCode,
        string? providerErrorParam,
        int statusCode,
        string traceId);

    [LoggerMessage(
        EventId = 1006,
        Level = LogLevel.Information,
        Message = "Request canceled by client: StatusCode={StatusCode}, HttpMethod={HttpMethod}, Route={Route}, TraceId={TraceId}")]
    public static partial void LogRequestCanceled(
        ILogger logger,
        int statusCode,
        string httpMethod,
        string route,
        string traceId);

    [LoggerMessage(
        EventId = 1007,
        Level = LogLevel.Information,
        Message = "Review reminder dispatch completed: OptedInUsersChecked={OptedInUsersChecked}, SentCount={SentCount}, SkippedZeroDueCount={SkippedZeroDueCount}, SkippedOutsideWindowCount={SkippedOutsideWindowCount}, SkippedAlreadyDispatchedCount={SkippedAlreadyDispatchedCount}, FailedCount={FailedCount}, PushSentCount={PushSentCount}, PushPrunedCount={PushPrunedCount}, PushFailedCount={PushFailedCount}")]
    public static partial void LogReminderDispatchCompleted(
        ILogger logger,
        int optedInUsersChecked,
        int sentCount,
        int skippedZeroDueCount,
        int skippedOutsideWindowCount,
        int skippedAlreadyDispatchedCount,
        int failedCount,
        int pushSentCount,
        int pushPrunedCount,
        int pushFailedCount);
}
