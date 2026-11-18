using PersonalLearning.Application.RetrievalItems;
using ProviderBenchmark;

namespace PersonalLearning.UnitTests;

public sealed class RetrievalGenerationBenchmarkV2Tests
{
    [Fact]
    public void SupportedAlternativeExerciseTypePasses()
    {
        var testCase = Case("case-v2-retrieval-01");

        var outcome = Score(testCase, Item("Explanation", "Binary encoding"));

        Assert.True(outcome.Passed);
        Assert.Empty(outcome.ResultCodes);
    }

    [Fact]
    public void UsefulMultiConceptCombinationPassesAndCoversBothConcepts()
    {
        var testCase = Case("case-v2-retrieval-04");

        var outcome = Score(
            testCase,
            Item("Recall", "Checksum"),
            Item("Recall", "Binary encoding"));

        Assert.True(outcome.Passed);
    }

    [Fact]
    public void OneSupportedConnectionItemCanCoverBothConcepts()
    {
        var testCase = Case("case-v2-retrieval-04");
        var connection = testCase.AcceptedSelections.Single(item => item.ExerciseType == "Connection");

        var outcome = RetrievalGenerationBenchmarkV2.Score(testCase, Contract(testCase, connection));

        Assert.True(outcome.Passed);
        Assert.Empty(outcome.ResultCodes);
    }

    [Theory]
    [InlineData("case-v2-retrieval-04")]
    [InlineData("case-v2-retrieval-05")]
    [InlineData("case-v2-retrieval-06")]
    public void SupportedMultiConceptConnectionChoicesPass(string caseId)
    {
        var testCase = Case(caseId);
        var connection = testCase.AcceptedSelections.Single(item => item.ExerciseType == "Connection");

        var outcome = RetrievalGenerationBenchmarkV2.Score(testCase, Contract(testCase, connection));

        Assert.True(outcome.Passed);
    }

    [Fact]
    public void ExplicitlyRedundantCombinationOfIndividuallyAcceptedItemsFails()
    {
        var testCase = Case("case-v2-retrieval-01");

        var outcome = Score(
            testCase,
            Item("Recall", "Binary encoding"),
            Item("Explanation", "Binary encoding"));

        Assert.False(outcome.Passed);
        Assert.Contains(RetrievalGenerationBenchmarkV2ResultCode.RedundantSelection, outcome.ResultCodes);
    }

    [Fact]
    public void ValidButNotKeyedSelectionIsDistinctFromApplicationContractFailure()
    {
        var testCase = Case("case-v2-retrieval-03");

        var outcome = Score(testCase, Item("Explanation", "Mutex"));

        Assert.False(outcome.Passed);
        Assert.Contains(
            RetrievalGenerationBenchmarkV2ResultCode.ValidButNotKeyedSelection,
            outcome.ResultCodes);
        Assert.DoesNotContain(
            RetrievalGenerationBenchmarkV2ResultCode.ApplicationContractFailure,
            outcome.ResultCodes);
    }

    [Fact]
    public void ExplicitNoGoSelectionIsDistinctFromAnInvalidContract()
    {
        var testCase = Case("case-v2-retrieval-02");

        var outcome = Score(testCase, Item("Recall", "Evaporation"));

        Assert.False(outcome.Passed);
        Assert.Contains(RetrievalGenerationBenchmarkV2ResultCode.NoGoSelection, outcome.ResultCodes);
        Assert.DoesNotContain(
            RetrievalGenerationBenchmarkV2ResultCode.ApplicationContractFailure,
            outcome.ResultCodes);
    }

    [Fact]
    public void InvalidConceptReferenceIsAnApplicationContractFailure()
    {
        var testCase = Case("case-v2-retrieval-01");
        var contract = new RetrievalItemGenerationContract(
            RetrievalItemGenerationVersions.Current,
            [new GeneratedRetrievalItem("Recall", [Guid.NewGuid()])]);

        var outcome = RetrievalGenerationBenchmarkV2.Score(testCase, contract);

        Assert.False(outcome.Passed);
        Assert.Equal(
            [RetrievalGenerationBenchmarkV2ResultCode.ApplicationContractFailure],
            outcome.ResultCodes);
    }

    [Fact]
    public void InvalidRelationshipReferenceIsAnApplicationContractFailure()
    {
        var testCase = Case("case-v2-retrieval-04");
        var concepts = testCase.Request.Concepts;
        var contract = new RetrievalItemGenerationContract(
            RetrievalItemGenerationVersions.Current,
            [
                new GeneratedRetrievalItem(
                    "Connection",
                    [concepts[0].Id, concepts[1].Id],
                    Guid.NewGuid())
            ]);

        var outcome = RetrievalGenerationBenchmarkV2.Score(testCase, contract);

        Assert.False(outcome.Passed);
        Assert.Contains(
            RetrievalGenerationBenchmarkV2ResultCode.ApplicationContractFailure,
            outcome.ResultCodes);
    }

    [Fact]
    public void UnsupportedExerciseTypeIsAnApplicationContractFailure()
    {
        var testCase = Case("case-v2-retrieval-01");

        var outcome = Score(testCase, Item("MultipleChoice", "Binary encoding"));

        Assert.Contains(
            RetrievalGenerationBenchmarkV2ResultCode.ApplicationContractFailure,
            outcome.ResultCodes);
    }

    [Fact]
    public void MissingMeaningfulConceptCoverageFailsWithoutEnforcingAnItemQuota()
    {
        var testCase = Case("case-v2-retrieval-04");

        var outcome = Score(testCase, Item("Recall", "Checksum"));

        Assert.Contains(
            RetrievalGenerationBenchmarkV2ResultCode.MissingConceptCoverage,
            outcome.ResultCodes);
        Assert.DoesNotContain(
            RetrievalGenerationBenchmarkV2ResultCode.ApplicationContractFailure,
            outcome.ResultCodes);
    }

    private static RetrievalGenerationBenchmarkV2Case Case(string id) =>
        RetrievalGenerationBenchmarkV2.Cases.Single(testCase => testCase.Id == id);

    private static RetrievalGenerationBenchmarkV2Outcome Score(
        RetrievalGenerationBenchmarkV2Case testCase,
        params RetrievalGenerationBenchmarkV2Selection[] selections) =>
        RetrievalGenerationBenchmarkV2.Score(testCase, Contract(testCase, selections));

    private static RetrievalItemGenerationContract Contract(
        RetrievalGenerationBenchmarkV2Case testCase,
        params RetrievalGenerationBenchmarkV2Selection[] selections) =>
        new(
            RetrievalItemGenerationVersions.Current,
            selections.Select(selection =>
            {
                var conceptIds = selection.ConceptNames
                    .Select(name => testCase.Request.Concepts.Single(concept =>
                        string.Equals(concept.Name, name, StringComparison.OrdinalIgnoreCase)).Id)
                    .ToArray();
                Guid? relationshipId = selection.RelationshipFromName is null
                    ? null
                    : testCase.Request.Connections.Single(connection =>
                        string.Equals(
                            testCase.Request.Concepts.Single(concept =>
                                concept.Id == connection.FromConceptId).Name,
                            selection.RelationshipFromName,
                            StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(
                            testCase.Request.Concepts.Single(concept =>
                                concept.Id == connection.ToConceptId).Name,
                            selection.RelationshipToName,
                            StringComparison.OrdinalIgnoreCase) &&
                        connection.Type == selection.RelationshipType).Id;
                return new GeneratedRetrievalItem(selection.ExerciseType, conceptIds, relationshipId);
            }).ToArray());

    private static RetrievalGenerationBenchmarkV2Selection Item(string type, params string[] concepts) =>
        new(type, concepts);
}
