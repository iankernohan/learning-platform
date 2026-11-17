using PersonalLearning.Domain.RetrievalItems;

public sealed class RetrievalItemTests
{
    [Fact]
    public void UpdateChangesExerciseContentWithoutChangingIdentityOrProvenance()
    {
        var sourceId = Guid.NewGuid();
        var conceptId = Guid.NewGuid();
        var relationshipId = Guid.NewGuid();
        var createdAt = DateTimeOffset.Parse("2026-01-01T00:00:00Z");
        var item = new RetrievalItem(
            "owner",
            sourceId,
            "Original prompt",
            RetrievalExerciseType.Connection,
            "Original answer",
            "Original rubric",
            new string('a', 64),
            3,
            [new RetrievalItemConcept(conceptId, "Source evidence")],
            createdAt,
            relationshipId,
            "Relationship evidence");

        item.Update(
            "Updated prompt",
            RetrievalExerciseType.Recall,
            "Updated answer",
            "Updated rubric",
            createdAt.AddDays(1));

        Assert.Equal("Updated prompt", item.Prompt);
        Assert.Equal(RetrievalExerciseType.Recall, item.ExerciseType);
        Assert.Equal("Updated answer", item.ReferenceAnswer);
        Assert.Equal("Updated rubric", item.EvaluationRubric);
        Assert.Equal(createdAt.AddDays(1), item.UpdatedAt);
        Assert.Equal(createdAt, item.CreatedAt);
        Assert.Equal(sourceId, item.SourceId);
        Assert.Equal(new string('a', 64), item.KnowledgeFingerprint);
        Assert.Equal(3, item.GenerationOrdinal);
        Assert.Equal(conceptId, Assert.Single(item.ConceptLinks).ConceptId);
        Assert.Equal(relationshipId, item.RelationshipId);
        Assert.Equal("Relationship evidence", item.RelationshipEvidence);
    }

    [Fact]
    public void UpdateRejectsUnsupportedExerciseTypeWithoutChangingContent()
    {
        var item = CreateItem();

        Assert.Throws<ArgumentOutOfRangeException>(() => item.Update(
            "Updated prompt",
            (RetrievalExerciseType)999,
            "Updated answer",
            "Updated rubric",
            DateTimeOffset.UtcNow));

        Assert.Equal("Original prompt", item.Prompt);
        Assert.Equal(RetrievalExerciseType.Recall, item.ExerciseType);
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public void UpdateRejectsTextBeyondSupportedLengthsWithoutChangingContent(
        bool longPrompt,
        bool longAnswer,
        bool longRubric)
    {
        var item = CreateItem();
        var prompt = longPrompt ? new string('p', RetrievalItem.MaximumPromptLength + 1) : "Updated prompt";
        var answer = longAnswer
            ? new string('a', RetrievalItem.MaximumReferenceAnswerLength + 1)
            : "Updated answer";
        var rubric = longRubric
            ? new string('r', RetrievalItem.MaximumEvaluationRubricLength + 1)
            : "Updated rubric";

        Assert.Throws<ArgumentOutOfRangeException>(() => item.Update(
            prompt,
            RetrievalExerciseType.Explanation,
            answer,
            rubric,
            DateTimeOffset.UtcNow));

        Assert.Equal("Original prompt", item.Prompt);
        Assert.Equal("Original answer", item.ReferenceAnswer);
        Assert.Equal("Original rubric", item.EvaluationRubric);
    }

    private static RetrievalItem CreateItem() =>
        new(
            "owner",
            Guid.NewGuid(),
            "Original prompt",
            RetrievalExerciseType.Recall,
            "Original answer",
            "Original rubric",
            new string('a', 64),
            0,
            [new RetrievalItemConcept(Guid.NewGuid(), "Source evidence")],
            DateTimeOffset.UtcNow);
}
