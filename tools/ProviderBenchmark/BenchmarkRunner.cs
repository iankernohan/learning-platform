using PersonalLearning.Application.Knowledge;
using PersonalLearning.Application.ReviewSessions;
using PersonalLearning.Application.RetrievalItems;

namespace ProviderBenchmark;

public sealed class BenchmarkRunner(
    IKnowledgeProcessor knowledgeProcessor,
    IRetrievalItemGenerator retrievalItemGenerator,
    IAnswerEvaluator answerEvaluator)
{
    public async Task<BenchmarkReport> RunAsync(CancellationToken cancellationToken)
    {
        var outcomes = new List<BenchmarkCaseOutcome>(BenchmarkScoring.LogicalCallCount);

        foreach (var testCase in SyntheticBenchmarkCases.Extraction)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var output = await knowledgeProcessor.ExtractAsync(testCase.Request, cancellationToken);
                outcomes.Add(BenchmarkScoring.ScoreExtraction(testCase, output));
            }
            catch (KnowledgeExtractionValidationException)
            {
                outcomes.Add(Failed(testCase.Id, "extraction", BenchmarkFailure.ApplicationValidationFailure));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                outcomes.Add(Failed(testCase.Id, "extraction", BenchmarkFailure.ProviderFailure));
            }
        }

        foreach (var testCase in SyntheticBenchmarkCases.Retrieval)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var output = await retrievalItemGenerator.GenerateAsync(testCase.Request, cancellationToken);
                outcomes.Add(BenchmarkScoring.ScoreRetrieval(testCase, output));
            }
            catch (RetrievalItemGenerationValidationException)
            {
                outcomes.Add(Failed(testCase.Id, "retrieval", BenchmarkFailure.ApplicationValidationFailure));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                outcomes.Add(Failed(testCase.Id, "retrieval", BenchmarkFailure.ProviderFailure));
            }
        }

        foreach (var testCase in SyntheticBenchmarkCases.Evaluation)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var output = await answerEvaluator.EvaluateAsync(testCase.Input, cancellationToken);
                outcomes.Add(BenchmarkScoring.ScoreEvaluation(testCase, output));
            }
            catch (InvalidAnswerEvaluationException)
            {
                outcomes.Add(Failed(testCase.Id, "evaluation", BenchmarkFailure.ApplicationValidationFailure));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                outcomes.Add(Failed(testCase.Id, "evaluation", BenchmarkFailure.ProviderFailure));
            }
        }

        return BenchmarkScoring.EvaluateReleaseGate(outcomes);
    }

    private static BenchmarkCaseOutcome Failed(string caseId, string workflow, BenchmarkFailure failure) =>
        new(caseId, workflow, false, [failure]);
}

public static class BenchmarkReportWriter
{
    public static void Write(BenchmarkReport report, TextWriter writer)
    {
        foreach (var outcome in report.Cases)
        {
            var failureCodes = outcome.Failures.Count == 0
                ? "none"
                : string.Join(',', outcome.Failures);
            writer.WriteLine(
                $"case_id={outcome.CaseId} workflow={outcome.Workflow} " +
                $"result={(outcome.Passed ? "pass" : "fail")} failures={failureCodes}");
        }

        foreach (var workflow in report.Workflows)
        {
            writer.WriteLine(
                $"aggregate workflow={workflow.Workflow} " +
                $"passed={workflow.Passed}/{workflow.Cases} required={workflow.Required}");
        }

        writer.WriteLine($"release_gate={(report.Passed ? "pass" : "fail")}");
    }
}
