using PersonalLearning.Application.Identity;
using PersonalLearning.Application.LearningSources;
using PersonalLearning.Application.AiConsent;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Domain.LearningSources;

namespace PersonalLearning.Application.Knowledge;

public sealed class KnowledgeProcessingService(
    ICurrentUser currentUser,
    ILearningSourceRepository sourceRepository,
    IKnowledgeRepository knowledgeRepository,
    IProviderConsentGate providerConsent,
    IKnowledgeProcessor processor,
    KnowledgeExtractionValidator validator,
    KnowledgeAutoAcceptancePolicy autoAcceptancePolicy,
    KnowledgeExtractionNormalizer? normalizer = null)
{
    private const int MaxExtractionAttempts = 2;
    private static readonly TimeSpan ProcessingLeaseDuration = TimeSpan.FromMinutes(5);

    public async Task<KnowledgeGraph?> GetBySourceAsync(Guid sourceId, CancellationToken cancellationToken)
    {
        var source = await sourceRepository.FindByIdAndUserAsync(
            sourceId,
            currentUser.Subject,
            cancellationToken);
        return source is null
            ? null
            : await knowledgeRepository.GetBySourceAndUserAsync(sourceId, currentUser.Subject, cancellationToken);
    }

    public async Task<KnowledgeGraph?> ProcessAsync(Guid sourceId, CancellationToken cancellationToken)
    {
        var source = await sourceRepository.FindByIdAndUserAsync(
            sourceId,
            currentUser.Subject,
            cancellationToken);
        if (source is null)
        {
            return null;
        }

        if (source.ProcessingStatus == KnowledgeProcessingStatus.Completed)
        {
            return await knowledgeRepository.GetBySourceAndUserAsync(sourceId, currentUser.Subject, cancellationToken);
        }

        await providerConsent.EnsureGrantedAsync(cancellationToken);

        var attemptId = Guid.NewGuid();
        source = await sourceRepository.TryStartProcessingAsync(
            source.Id,
            currentUser.Subject,
            attemptId,
            DateTimeOffset.UtcNow,
            ProcessingLeaseDuration,
            cancellationToken) ?? throw new KnowledgeProcessingInProgressException();

        KnowledgeConcept[] concepts;
        KnowledgeRelationship[] relationships;
        KnowledgeReviewEvent[] reviewHistory;
        try
        {
            var activeNormalizer = normalizer ?? new KnowledgeExtractionNormalizer();
            var metadataValidator = new KnowledgeExtractionMetadataValidator();
            KnowledgeExtractionContract extraction;
            KnowledgeExtractionNormalizationResult normalizationResult;
            for (var validationAttempt = 1; ; validationAttempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var rawExtraction = await processor.ExtractAsync(
                    new KnowledgeExtractionRequest(source.Id, source.OriginalContent, source.Subject, source.Topic),
                    cancellationToken);
                normalizationResult = activeNormalizer.Normalize(rawExtraction, source.OriginalContent);

                try
                {
                    validator.Validate(normalizationResult.Extraction, source.OriginalContent);
                    metadataValidator.Validate(normalizationResult.Extraction);
                    extraction = normalizationResult.Extraction!;
                    break;
                }
                catch (KnowledgeExtractionValidationException) when (validationAttempt < MaxExtractionAttempts)
                {
                }
            }

            source.ApplyInferredMetadata(
                extraction.SuggestedSubject,
                extraction.SuggestedTopic,
                extraction.SuggestedTags);

            var now = DateTimeOffset.UtcNow;
            var reviewEvents = new List<KnowledgeReviewEvent>();
            var conceptsByExtractionId = extraction.Concepts.ToDictionary(
                concept => concept.Id,
                concept =>
                {
                    var knowledgeConcept = new KnowledgeConcept(
                        currentUser.Subject,
                        source.Id,
                        concept.Name,
                        concept.Definition,
                        concept.Explanation,
                        concept.Evidence,
                        concept.Confidence,
                        concept.ReviewFlags.ToArray(),
                        now);

                    if (autoAcceptancePolicy.IsEligible(
                            concept,
                            source.OriginalContent,
                            normalizationResult.UsedNormalizedEvidenceFallback(concept)))
                    {
                        knowledgeConcept.SetReviewStatus(KnowledgeReviewStatus.Accepted, now);
                        reviewEvents.Add(new KnowledgeReviewEvent(
                            knowledgeConcept.UserId,
                            knowledgeConcept.SourceId,
                            knowledgeConcept.Id,
                            null,
                            KnowledgeReviewAction.AutoAccept,
                            KnowledgeReviewActor.System,
                            KnowledgeReviewStatus.NeedsReview.ToString(),
                            KnowledgeReviewStatus.Accepted.ToString(),
                            null,
                            now));
                    }

                    return knowledgeConcept;
                },
                StringComparer.Ordinal);
            concepts = conceptsByExtractionId.Values.ToArray();
            relationships = extraction.Relationships
                .Select(relationship =>
                {
                    var knowledgeRelationship = new KnowledgeRelationship(
                        currentUser.Subject,
                        source.Id,
                        conceptsByExtractionId[relationship.FromConceptId].Id,
                        conceptsByExtractionId[relationship.ToConceptId].Id,
                        relationship.Type,
                        relationship.Evidence,
                        relationship.Confidence,
                        relationship.ReviewFlags.ToArray(),
                        now);

                    if (autoAcceptancePolicy.IsEligible(
                            relationship,
                            source.OriginalContent,
                            normalizationResult.UsedNormalizedEvidenceFallback(relationship)))
                    {
                        knowledgeRelationship.SetReviewStatus(KnowledgeReviewStatus.Accepted, now);
                        reviewEvents.Add(new KnowledgeReviewEvent(
                            knowledgeRelationship.UserId,
                            knowledgeRelationship.SourceId,
                            null,
                            knowledgeRelationship.Id,
                            KnowledgeReviewAction.AutoAccept,
                            KnowledgeReviewActor.System,
                            KnowledgeReviewStatus.NeedsReview.ToString(),
                            KnowledgeReviewStatus.Accepted.ToString(),
                            null,
                            now));
                    }

                    return knowledgeRelationship;
                })
                .ToArray();
            reviewHistory = reviewEvents.ToArray();
        }
        catch (KnowledgeExtractionValidationException)
        {
            await FailAsync(source.Id, attemptId, "invalid_extraction");
            throw;
        }
        catch (KnowledgeProcessorUnavailableException)
        {
            await FailAsync(source.Id, attemptId, "processor_unavailable");
            throw;
        }
        catch (KnowledgeProcessingInProgressException)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            await FailAsync(source.Id, attemptId, "processing_cancelled");
            throw;
        }
        catch (Exception)
        {
            await FailAsync(source.Id, attemptId, "processing_failed");
            throw new KnowledgeProcessingFailedException();
        }

        try
        {
            await knowledgeRepository.SaveExtractionAsync(
                source.Id,
                currentUser.Subject,
                attemptId,
                concepts,
                relationships,
                reviewHistory,
                source.Subject,
                source.Topic,
                source.Tags,
                cancellationToken);
        }
        catch (KnowledgeProcessingLeaseLostException)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            await FailAsync(source.Id, attemptId, "processing_cancelled");
            throw;
        }
        catch (Exception)
        {
            await FailAsync(source.Id, attemptId, "persistence_failed");
            throw new KnowledgeProcessingFailedException();
        }

        return new KnowledgeGraph(
            concepts.OrderBy(concept => concept.CreatedAt).ThenBy(concept => concept.Id).ToArray(),
            relationships.OrderBy(relationship => relationship.CreatedAt).ThenBy(relationship => relationship.Id).ToArray(),
            reviewHistory.OrderBy(reviewEvent => reviewEvent.CreatedAt).ThenBy(reviewEvent => reviewEvent.Id).ToArray());
    }

    private Task FailAsync(Guid sourceId, Guid attemptId, string errorCode)
    {
        return sourceRepository.FailProcessingAsync(
            sourceId,
            currentUser.Subject,
            attemptId,
            errorCode,
            DateTimeOffset.UtcNow,
            CancellationToken.None);
    }
}

public sealed class KnowledgeProcessingInProgressException : Exception
{
    public KnowledgeProcessingInProgressException()
        : base("Knowledge processing is already in progress.")
    {
    }
}

public sealed class KnowledgeProcessingFailedException : Exception
{
    public KnowledgeProcessingFailedException()
        : base("Knowledge processing failed.")
    {
    }
}

public sealed class KnowledgeProcessingLeaseLostException : Exception
{
    public KnowledgeProcessingLeaseLostException()
        : base("The knowledge processing lease is no longer current.")
    {
    }
}
