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

        if (source.ProcessingStatus == KnowledgeProcessingStatus.Processing)
        {
            throw new KnowledgeProcessingInProgressException();
        }

        source = await sourceRepository.TryStartProcessingAsync(
            source.Id,
            currentUser.Subject,
            DateTimeOffset.UtcNow,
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
            await FailAsync(source, "invalid_extraction");
            throw;
        }
        catch (KnowledgeProcessorUnavailableException)
        {
            await FailAsync(source, "processor_unavailable");
            throw;
        }
        catch (KnowledgeProcessingInProgressException)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            await FailAsync(source, "processing_cancelled");
            throw;
        }
        catch (Exception)
        {
            await FailAsync(source, "processing_failed");
            throw new KnowledgeProcessingFailedException();
        }

        source.CompleteProcessing(DateTimeOffset.UtcNow);
        try
        {
            await knowledgeRepository.SaveExtractionAsync(source, concepts, relationships, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            await FailAsync(source, "processing_cancelled");
            throw;
        }
        catch (Exception)
        {
            await FailAsync(source, "persistence_failed");
            throw new KnowledgeProcessingFailedException();
        }

        return new KnowledgeGraph(
            concepts.OrderBy(concept => concept.CreatedAt).ThenBy(concept => concept.Id).ToArray(),
            relationships.OrderBy(relationship => relationship.CreatedAt).ThenBy(relationship => relationship.Id).ToArray(),
            []);
    }

    private async Task FailAsync(LearningSource source, string errorCode)
    {
        source.FailProcessing(errorCode, DateTimeOffset.UtcNow);
        await sourceRepository.SaveAsync(source, CancellationToken.None);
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
