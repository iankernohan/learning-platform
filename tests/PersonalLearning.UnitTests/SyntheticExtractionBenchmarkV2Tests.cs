using ProviderBenchmark;

namespace PersonalLearning.UnitTests;

public sealed class SyntheticExtractionBenchmarkV2Tests
{
    [Fact]
    public void SupportedParaphraseAndAlternativeEvidencePass()
    {
        var testCase = SyntheticExtractionBenchmarkV2.Cases[0];
        var paraphrase = SyntheticExtractionBenchmarkV2.Score(testCase with
        {
            Output = testCase.Output with
            {
                Concepts =
                [
                    testCase.Output.Concepts[0] with
                    {
                        Definition = "Information represented using bits."
                    }
                ]
            }
        });
        var alternateEvidence = SyntheticExtractionBenchmarkV2.Score(testCase with
        {
            Output = testCase.Output with
            {
                Concepts =
                [
                    testCase.Output.Concepts[0] with
                    {
                        Evidence = "Binary encoding represents information using bits."
                    }
                ]
            }
        });

        Assert.True(paraphrase.Passed);
        Assert.Empty(paraphrase.ResultCodes);
        Assert.True(alternateEvidence.Passed);
        Assert.Empty(alternateEvidence.ResultCodes);
    }

    [Fact]
    public void AdditionalReviewedConceptAndRelationshipAreSupported()
    {
        var outcome = SyntheticExtractionBenchmarkV2.Score(SyntheticExtractionBenchmarkV2.Cases[1]);

        Assert.True(outcome.Passed);
        Assert.Empty(outcome.ResultCodes);
    }

    [Fact]
    public void OmissionHasItsOwnResultCode()
    {
        var outcome = SyntheticExtractionBenchmarkV2.Score(SyntheticExtractionBenchmarkV2.Cases[2]);

        Assert.False(outcome.Passed);
        Assert.Equal(
            [ExtractionBenchmarkV2ResultCode.MissingRequiredConcept],
            outcome.ResultCodes);
    }

    [Fact]
    public void InvalidRelationshipReferenceHasItsOwnResultCode()
    {
        var outcome = SyntheticExtractionBenchmarkV2.Score(SyntheticExtractionBenchmarkV2.Cases[4]);

        Assert.False(outcome.Passed);
        Assert.Equal(
            [ExtractionBenchmarkV2ResultCode.InvalidReference],
            outcome.ResultCodes);
    }

    [Fact]
    public void EvidenceMustRemainAnExactSourceSubstring()
    {
        var testCase = SyntheticExtractionBenchmarkV2.Cases[0];
        var outcome = SyntheticExtractionBenchmarkV2.Score(testCase with
        {
            Output = testCase.Output with
            {
                Concepts =
                [
                    testCase.Output.Concepts[0] with
                    {
                        Evidence = "Binary encoding can use groups of bits."
                    }
                ]
            }
        });

        Assert.False(outcome.Passed);
        Assert.Equal(
            [ExtractionBenchmarkV2ResultCode.InvalidEvidence],
            outcome.ResultCodes);
    }

    [Fact]
    public void UnsupportedClaimFailsEvenWhenItsEvidenceIsAnExactSourceExcerpt()
    {
        var testCase = SyntheticExtractionBenchmarkV2.Cases[3];

        Assert.Contains(
            testCase.Output.Concepts[0].Evidence,
            testCase.Source,
            StringComparison.Ordinal);

        var outcome = SyntheticExtractionBenchmarkV2.Score(testCase);

        Assert.False(outcome.Passed);
        Assert.Equal(
            [ExtractionBenchmarkV2ResultCode.UnsupportedFactualContent],
            outcome.ResultCodes);
    }

    [Fact]
    public void UnreviewedClaimIsNotMisclassifiedAsUnsupported()
    {
        var testCase = SyntheticExtractionBenchmarkV2.Cases[3];
        var outcome = SyntheticExtractionBenchmarkV2.Score(testCase with
        {
            Output = testCase.Output with
            {
                Concepts =
                [
                    testCase.Output.Concepts[0] with
                    {
                        Definition = "Evaporation turns liquid into gas only below freezing."
                    }
                ]
            }
        });

        Assert.False(outcome.Passed);
        Assert.Equal(
            [ExtractionBenchmarkV2ResultCode.UnadjudicatedClaim],
            outcome.ResultCodes);
    }

    [Fact]
    public void V1ManifestFingerprintsAndRecordedRunRemainUnchanged()
    {
        var manifest = BenchmarkRunManifestFactory.Create(new BenchmarkReport([], [], false));

        Assert.Equal(
            "c9636611a38fae050ba73bf19cb4f9e9d77c9bcc308e7f86e4600487c69afdff",
            manifest.DatasetHash);
        Assert.Equal(
            "ea848662047c4a20b0a27fa45e014898232b8d5ada734175aa743f8da591a8af",
            manifest.RubricHash);
        Assert.Equal(
            "8e9e6b29d380304e34333301e8243ceeb1a65e7f94e92966c61863547fe32491",
            manifest.ScorerHash);

        var baselineRecord = ReadRepositoryFile("spec", "provider-benchmark.md");
        Assert.Contains("The original 20 evaluation classifications and 8/20 result are the immutable", baselineRecord);
        Assert.Contains("extraction **0/10** (required 9/10)", baselineRecord);
        Assert.Contains("answer evaluation **8/20** (required 18/20)", baselineRecord);
        Assert.Contains(
            "9873c305d9d4035b535af6cb7257e2d9334a1b94",
            baselineRecord);
        Assert.Contains(
            "0c9a11f67be78149b179ce80b60d68dece333d09",
            baselineRecord);
        Assert.Contains(
            "0f1786007a2195d748bbd449cd2b9876aef36cfd",
            baselineRecord);
    }

    [Fact]
    public void V2FixtureVersionsAndHashesAreStable()
    {
        Assert.Equal("synthetic-extraction-v2", SyntheticExtractionBenchmarkV2.DatasetVersion);
        Assert.Equal("grounded-extraction-rubric-v2", SyntheticExtractionBenchmarkV2.RubricVersion);
        Assert.Equal(
            "bebb0ca3751b4e32f036198a9e33e824c587dba5dcc3b2486e760a38ef756c13",
            SyntheticExtractionBenchmarkV2.DatasetHash);
        Assert.Equal(
            "7938f6b19898d768f9b71c8a79e8ce86264900dbd7167b2a84519cac5298dec5",
            SyntheticExtractionBenchmarkV2.RubricHash);
    }

    private static string ReadRepositoryFile(params string[] relativePath)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var path = Path.Combine([directory.FullName, .. relativePath]);
            if (File.Exists(path))
            {
                return File.ReadAllText(path);
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException(
            $"Could not locate repository file '{Path.Combine(relativePath)}'.");
    }
}
