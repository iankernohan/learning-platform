namespace PersonalLearning.Domain.RetrievalItems;

public sealed class RetrievalItemConcept
{
    private RetrievalItemConcept()
    {
        Evidence = null!;
    }

    public RetrievalItemConcept(Guid conceptId, string evidence)
    {
        if (conceptId == Guid.Empty)
        {
            throw new ArgumentException("A concept ID is required.", nameof(conceptId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(evidence);

        ConceptId = conceptId;
        Evidence = evidence;
    }

    public Guid RetrievalItemId { get; private set; }

    public Guid ConceptId { get; private set; }

    public string Evidence { get; private set; }
}
