using PersonalLearning.Application.Identity;
using PersonalLearning.Application.LearningSources;
using PersonalLearning.Domain.Knowledge;
using PersonalLearning.Domain.LearningSources;

namespace PersonalLearning.Application.Knowledge;

public sealed class KnowledgeProcessingService(
    ICurrentUser currentUser,
    ILearningSourceRepository sourceRepository,
    IKnowledgeRepository knowledgeRepository,
    IKnowledgeProcessor processor,
    KnowledgeExtractionValidator validator)
{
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
        try
        {
            var extraction = await processor.ExtractAsync(
                new KnowledgeExtractionRequest(source.Id, source.OriginalContent, source.Subject, source.Topic),
                cancellationToken);
            validator.Validate(extraction, source.OriginalContent);

            var now = DateTimeOffset.UtcNow;
            var conceptsByExtractionId = extraction.Concepts.ToDictionary(
                concept => concept.Id,
                concept => new KnowledgeConcept(
                    currentUser.Subject,
                    source.Id,
                    concept.Name,
                    concept.Definition,
                    concept.Explanation,
                    concept.Evidence,
                    concept.Confidence,
                    concept.ReviewFlags.ToArray(),
                    now),
                StringComparer.Ordinal);
            concepts = conceptsByExtractionId.Values.ToArray();
            relationships = extraction.Relationships
                .Select(relationship => new KnowledgeRelationship(
                    currentUser.Subject,
                    source.Id,
                    conceptsByExtractionId[relationship.FromConceptId].Id,
                    conceptsByExtractionId[relationship.ToConceptId].Id,
                    relationship.Type,
                    relationship.Evidence,
                    relationship.Confidence,
                    relationship.ReviewFlags.ToArray(),
                    now))
                .ToArray();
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
            []);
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
