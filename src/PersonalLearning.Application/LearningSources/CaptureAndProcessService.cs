using PersonalLearning.Application.AiConsent;
using PersonalLearning.Application.Identity;
using PersonalLearning.Application.Knowledge;
using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Domain.LearningSources;

namespace PersonalLearning.Application.LearningSources;

public sealed record RetrievalProviderFailureDiagnostics(
    string ProviderCode,
    int? ProviderStatusCode = null,
    string? ProviderErrorType = null,
    string? ProviderErrorCode = null,
    string? ProviderErrorParam = null);

public sealed record CaptureAndProcessResult(
    LearningSource Source,
    bool Saved,
    bool Extracted,
    int ItemsGenerated,
    int NeedsReviewCount,
    bool AiUnavailable,
    bool ConsentRequired,
    string? ProcessingError,
    KnowledgeExtractionValidationReason? ValidationReason = null,
    string? RetrievalFailureCode = null,
    RetrievalProviderFailureDiagnostics? RetrievalProviderDiagnostics = null,
    RetrievalItemGenerationValidationReason? RetrievalValidationReason = null);

public sealed class CaptureAndProcessService(
    ICurrentUser currentUser,
    LearningSourceService sourceService,
    ILearningSourceRepository sourceRepository,
    KnowledgeProcessingService knowledgeProcessingService,
    RetrievalItemGenerationService retrievalItemGenerationService)
{
    public async Task<CaptureAndProcessResult> CaptureAndProcessAsync(
        string originalContent,
        string? subject,
        string? topic,
        string? source,
        string[]? tags,
        CancellationToken cancellationToken)
    {
        var savedSource = await sourceService.CreateAsync(
            originalContent,
            subject,
            topic,
            source,
            tags,
            cancellationToken);

        KnowledgeGraph? graph;
        try
        {
            graph = await knowledgeProcessingService.ProcessAsync(savedSource.Id, cancellationToken);
        }
        catch (ProviderConsentRequiredException)
        {
            return new CaptureAndProcessResult(
                savedSource,
                Saved: true,
                Extracted: false,
                ItemsGenerated: 0,
                NeedsReviewCount: 0,
                AiUnavailable: false,
                ConsentRequired: true,
                ProcessingError: null);
        }
        catch (KnowledgeProcessorUnavailableException)
        {
            var currentSource = await sourceRepository.FindByIdAndUserAsync(
                savedSource.Id,
                currentUser.Subject,
                cancellationToken) ?? savedSource;
            return new CaptureAndProcessResult(
                currentSource,
                Saved: true,
                Extracted: false,
                ItemsGenerated: 0,
                NeedsReviewCount: 0,
                AiUnavailable: true,
                ConsentRequired: false,
                ProcessingError: null);
        }
        catch (KnowledgeExtractionValidationException ex)
        {
            var currentSource = await sourceRepository.FindByIdAndUserAsync(
                savedSource.Id,
                currentUser.Subject,
                cancellationToken) ?? savedSource;
            return new CaptureAndProcessResult(
                currentSource,
                Saved: true,
                Extracted: false,
                ItemsGenerated: 0,
                NeedsReviewCount: 0,
                AiUnavailable: false,
                ConsentRequired: false,
                ProcessingError: ex.Message,
                ValidationReason: ex.Reason);
        }
        catch (Exception ex) when (ex is KnowledgeProcessingFailedException
            or KnowledgeProcessingInProgressException
            or KnowledgeProcessingLeaseLostException)
        {
            var currentSource = await sourceRepository.FindByIdAndUserAsync(
                savedSource.Id,
                currentUser.Subject,
                cancellationToken) ?? savedSource;
            return new CaptureAndProcessResult(
                currentSource,
                Saved: true,
                Extracted: false,
                ItemsGenerated: 0,
                NeedsReviewCount: 0,
                AiUnavailable: false,
                ConsentRequired: false,
                ProcessingError: ex.Message);
        }

        var updatedSource = await sourceRepository.FindByIdAndUserAsync(
            savedSource.Id,
            currentUser.Subject,
            cancellationToken) ?? savedSource;

        var needsReviewCount = graph is null
            ? 0
            : graph.Concepts.Count(concept => concept.ReviewStatus == KnowledgeReviewStatus.NeedsReview);
        var hasAcceptedConcepts = graph is not null &&
            graph.Concepts.Any(concept => concept.ReviewStatus == KnowledgeReviewStatus.Accepted);

        var itemsGenerated = 0;
        var aiUnavailable = false;
        var consentRequired = false;
        string? processingError = null;
        string? retrievalFailureCode = null;
        RetrievalProviderFailureDiagnostics? retrievalProviderDiagnostics = null;
        RetrievalItemGenerationValidationReason? retrievalValidationReason = null;
        if (hasAcceptedConcepts)
        {
            try
            {
                var generated = await retrievalItemGenerationService.GenerateAsync(
                    savedSource.Id,
                    cancellationToken);
                itemsGenerated = generated?.Count ?? 0;
            }
            catch (ProviderConsentRequiredException)
            {
                consentRequired = true;
            }
            catch (RetrievalItemGeneratorUnavailableException)
            {
                aiUnavailable = true;
            }
            catch (RetrievalItemProviderException ex)
            {
                processingError = ex.Message;
                retrievalFailureCode = "ProviderFailed";
                retrievalProviderDiagnostics = new RetrievalProviderFailureDiagnostics(
                    ex.Code,
                    ex.ProviderStatusCode,
                    ex.ProviderErrorType,
                    ex.ProviderErrorCode,
                    ex.ProviderErrorParam);
            }
            catch (RetrievalItemGenerationValidationException ex)
            {
                processingError = ex.Message;
                retrievalFailureCode = "ValidationFailed";
                retrievalValidationReason = ex.Reason;
            }
            catch (RetrievalItemKnowledgeChangedException ex)
            {
                processingError = ex.Message;
                retrievalFailureCode = "KnowledgeChanged";
            }
            catch (NoApprovedRetrievalConceptsException ex)
            {
                processingError = ex.Message;
                retrievalFailureCode = "NoApprovedConcepts";
            }
        }

        return new CaptureAndProcessResult(
            updatedSource,
            Saved: true,
            Extracted: graph is not null,
            ItemsGenerated: itemsGenerated,
            NeedsReviewCount: needsReviewCount,
            AiUnavailable: aiUnavailable,
            ConsentRequired: consentRequired,
            ProcessingError: processingError,
            RetrievalFailureCode: retrievalFailureCode,
            RetrievalProviderDiagnostics: retrievalProviderDiagnostics,
            RetrievalValidationReason: retrievalValidationReason);
    }
}
