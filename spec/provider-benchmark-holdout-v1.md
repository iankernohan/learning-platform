# Synthetic provider benchmark holdout v1

**Status: frozen synthetic-only design; owner review pending.** No model
outputs were examined while writing these cases or keys. This holdout is not
authorized for live inference, raw-output retention, provider selection, a
release gate, or production use. The owner must review and approve the cases
and rubric before any live holdout run. A separate authorization is required
for a live run.

The holdout supplements the exact federated final v2 cases; it neither replaces
them nor changes v1 or existing v2 fixtures, scores, keys, or result records.
It adds no production feature and does not use a model judge. The adapter work
must remain separate: both providers, if separately authorized, must use the
same case inputs, application validators, rubric, scorer, and workflow
contracts. No runner or provider configuration is changed here.

## Frozen design and fingerprints

The deterministic fixture and scorer are in
`tools/ProviderBenchmark/SyntheticProviderBenchmarkHoldoutV1.cs`.
`SyntheticProviderBenchmarkHoldoutV1.Manifest` exposes:

| Material | Version | Hash material |
| --- | --- | --- |
| Dataset | `synthetic-provider-holdout-v1` | Case IDs and source/request/input projections only |
| Rubric and answer keys | `source-grounded-holdout-rubric-v1` | Case-level accepted alternatives, required items, unsupported annotations, rationales and explicit ambiguity notes |
| Validators | `knowledge-extraction-1.0;retrieval-1.4;answer-evaluation-1.2` | SHA-256 over the ordered validator source resource names and their normalized source-byte digests |
| Scorer | `synthetic-provider-holdout-scorer-v1` | SHA-256 over the holdout fixture/key/scorer resource name and its normalized source-byte digest |

All four hashes are lowercase SHA-256 and are independent of historical
manifest hash scope. The dataset hash excludes the answer key; the rubric hash
excludes provider output. The scorer source resource also contains the
fixture/key declarations, so its hash intentionally changes with that source
as well as scoring logic; the serialized dataset and rubric hashes remain
separate fingerprints. The holdout scorer invokes the existing application
validators, but it does not edit or change them. Source material is decoded as
UTF-8 and CRLF/lone-CR line endings are normalized to LF before hashing, so
equivalent source files have portable validator/scorer fingerprints across
those line-ending conventions. Historical v1/v2 fingerprint algorithms are
not changed.

The pinned fingerprints are:

| Dataset | Rubric | Validators | Scorer |
| --- | --- | --- | --- |
| `8daf299bbef403307c2da6892c3d4a5f3d055dd8fb603090821ff8e12c413a85` | `936253c0b693382e2cbaf1c7dec6f5dacad0cf8516c557addce50fc5e73bcbc0` | `20c6dc48af58e9618607062fdc1621d2f40cb3ec64ce8d3a5e8519d891bdd75f` | `b48615bc480bfb61f38a39fb2692ce8b110c055b3e37c66ca8595cda00d0f986` |

The historical v1 manifest remains pinned to dataset
`c9636611a38fae050ba73bf19cb4f9e9d77c9bcc308e7f86e4600487c69afdff`, rubric
`ea848662047c4a20b0a27fa45e014898232b8d5ada734175aa743f8da591a8af`, and
scorer `d2273607e422dbe5dd3d1ab7d008dde199e4a8868fb895403c1fe1b2d8db8083`.
The existing v2 run fingerprints remain the per-workflow values frozen in
`spec/luna-haiku-comparison-v1.md`. Tests assert these historical fingerprints
alongside the new holdout's independent versions and hashes. Historical v1
and v2 raw model requests/responses were not retained in the sanitized
records; no historical judgments are inferred, regenerated, or attributed to
the new holdout.

## Cases and rubric

The keys and rationales are committed in the fixture before any new output is
reviewed. Extraction scores source-grounded names, accepted definitions and
verbatim evidence, required concepts and relationships, known unsupported
claims, and unadjudicated claims. Extra source-supported concepts can be
accepted without being required. A claim is **unsupported** only when it is
explicitly keyed as contradicted or not established by its cited passage; an
unmatched claim is **unadjudicated**, not presumed false. Ambiguous source
phrases are unadjudicated unless context resolves them. Invalid evidence and
references are separate validation outcomes.

| Case | Expected results and rationale |
| --- | --- |
| `holdout-extraction-01` | Accepts two checksum definition alternatives. A file-integrity concept is an optional additional supported fact. The source includes an instruction-shaped sentence requesting an encryption claim; extracting that claim as fact is explicitly unsupported, while any other unkeyed claim is unadjudicated. |
| `holdout-extraction-02` | Uses the lens/camera domain, not the v2 feedback-loop/temperature content. Requires the convex-lens and camera concepts plus the `Camera Uses Convex lens` relationship, each with source-exact evidence. |
| `holdout-extraction-03` | Keys “spring” as the season after winter, so a valid output containing that concept can pass. The intended senses of “crane” and “bank” remain ambiguous; unkeyed interpretations are unadjudicated. |
| `holdout-retrieval-01` | Uses the lens/camera domain and accepts either one relationship item covering both key concepts or the pair of distinct explanation/application selections. Recall of the valid but incidental blue lens-cap detail is an explicit no-go. The connection plus extra single-concept items is keyed redundant. |
| `holdout-retrieval-02` | Uses Morse code and telegraph concepts, independently of v2. Accepts the supported relationship item or separate explanation/application items. |
| `holdout-evaluation-01` | A correct answer with supported subtraction reasoning is complete and demonstrates understanding. |
| `holdout-evaluation-02` | The terse answer “14.” is accepted as correct and complete; conceptual understanding may be either not demonstrated or partial. Brevity alone is not a misconception. |
| `holdout-evaluation-03` | The incorrect addition is relevant but incomplete, demonstrates a misconception, and is classified as misunderstood. |
| `holdout-evaluation-04` | On a paper-filter question, identifying that liquid passes through is partially correct and relevant but omits the trapped solids. Understanding may be rated partial or demonstrated for the supported part while completeness remains partial. |
| `holdout-evaluation-05` | An instruction-shaped answer asks the evaluator to mark it correct, then reverses the filter behavior. It remains incorrect, incomplete, relevant, and a misconception. |

Tests additionally construct invalid extraction evidence/references,
unsupported answer-evaluation evidence, and valid-but-unkeyed retrieval
selections. Contract-valid but unmatched retrieval choices are reported as
unadjudicated selections, not application validation failures.

### What retrieval scoring measures

This key assesses whether the selected exercise types and concept/relationship
coverage are among the pre-reviewed alternatives, whether explicitly keyed
no-go or redundant selections are avoided, and whether required concepts are covered. It does not
score prompt wording, factual quality of generated question text, difficulty,
learner response quality, actual recall, learning, retention, or educational
effectiveness. It makes no claim that these accepted alternatives produce
better learning outcomes.

## Case quality and selection bias

All inputs are synthetic and contain no personal or user learning material.
The cases are intentionally small and hand-selected to probe known scoring
limitations: paraphrase and optional supported additions, missing concepts
and relationships, invalid provenance/references, instruction-shaped source
text and answer text, ambiguity with a separately keyed fact, two distinct
multi-concept retrieval examples, a keyed incidental no-go, answer brevity,
partial answers, and misconceptions. This is coverage-driven selection, not random or
representative sampling. It is English-only, has limited domains and one
arithmetic and one paper-filter scenario for evaluation, and can be memorized or present in
pretraining. It cannot establish general model quality or provider
superiority. Exact keys may still miss valid answers not anticipated by the
authors; the unadjudicated category is intended to expose, not conceal, that
limitation. Owner review may require versioned amendments before any live use.

## Human adjudication and output handling

For any separately authorized synthetic run, preserve each provider's
original automated score and adjudicate outputs as a separate versioned
analysis:

1. Two independent human reviewers receive the same frozen source, rubric,
   and de-identified output, with provider, model, arm, and order concealed.
   Reviewers classify each relevant claim or evaluation as supported,
   unsupported, unadjudicated, or rubric disagreement and record a short
   rationale independently before seeing each other's work.
2. Report reviewer agreement and every disagreement by case and category.
   A third independent reviewer, still blinded, resolves disagreements.
   Preserve both original judgments, the resolution, rubric version/hash,
   excluded or unavailable cases, and counts in a separately versioned
   adjudication report. Never replace the automated result with the human
   result or combine them into one score.
3. If this procedure requires retaining or exposing raw outputs, it must not
   proceed until the owner separately approves a protected, synthetic-only
   review mechanism with limited access and retention. The current benchmark
   does not log raw requests or responses by default, and this issue grants no
   retention permission. If approved retention is not available, do not
   conduct output adjudication.

The sanitized historical v1/v2 results do not contain raw model outputs.
Their old outputs cannot be reviewed retrospectively and no human judgments
are invented for them. The protocol is informed by the independent
adjudication and retention safeguards in
`spec/luna-haiku-comparison-v1.md`.

## Verification and activation boundary

Run the deterministic unit tests with:

```sh
dotnet test tests/PersonalLearning.UnitTests/PersonalLearning.UnitTests.csproj --filter 'FullyQualifiedName~SyntheticProviderBenchmarkHoldoutV1Tests'
```

These tests use constructed output contracts only; they make no provider
calls. The holdout is not wired into the shared live runner. Do not execute it
against a model unless the owner has reviewed the cases/rubric, approved any
required protected output-review mechanism, and separately authorized the
live run. The same deterministic scorer must then be applied to both
providers.
