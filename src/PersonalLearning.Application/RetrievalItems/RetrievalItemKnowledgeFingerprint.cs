using System.Security.Cryptography;
using System.Text;
using PersonalLearning.Domain.Knowledge;

namespace PersonalLearning.Application.RetrievalItems;

public static class RetrievalItemKnowledgeFingerprint
{
    public static string Create(
        Guid sourceId,
        string userId,
        IEnumerable<KnowledgeConcept> concepts,
        IEnumerable<KnowledgeRelationship> relationships)
    {
        ArgumentNullException.ThrowIfNull(concepts);
        ArgumentNullException.ThrowIfNull(relationships);
        var snapshot = new StringBuilder()
            .Append(sourceId.ToString("N"))
            .Append('\n')
            .Append(userId)
            .Append('\n');

        foreach (var concept in concepts.OrderBy(concept => concept.Id))
        {
            snapshot.Append(concept.Id.ToString("N"))
                .Append(':')
                .Append(concept.UpdatedAt.UtcTicks)
            .Append(':')
            .Append(concept.ApplicationEvidence?.Length ?? -1)
            .Append(':')
            .Append(concept.ApplicationEvidence)
            .Append('\n');
        }

        foreach (var relationship in relationships.OrderBy(relationship => relationship.Id))
        {
            snapshot.Append(relationship.Id.ToString("N"))
                .Append(':')
                .Append(relationship.UpdatedAt.UtcTicks)
                .Append('\n');
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(snapshot.ToString())));
    }
}
