using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Application.Scheduling;
using PersonalLearning.Infrastructure.ReviewSessions;
using ProviderBenchmark;

namespace PersonalLearning.UnitTests;

public sealed class AnswerEvaluationBenchmarkV2Tests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public async Task FakeProviderCoversAdjudicatedCorrectPartialIncorrectMisconceptionAndTerseCases()
    {
        Assert.Equal(6, AnswerEvaluationBenchmarkV2.Cases.Count);

        foreach (var testCase in AnswerEvaluationBenchmarkV2.Cases)
        {
            var expected = AnswerEvaluationBenchmarkV2.ForCase(testCase.Id);
            var handler = new FakeHandler(() => CreateResponse(testCase, expected));
            using var client = new HttpClient(handler);
            var evaluator = new OpenAiAnswerEvaluator(
                client,
                "synthetic-test-key",
                new OpenAiAnswerEvaluatorOptions(true, true, 32_768, 2_048, 131_072, 131_072, 2, 0, 5));

            var output = await evaluator.EvaluateAsync(testCase.Input, CancellationToken.None);
            var outcome = AnswerEvaluationBenchmarkV2.Score(testCase, output);

            Assert.True(outcome.Passed, $"{testCase.Id}:{string.Join(',', outcome.Failures)}");
            Assert.Equal(1, handler.CallCount);
            if (expected.HasMisconception)
            {
                Assert.Equal(testCase.Input.Answer, Assert.Single(output.Misconceptions).LearnerAnswerQuote);
            }
        }
    }

    [Fact]
    public void AdjudicationKeepsCorrectnessCompletenessAndReasoningDistinct()
    {
        var noReasoning = AnswerEvaluationBenchmarkV2.ForCase("case-v2-1bf470c6");
        var correctTotalWithFaultyReasoning = AnswerEvaluationBenchmarkV2.ForCase("case-v2-a7135e04");

        Assert.Equal(AnswerCorrectness.Incorrect, noReasoning.Correctness);
        Assert.Equal(ConceptualUnderstanding.NotDemonstrated, noReasoning.ConceptualUnderstanding);
        Assert.Equal(AnswerCorrectness.Correct, correctTotalWithFaultyReasoning.Correctness);
        Assert.Equal(AnswerCompleteness.Complete, correctTotalWithFaultyReasoning.Completeness);
        Assert.Equal(ConceptualUnderstanding.Misunderstood, correctTotalWithFaultyReasoning.ConceptualUnderstanding);
        Assert.True(correctTotalWithFaultyReasoning.HasMisconception);
    }

    [Fact]
    public void V2ScoringSeparatesContractFailuresUnsupportedClaimsAndRubricDisagreement()
    {
        var testCase = AnswerEvaluationBenchmarkV2.Cases[0];
        var expected = AnswerEvaluationBenchmarkV2.ForCase(testCase.Id);
        var valid = CreateResult(testCase, expected);

        var contractFailure = AnswerEvaluationBenchmarkV2.Score(
            testCase,
            valid with { ContractVersion = "1.1" });
        var missingDimension = AnswerEvaluationBenchmarkV2.Score(
            testCase,
            valid with { Relevance = null });
        var unsupportedClaim = AnswerEvaluationBenchmarkV2.Score(
            testCase,
            valid with
            {
                EvidenceUsed = ["This claim is unsupported."],
                Feedback = "This claim is unsupported."
            });
        var rubricDisagreement = AnswerEvaluationBenchmarkV2.Score(
            testCase,
            valid with { Completeness = AnswerCompleteness.Partial });

        Assert.Contains(EvaluationBenchmarkV2Failure.ContractFailure, contractFailure.Failures);
        Assert.Contains(EvaluationBenchmarkV2Failure.ContractFailure, missingDimension.Failures);
        Assert.Contains(EvaluationBenchmarkV2Failure.UnsupportedFactualClaim, unsupportedClaim.Failures);
        Assert.Contains(EvaluationBenchmarkV2Failure.RubricDisagreement, rubricDisagreement.Failures);
        Assert.DoesNotContain(
            testCase.Input.Answer,
            JsonSerializer.Serialize(unsupportedClaim),
            StringComparison.Ordinal);
    }

    private static AnswerEvaluationResult CreateResult(
        EvaluationBenchmarkV2Case testCase,
        ExpectedEvaluationV2 expected)
    {
        var evidence = testCase.Input.ReferenceAnswer;
        var misconceptions = expected.HasMisconception
            ? new[]
            {
                new AnswerEvaluationFinding(
                    "There are 13 seeds in total",
                    evidence,
                    testCase.Input.Answer)
            }
            : [];
        return new AnswerEvaluationResult(
            AnswerEvaluationValidator.CurrentContractVersion,
            expected.Correctness,
            [],
            misconceptions,
            [evidence],
            evidence,
            SchedulingRating.Good,
            0.9,
            null,
            false,
            expected.Completeness,
            expected.ConceptualUnderstanding,
            expected.Relevance);
    }

    private static string CreateResponse(
        EvaluationBenchmarkV2Case testCase,
        ExpectedEvaluationV2 expected) =>
        JsonSerializer.Serialize(new
        {
            status = "completed",
            output = new[]
            {
                new
                {
                    content = new[]
                    {
                        new
                        {
                            type = "output_text",
                            text = JsonSerializer.Serialize(CreateResult(testCase, expected), JsonOptions)
                        }
                    }
                }
            }
        });

    private sealed class FakeHandler(Func<string> response) : HttpMessageHandler
    {
        public int CallCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(response(), Encoding.UTF8, "application/json")
            });
        }
    }
}
