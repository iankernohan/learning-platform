# Synthetic extraction benchmark v2

**Status:** Local adjudication fixtures with a separately selectable v2 runner
path. A separate live v2 screen was recorded; these fixtures do not authorize
further spending.

This version is separate from the immutable extraction v1 scorer, its fixed
answer key, manifest fingerprints, release thresholds, and recorded 2026-11-18
run in `provider-benchmark.md`. It does not change application validation or
join the v1 runner. No live v2 run is authorized by these fixtures.

## Dataset and rubric

The deterministic fake outputs and their synthetic source passages are in
`tools/ProviderBenchmark/SyntheticExtractionBenchmarkV2.cs`.

- Dataset version: `synthetic-extraction-v2`
- Dataset SHA-256: `bebb0ca3751b4e32f036198a9e33e824c587dba5dcc3b2486e760a38ef756c13`
- Rubric version: `grounded-extraction-rubric-v2`
- Rubric SHA-256: `7938f6b19898d768f9b71c8a79e8ce86264900dbd7167b2a84519cac5298dec5`

The rubric annotations are closed, documented alternatives, not a semantic
model. Concept names and definitions are compared after case and whitespace
normalization against the accepted variants. Evidence must still be an exact
substring of the source under the unchanged `KnowledgeExtractionValidator`;
accepted evidence alternatives are separately listed in the v2 annotations.

The v2 scorer uses these result codes:

| Result code | Assignment rule |
| --- | --- |
| `MissingRequiredConcept` | A required annotated concept has no matching supported extraction. |
| `MissingRequiredRelationship` | A required annotated relationship has no matching supported extraction. |
| `InvalidReference` | A relationship endpoint does not reference an extracted concept ID. |
| `InvalidEvidence` | The application validator rejects an evidence excerpt that is not an exact source substring. |
| `ContractValidationFailure` | A non-reference contract validation rule fails. |
| `UnsupportedFactualContent` | An extracted concept matches an explicitly adjudicated unsupported concept claim, even when its evidence text is an exact source substring. |
| `UnadjudicatedClaim` | A claim does not match an accepted or explicitly unsupported annotation; it fails pending human review but is not asserted to be unsupported. |

An unlisted extraction is never called unsupported merely because it is absent
from an expected tuple. It receives `UnadjudicatedClaim`, which is not a pass
and requires human adjudication. Source support is granted only for reviewed
concepts, definitions, evidence alternatives, and relationships. Unsupported
claims are zero-tolerance failures when they match an explicit adjudicated
unsupported annotation. This avoids inferring semantic support from exact
substring matching or an uncalibrated second-model judge.

## Fixture coverage

| Fixture | Reviewed distinction |
| --- | --- |
| `case-v2-extraction-01` | A paraphrased definition and either of two source-grounded evidence excerpts pass. |
| `case-v2-extraction-02` | A source-grounded additional concept and relationship pass although only the first concept is required. |
| `case-v2-extraction-03` | Omitting a required concept yields `MissingRequiredConcept`; another supported extraction does not mask it. |
| `case-v2-extraction-04` | “Evaporation changes liquid water into ice” fails as `UnsupportedFactualContent` although its cited excerpt is an exact source substring; the source only says liquid particles enter the gas phase. |
| `case-v2-extraction-05` | A relationship with an absent endpoint yields `InvalidReference`. |

The scorer unit tests call only the local scorer and application validator.
Runner integration tests use existing provider adapters with in-memory fake
HTTP responses; they make no network calls. The v2 fixtures are not included
in v1 hashes, reports, thresholds, or run records. Any future live v2 run
requires owner review of the criteria, independent verification of actual
billing and remaining spend headroom, and separate authorization for both the
paid synthetic run and credential use.
