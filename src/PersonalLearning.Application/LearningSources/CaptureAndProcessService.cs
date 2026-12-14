using PersonalLearning.Application.AiConsent;
using PersonalLearning.Application.Identity;
using PersonalLearning.Application.Knowledge;
using PersonalLearning.Application.RetrievalItems;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Domain.LearningSources;

namespace PersonalLearning.Application.LearningSources;

public sealed record CaptureAndProcessResult(
    LearningSource Source,
    bool Saved,
    bool Extracted,
    int ItemsGenerated,
    int NeedsReviewCount,
    bool AiUnavailable,
    bool ConsentRequired,
    string? ProcessingError,
    KnowledgeExtractionValidationReason? ValidationReason = null);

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
            catch (Exception ex) when (ex is RetrievalItemGenerationValidationException
                or RetrievalItemProviderException
                or RetrievalItemKnowledgeChangedException
                or NoApprovedRetrievalConceptsException)
            {
                processingError = ex.Message;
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
            ProcessingError: processingError);
    }
}
