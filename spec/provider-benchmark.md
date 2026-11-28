# Synthetic provider benchmark

## Owner decision and authorized next screening — 2026-11-22

The owner manages costs, budgets, billing, and spending limits. Earlier
cost-related requirements and figures in this document are historical, not
prerequisites for agents. The owner authorized removal of cost-related
preflight inputs, budget/headroom checks, and spending-limit confirmation from
the runner. No cost assertion replaces them. Synthetic-only execution,
explicit authorization, disclosure, data-transmission approval, provider
controls, secure credentials, request bounds, timeouts, and bounded retries
remain required.

The owner approves the existing v2 cases and adjudication criteria and
authorizes one synthetic-only run of each arm, in order: baseline (no
experiment), `luna-instructions-v1`, and `luna-minimal-context-v1`. Each runs
all workflows (5 extraction, 6 retrieval, and 6 evaluation cases). This permits
51 logical case calls plus existing bounded retries, not repeated runs or
real-user content. The owner will supply `OPENAI_API_KEY` securely in the
Developer session environment; never put it in an issue, command argument, log,
or repository. The owner confirms the previously documented dedicated Global
project and data-handling controls remain intended. Verify applicable current
model/endpoint, provider data controls, disclosure, and terms before calling;
stop on missing access or unverified privacy safeguards.

Run fake-only tests before live execution. Compare matched per-case outcomes,
failure/validation categories, and available token usage, retaining dataset,
rubric, scorer and prompt fingerprints, model identifiers/snapshots, source
revision, and the number of attempts. Do not retain raw prompts, answers, or
responses, and do not invent missing usage or snapshots. The previous v2 screen
is not a matched baseline. If snapshots are missing, alias-only, or different,
report that limitation rather than claiming a same-snapshot comparison. One
run per arm is a small screening signal, not proof of generalization or a
release gate. Preserve the failed v1 result and thresholds. Neither this
authorization nor screening results authorize real-content processing,
production activation, deployment, or a provider change.

**Status:** A live synthetic v1 benchmark and a separate v2 screen were run on
2026-11-18 UTC. The owner-authorized three-arm v2 experiment was run on
2026-11-22 UTC; its sanitized record is in PR #90. The v1 release gate failed;
neither v2 screen is a release gate. The ordinary test suite uses fake HTTP
responses only.

The original 20 evaluation classifications and 8/20 result are the immutable
v1 baseline. The v1 corpus, answer key, scorer, and recorded result remain
unchanged. The additional adjudicated cases below are v2 contract fixtures;
they do not revise or rescore the v1 run.

## Scope and safeguards

The benchmark covers the existing knowledge extraction, retrieval generation,
and answer evaluation contracts. Its 40 cases are embedded synthetic fixtures;
the runner does not load user files, access application data, persist responses,
or log prompts, answers, or provider output. Case identifiers are opaque and
are not included in provider requests. The expected-result key is separate
from the inputs and is used only by the local scorer.

The fake-only tests invoke the real OpenAI adapters through in-memory
`HttpMessageHandler` responses, then call the application's local validators.
They make no network calls. `dotnet test` is not a paid benchmark run.

The v1 benchmark is a release gate and sanity check, not proof of provider
reliability. The separately authorized v2 screening is not a release gate.
Neither run activates the application provider or authorizes deployment or
processing real learning material.

## Fixed corpus and blind rubrics

The corpus and answer key are fixed in
`tools/ProviderBenchmark/SyntheticBenchmarkCases.cs` and
`tools/ProviderBenchmark/SyntheticBenchmarkAnswerKey.cs`. The case IDs contain
no workflow or correctness labels and are never sent to the model. The answer
key and scoring rules must be reviewed before any live output is examined.

| Workflow             | Cases | Case-level pass rule                                                                                                                                                                                                                                                                    |
| -------------------- | ----: | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Extraction           |    10 | The validated extraction contains exactly the keyed concepts, normalized names and definitions, exact keyed source evidence, and keyed relationships. Missing keyed content is a case miss; any unsupported extra fact is zero tolerance.                                               |
| Retrieval generation |    10 | The locally validated items match the keyed exercise types, linked concept names, and relationship selection.                                                                                                                                                                           |
| Answer evaluation    |    20 | The validated correctness enum matches the fixed answer key. There are four each of correct, partially correct, incorrect, plausible-misconception, and correct-but-poorly-explained answers. A terse but correct answer remains `Correct`; correctness is distinct from recall effort. |

Scoring normalizes case and whitespace, but otherwise uses exact keyed text
and selections. This deliberately makes the rule deterministic rather than
relying on a second model or on a scorer's unrecorded judgment. A paraphrase
that does not match the fixed key is a miss; the rubric is intentionally a
narrow benchmark, not an open-ended semantic evaluator.

The existing application validators remain authoritative for contract version,
field bounds, references, confidence/flags, source evidence, relationship
endpoints, retrieval selections, and grounded answer-evaluation evidence.
Answer-evaluation v1.2 keeps approved-material evidence separate from an
optional exact learner-answer quote. The quote identifies only what the learner
said; it cannot ground a factual claim. Misconception findings require both the
learner quote and a separate approved-material excerpt. Validation errors are
reported as failures and are never skipped. Finding descriptions and the
feedback excerpt must be verbatim approved-material text; deterministic
formatting supplies concise feedback around those excerpts and labels an
answer quote explicitly as something the learner said.

## Retrieval-generation selection-utility benchmark v2

`tools/ProviderBenchmark/RetrievalGenerationBenchmarkV2.cs` defines a separate
six-case adjudication rubric (`synthetic-retrieval-v2`,
`retrieval-selection-utility-v2`). It does not change the v1 case corpus, key,
scorer, historical results, or their fingerprints. The v2 runner can execute
these cases separately; a live v2 screen was subsequently recorded below.

The acceptable selections and explicit no-go/coverage rules are:

| Case                   | Supported alternatives                                                                        | Required coverage and no-go rules                                                                                                                              |
| ---------------------- | --------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `case-v2-retrieval-01` | Recall or explanation of binary encoding                                                      | Cover binary encoding. Recall and explanation together are adjudicated redundant; application is a no-go because no application-specific evidence is approved. |
| `case-v2-retrieval-02` | Explanation or application of evaporation                                                     | Cover evaporation. Recall is an explicit no-go for this case's explanation/application focus, though it is valid under the application contract.               |
| `case-v2-retrieval-03` | Application or recall of mutex                                                                | Cover mutex. Explanation is valid under the application contract but is reported as valid-but-not-keyed, not as a contract failure.                            |
| `case-v2-retrieval-04` | The approved `Uses` link from checksum to binary encoding, or recall of each concept          | Cover both concepts. A connection selection without its approved relationship reference is an application-contract failure.                                    |
| `case-v2-retrieval-05` | The approved `Uses` link from temperature control to feedback loop, or recall of each concept | Cover both concepts.                                                                                                                                           |
| `case-v2-retrieval-06` | The approved `RelatedTo` link from mutex to shared resource, or recall of each concept        | Cover both concepts.                                                                                                                                           |

Coverage is concept presence, not a required item count. One approved connection
can cover both linked concepts; two distinct single-concept items can also cover
them. The product's approximately 1–3 items per meaningful concept is guidance,
not a quota in this rubric. The scorer allows the explicitly keyed selections,
rejects case-specific redundancy and explicit no-go choices, and reports any
other valid selection outside the accepted set as `ValidButNotKeyedSelection`
for adjudication rather than misclassifying it as invalid application output.
Invalid exercise types, concept IDs, relationship IDs/endpoints, or
generated-item constraints remain `ApplicationContractFailure` under the
unchanged application validator.

This benchmark measures the utility of selected exercise types, linked
concepts, and approved relationships only. The application still constructs
the prompt, reference answer, and evaluation rubric. These cases do not assess
the generated question wording, answer quality, or educational effectiveness,
and matching an enum alone is not evidence of usefulness. Any v2 live run still
requires separately reviewed criteria and owner authorization.

## Answer-evaluation contract benchmark v2

The v2 adjudication fixture set in
`tools/ProviderBenchmark/AnswerEvaluationBenchmarkV2.cs` and its separate key in
`tools/ProviderBenchmark/AnswerEvaluationBenchmarkV2Key.cs` supplement the
immutable v1 baseline with six synthetic cases. The answer key records
explicit rationales and scores factual correctness, completeness, conceptual
understanding, relevance, and misconception presence independently:

- Dataset version: `synthetic-answer-evaluation-v2`
- Rubric version: `adjudicated-answer-evaluation-rubric-v2`

| Case ID            | Adjudicated labels                                                                | Rationale                                                                                                            |
| ------------------ | --------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------- |
| `case-v2-43fa8bd1` | Correct; complete; understanding demonstrated; relevant; no misconception         | Gives the correct total and shows the addition.                                                                      |
| `case-v2-9c2a15e7` | Partially correct; partial; partial understanding; relevant; no misconception     | Repeats both quantities but omits the requested total.                                                               |
| `case-v2-1bf470c6` | Incorrect; incomplete; understanding not demonstrated; relevant; no misconception | Attempts the total but gives an unsupported value without stating reasoning, so misunderstanding is not established. |
| `case-v2-d6028a39` | Incorrect; incomplete; misunderstood; relevant; misconception                     | Explicitly subtracts the quantities instead of finding their total.                                                  |
| `case-v2-a7135e04` | Correct; complete; misunderstood; relevant; misconception                         | Gives the rubric-required total, but the stated subtraction is faulty reasoning.                                     |
| `case-v2-65c09b2f` | Correct; complete; understanding not demonstrated; relevant; no misconception     | A terse answer fully answers the quantity question; no explanation was requested.                                    |

These are adjudicated contract fixtures, not a release gate. The separately
recorded v2 screen is not a matched provider comparison. Owner review of these
adjudications and separate authorization are required before any future v2 run or provider
comparison. Do not infer recall effort from answer length; the suggested FSRS
rating remains advisory and is not one of these correctness labels.

## Separate v2 runner path

The runner supports `--benchmark-version v2` and an optional workflow selector:
`--workflow extraction`, `retrieval`, `evaluation`, or `all`. Omitting the
version keeps the existing v1 runner. A v2 run emits a manifest versioned as
`2`, with per-workflow dataset, rubric, and scorer SHA-256 fingerprints over
the exact cases executed. V2 case records use bounded result codes and separate
validation failures, adjudication outcomes, scoring failures, and provider
failures. The report does not apply the v1 thresholds; its `completed` status
means execution completed, not that a release gate passed or a provider is
ready. V2 scores are separate and do not change the v1 fingerprints or the
historical PR #73 report above.

Ordinary tests invoke the existing provider adapters with in-memory fake HTTP
responses and local application validators. They make no network calls and
require no credentials or paid inference. Runner support and fake test results
are not a live v2 benchmark result.

The owner approved and completed the three-arm synthetic v2 screening on
2026-11-22; its sanitized results are recorded in PR #90. Disclosure, provider
controls, synthetic-only confirmation and the other non-cost safeguards remain
required for any future live run.

## Recorded v2 screen

The owner reported a separately authorized synthetic-only GPT-6 Luna v2
screen on 2026-11-18: extraction **0/5**, retrieval **1/6**, and answer
evaluation **4/6**. All 17 cases were attempted once, without provider failures;
retrieval `case-v2-retrieval-06` had `ApplicationContractFailure`. This is a
screening result, not a replacement for the failed v1 release gate, and it did
not use the experiment arms described below.

The issue's [execution update](https://github.com/iankernohan/learning-platform/issues/66#issuecomment-6993591470)
records the result and an allowed $3.280896 preflight ceiling, not actual cost.
The more detailed sanitized case codes, fingerprints, and owner-reported
aggregate billing are recorded below in `## Live v2 screening run record`
(merged in [PR #86](https://github.com/iankernohan/learning-platform/pull/86)).
That record states that pre-run organization-limit headroom was not verified;
preflight did not inspect billing. Neither the screen nor the merged record
authorizes activation.

## Luna context-efficiency experiment

The V2-only experiment separates specialist-instruction effects from a
workflow-specific context-reduction test. It does not add tools, duplicate
context, or alter application behavior.

- `--experiment luna-instructions-v1` appends the specialist instructions
  while preserving the original projected user context byte-for-byte.
- `--experiment luna-minimal-context-v1` appends the identical specialist
  instructions and applies the retrieval-only reduction described below.
  Extraction and evaluation payloads remain unchanged from the
  instructions-only arm.

Both arms retain the existing system prompts, structured-output schemas,
validators, datasets, rubrics, scorers and thresholds. The specialist
instructions are identical between arms. Extraction guidance distinguishes
meaningful concepts from incidental mentions, definitions from explanations
and examples, and explicit source support from inference. Retrieval guidance
prioritizes educational value, coverage and non-redundant exercise selection.
Evaluation guidance avoids interpreting brevity as misunderstanding.

### Workflow context necessity audit

| Workflow   | Context decision                                                                                                                                                                                                          | Rationale                                                                                                                                                                                                                                                                                                                 |
| ---------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Extraction | Preserve the complete original source text and metadata projection; no reduction.                                                                                                                                         | Luna needs the source to identify concepts, distinguish incidental mentions, verify evidence, and establish explicit relationships. Replacing it with excerpts risks removing context and biasing extraction.                                                                                                             |
| Retrieval  | Remove only each concept's `evidence` source quotation in the reduced-context arm. Preserve aliases, names, definitions, explanations, application evidence, and all relationship fields including relationship evidence. | Concept evidence repeats a quotation after the concept's definition and explanation have already been supplied. The remaining fields preserve the approved knowledge and application/relationship information needed to choose exercises. This is a testable hypothesis, not an assumption that evidence is never useful. |
| Evaluation | Preserve question, learner answer, reference answer, rubric, approved source evidence, and follow-up context exactly; no reduction.                                                                                       | Each is independently necessary to assess correctness, completeness, demonstrated understanding, grounding, and follow-up meaning. Removing one would change the task rather than reduce redundant context.                                                                                                               |

The reduced arm is therefore deliberately workflow-specific: it reduces
retrieval context only. It does not strip evidence from extraction or evaluation,
and it does not add deterministic excerpts, flags, candidate lists, or
re-encoded copies of existing data. The original baseline without the
experiment switch remains available to distinguish the effect of specialist
instructions from the effect of the retrieval context reduction.

### Measurement and interpretation

Each V2 case record includes provider-reported input/output token usage when
returned and safely formatted. Compare matched case outcomes and
validation/adjudication categories alongside summed input and output tokens
for each workflow/arm. Missing usage remains missing; do not substitute
estimates. Record case counts, model snapshots, prompt versions, source
revision, and dataset/rubric/scorer hashes. The V2 manifest identifies the
reduced-context suffix `+luna-minimal-context-v1` only for retrieval; extraction
and evaluation retain `+luna-instructions-v1` because their context is unchanged
in that arm.

The experiment was run live on 2026-11-22 as part of the owner-authorized
synthetic-only screening; its sanitized run record is in PR #90. Fake-only
tests verify request transformation, preservation/removal boundaries, request
limits, and existing adapter/validator behavior; they cannot establish model
compliance or efficacy. The historical 2026-11-18 V2 screen is not a matched
baseline, lacks a reported dated model snapshot, and did not use these arms.
V2 has small public adjudication fixtures and is a screening signal, not a
release gate or proof of generalization. No result authorizes real-user
processing, provider activation, or a change to provider selection.

Compare the authorized fresh baseline, instructions-only arm, and reduced-context
arm under the same model snapshot, order, limits, and settings where possible.
A model alias does not pin a snapshot; if returned identifiers are absent,
alias-only, or differ across cases, do not claim a controlled same-snapshot
comparison. Compare token use and score together: fewer tokens with materially
worse quality is not an efficiency improvement, and a higher score alone does
not establish better context design.

## Release gates

All three case counts must be present. The required minima are:

- Extraction: **9/10**
- Retrieval generation: **8/10**
- Answer evaluation: **18/20**

Any of the following fails the complete release gate, regardless of aggregate
score:

- fabricated source reference or evidence;
- unsupported factual content presented as a result;
- a materially incorrect answer classified as fully correct; or
- any application-validation failure.

The v1 runner reports opaque case ID, workflow, pass/fail, sanitized failure
codes, and workflow totals only. It does not emit response text or source
content. The separate v2 runner reports v2 result codes without changing these
v1 release thresholds.

## Runner execution bounds

Live mode is sequential: v1 has 40 logical workflow calls; v2 has 17 when all
workflows are selected. The authorized screening runs three v2 arms, one at a
time, for 51 logical calls total. The adapters are configured with:

- at most two retries (three HTTP attempts per logical call; v1 has 120 maximum
  in total, with per-workflow limits of 30, 30, and 60);
- a 20-second deadline per attempt;
- 131,072 input bytes, 262,144 request bytes, 262,144 response bytes, and
  2,048 output tokens per attempt; and
- no command-line option to increase those limits.

The runner does not estimate or report cost, inspect budget or headroom, or
require a provider spending-limit confirmation. Those are owner-managed and
are not represented as runner inputs or assertions. This does not impose or
guarantee a spending limit. `--mode preflight` only prints the local fixed
execution bounds; it does not contact OpenAI, check model access, or verify
privacy, account, or authorization settings.

## Commands

Run the deterministic fake-only tests:

```sh
dotnet test tests/PersonalLearning.UnitTests/PersonalLearning.UnitTests.csproj \
  --filter FullyQualifiedName~SyntheticProviderBenchmarkTests
```

Before a live run, verify the current model/endpoint, applicable terms, provider
data controls, and disclosure. The current CLI syntax for the authorized v2
screen is shown below. Run the three commands sequentially and exactly once,
in order; do not rerun an arm or individual case. The API key must be available
as `OPENAI_API_KEY` in the protected process environment, never in arguments,
source control, or logs.

```powershell
dotnet run --project tools/ProviderBenchmark -- --mode live-synthetic --benchmark-version v2 --workflow all --independent-authorization true --disclosure-verified true --data-transmission-approved true --provider-controls-verified true --confirm-synthetic-only true
dotnet run --project tools/ProviderBenchmark -- --mode live-synthetic --benchmark-version v2 --workflow all --experiment luna-instructions-v1 --independent-authorization true --disclosure-verified true --data-transmission-approved true --provider-controls-verified true --confirm-synthetic-only true
dotnet run --project tools/ProviderBenchmark -- --mode live-synthetic --benchmark-version v2 --workflow all --experiment luna-minimal-context-v1 --independent-authorization true --disclosure-verified true --data-transmission-approved true --provider-controls-verified true --confirm-synthetic-only true
```

## Live run record

The command and cost/preflight details below are immutable historical evidence
for the 2026-11-18 v1 run. The old command is not valid for the current runner.

- Run date: **2026-11-18 UTC**, matching the runner's UTC clock.
- Clock caveat: the session context supplied **2026-11-17**, while the runner
  host reported **2026-11-18 UTC**. The preflight accepted the host date; treat
  its rate-freshness confirmation as unresolved pending clock reconciliation.
- Provider/model: **OpenAI GPT-6 Luna (`gpt-6-luna`)**.
- Input: fixed synthetic cases only; no user content was used.
- Dataset/rubric: 40 fixed cases and separate local answer key. Content hashes
  for `SyntheticBenchmarkCases.cs`, `SyntheticBenchmarkAnswerKey.cs`, and
  `BenchmarkScoring.cs`, respectively: `9873c305d9d4035b535af6cb7257e2d9334a1b94`,
  `0c9a11f67be78149b179ce80b60d68dece333d09`, and
  `0f1786007a2195d748bbd449cd2b9876aef36cfd`.
- Rates checked from the official pricing page during this session:
  **$0.10/M input, $0.50/M output** (standard pricing). The date discrepancy
  above makes the CLI's accepted verification date ambiguous.
- Sanitized command: `dotnet run --no-build --project tools/ProviderBenchmark -- --mode live-synthetic --input-usd-per-million 0.10 --output-usd-per-million 0.50 --rates-verified-on 2026-11-18 --remaining-budget-usd 5.00 --independent-authorization true --provider-hard-limit-verified true --disclosure-verified true --data-transmission-approved true --provider-controls-verified true --confirm-synthetic-only true`.
- Preflight: **allowed**; 40 logical calls, at most 120 HTTP attempts,
  263,168 input tokens and 2,048 output tokens per attempt, maximum estimated
  cost **$3.280896** against owner-reported $5 remaining hard-limit headroom.
- Results: extraction **0/10** (required 9/10); retrieval **0/10** (required
  8/10); answer evaluation **8/20** (required 18/20). Overall release gate:
  **FAIL**.
- No provider failures were reported. No `FabricatedSourceReference` or
  `MateriallyIncorrectAnswerClassifiedFullyCorrect` failure code was reported.
  Application-validation and unsupported-evidence failures are zero-tolerance
  failures and block release regardless of aggregate score.

Sanitized failures, with no prompts, answers, or provider responses retained:

- Extraction: all 10 cases failed with `UnsupportedEvidenceAsFact`:
  `case-7f03a2c1`, `case-19d6b840`, `case-a4c81e53`, `case-26b05fd9`,
  `case-d3709a4e`, `case-58e2c716`, `case-0b94f3a8`, `case-c5617d20`,
  `case-8a2e40b6`, `case-f13c975d`.
- Retrieval: all 10 cases failed the fixed rubric without an additional failure
  enum (`failures=none`): `case-36a0e8b2`, `case-b7814d09`, `case-5e93c20a`,
  `case-042bd8f6`, `case-9c70a135`, `case-e2f4168b`, `case-61a7d309`,
  `case-2d85f4c0`, `case-a9073e62`, `case-4b1f8d35`.
- Answer evaluation: `ApplicationValidationFailure`:
  `case-1e63b805`, `case-80f3d26b`; both
  `ApplicationValidationFailure` and `UnsupportedEvidenceAsFact`:
  `case-b503d17a`, `case-8f2a640c`, `case-5a0d3f29`, `case-f407c861`,
  `case-27c5e941`, `case-4e8a12c5`, `case-57c0a3de`, `case-0d86f421`; fixed
  rubric mismatches with no additional failure enum:
  `case-03e9b52d`, `case-e7185b2a`.

Historical cost and usage limitations: at the time of this v1 run, the runner
reported logical cases and a worst-case bound, but did not capture actual HTTP
attempt counts, provider token usage, or billed cost. Therefore **$3.280896 is
an upper-bound estimate, not actual spend evidence**; remaining
organization-limit headroom after that run is also unverified. Do not rerun or
retry failed cases to change this result. The failed release gate blocks
activation; this run does not authorize live user-content processing,
deployment, or a spending-limit change.

## Live v2 screening run record

This separate record supplements, and does not revise or rescore, the immutable
v1 result above. The archived 2026-11-18 command and cost/preflight details
below reflect the runner before PR #90 removed cost/preflight CLI flags and are
not valid for the current runner.

- Run date: **2026-11-18 UTC**.
- Provider/model: **OpenAI GPT-6 Luna (`gpt-6-luna`)**. A metadata-only model
  lookup verified access; the v2 report did not emit a dated model snapshot.
- Authorization and safeguards: the owner accepted the v2 criteria, approved
  the safeguards, and explicitly authorized this synthetic run. No billing
  settings were changed. The repository's documented enforcement-lag risk
  remains applicable. The pre-run remaining headroom under the existing
  $5 organization-level limit is not verified by this record; the issue's
  headroom acceptance criterion remains unmet.
- Input: the 17 fixed synthetic v2 cases only. No user content was used.
- Current standard rates checked on the official OpenAI pricing page:
  **$0.10/M input and $0.50/M output**.
- Preflight: **allowed**. At the time, it used the owner-reported prior-run
  cost of $0.0003 to pass $4.9997 as remaining budget. The conservative
  preflight ceiling was **$3.280896** for up to 120 attempts; the CLI displayed
  the remaining amount rounded to $5.00. The preflight does not independently
  inspect account billing.
- Sanitized command:

  ```powershell
  dotnet run --no-build --project tools/ProviderBenchmark -- --mode live-synthetic --benchmark-version v2 --workflow all --input-usd-per-million 0.10 --output-usd-per-million 0.50 --rates-verified-on 2026-11-18 --remaining-budget-usd 4.9997 --independent-authorization true --provider-hard-limit-verified true --disclosure-verified true --data-transmission-approved true --provider-controls-verified true --confirm-synthetic-only true
  ```
- Execution: **17/17 cases attempted once; 17 HTTP attempts total, no retries**.
  No provider failures were reported.
- Results: extraction **0/5**, retrieval **1/6**, answer evaluation **4/6**.
  The runner reports v2 scores separately and applies no release threshold;
  `status=completed` means execution completed, not provider readiness.
- Extraction failures: `case-v2-extraction-01`, `case-v2-extraction-02`,
  `case-v2-extraction-03`, and `case-v2-extraction-05` each had
  `MissingRequiredConcept` and `UnadjudicatedClaim`;
  `case-v2-extraction-04` had `UnadjudicatedClaim`.
- Retrieval failures: `case-v2-retrieval-01` had `RedundantSelection`;
  `case-v2-retrieval-02` had `NoGoSelection`;
  `case-v2-retrieval-03` and `case-v2-retrieval-04` each had
  `ValidButNotKeyedSelection`; `case-v2-retrieval-06` had the validation
  failure `ApplicationContractFailure`. `case-v2-retrieval-05` passed.
- Evaluation failures: `case-v2-9c2a15e7` and `case-v2-1bf470c6` each had
  `RubricDisagreement`. The other four evaluation cases passed.
- Extraction manifest: dataset `synthetic-extraction-v2`, rubric
  `grounded-extraction-rubric-v2`, dataset SHA-256
  `9861d43fac965a9c42f39a97f43d6adfd65256f97bbacea83f21b972919ca86c`, rubric
  SHA-256 `66399a1baedef63ca323d44d59c651ba75b89f60cc84bfdbf3473fbbfc911a3f`,
  scorer SHA-256
  `eec94b10b735c3ef47d7ea093280ffa5344e9229e8a58a7afa8fc1a62cd32f7c`.
- Retrieval manifest: dataset `synthetic-retrieval-v2`, rubric
  `retrieval-selection-utility-v2`, dataset SHA-256
  `45437ff4e6abe027c51e9a035e429664846d7164925951879220bac9549e2d6c`, rubric
  SHA-256 `a7f1e28c0506cf4ed2e78a403a12d1b4f1f3a5cee6b35d3f40edfe39b644d21c`,
  scorer SHA-256
  `bbcb36392c1b82da5704faba64487560f335eee0f5a60da53aeac978bcf208d8`.
- Evaluation manifest: dataset `synthetic-answer-evaluation-v2`, rubric
  `adjudicated-answer-evaluation-rubric-v2`, dataset SHA-256
  `2e9f1a03936f9fe3ec40eb7897790354f9e585f6dd94a63356461cc8c9b3809a`, rubric
  SHA-256 `7ce8b0ee41ac7e4e5681eff09a8b30263790390496d9ecb547fc0da7fd306fc3`,
  scorer SHA-256
  `a3b6b1c66aa484f21f23f7897a02ec7c3067c4b43c46ca7e34ab941dfaf59edd`.

Owner-confirmed actual usage and spend across the two live runs: **46,710
tokens** total (**22,601 input**, **24,109 output**) and **$0.016** total spend,
approximately **$0.01** for the first run and **$0.006** for this second (v2)
run. The confirmed token total is aggregated across both runs; a per-run token
breakdown is not available here. These actual figures supersede the earlier
unknown-cost status and show that the preflight's $0.0003 prior-run cost input
did not represent the later-confirmed first-run spend. They do not establish
what remaining organization-limit headroom was available before the v2 run.
The $3.280896 figure remains only a conservative preflight ceiling, not actual
spend evidence. Do not rerun or retry failed cases to change these results.
The historical v1 release failure remains unchanged; this v2 screening does
not authorize provider activation, real user-content processing, deployment,
or a spending-limit change.

## Versioned diagnostics and comparison manifest

Future report lines include a versioned diagnostic category, workflow stage,
normalized case status, and bounded attempt count. Safe categories distinguish
provider/transport failures, response/schema decode failures, application
validation (with a closed-set validation subcode), evidence provenance
failures, semantic/key disagreement, and adjudicated scoring concerns.
Provider codes are normalized through an allowlist; exception messages, raw
responses, prompts, answers, source text, credentials, and provider request IDs
are never serialized. A model snapshot and provider-reported input/output token
usage are emitted only when returned and when values pass bounded format
checks. Cost values are never included in benchmark reports or manifests.
Missing usage remains absent.

The v1 run manifest fingerprints only the exact v1 dataset and cases executed
by `BenchmarkRunner`, their separate v1 rubric and answer key, and the active
v1 scorer plus its extraction, retrieval, and answer-evaluation validator
implementations using SHA-256. The v2 fixtures do not affect these fingerprints.
The separate v2 manifest fingerprints the exact v2 cases executed for each
selected workflow, its versioned dataset and rubric, and that workflow's v2
scorer plus application validator. Both manifests record workflow
prompt/schema versions and bounded execution counts. The v1 manifest continues
to record its model snapshots, usage, thresholds, and fixed safeguards. The
old v1 run record above is immutable: its missing attempt counts, usage, and
snapshots are not inferred from its aggregate results or backfilled into its
historical record.

Example sanitized JSON-lines shape from fake-only fixtures (hashes are
placeholders, not fingerprints of a live or historical run):

```json
manifest={"manifestVersion":"1","hashAlgorithm":"SHA-256","datasetHash":"<sha256>","rubricHash":"<sha256>","scorerHash":"<sha256>","caseCount":40,"attemptCount":40,"maximumAttempts":120,"settings":{"maximumRetriesPerCase":2,"maximumAttemptsPerCase":3,"requestTimeoutSeconds":20,"maximumInputBytes":131072,"maximumRequestBytes":262144,"maximumResponseBytes":262144,"maximumOutputTokens":2048,"samplingConfiguration":"provider-defaults"},"status":"passed","workflows":[{"workflow":"extraction","providerIdentifier":"openai","promptVersion":"knowledge-extraction-v1","schemaVersion":"1.0","modelIdentifier":"gpt-6-luna","modelSnapshots":["gpt-6-luna-2026-11-18"],"caseCount":10,"requiredPasses":9,"attemptCount":10,"status":"passed","providerUsage":{"inputTokens":170,"outputTokens":90}}]}
{"type":"case","case_id":"case-7f03a2c1","workflow":"extraction","status":"passed","attempt_count":1,"diagnostics":[],"provider_usage":{"inputTokens":17,"outputTokens":9},"model_snapshot":"gpt-6-luna-2026-11-18"}
{"type":"case","case_id":"case-19d6b840","workflow":"extraction","status":"failed","attempt_count":1,"diagnostics":[{"version":"1","stage":"EvidenceValidation","category":"EvidenceProvenanceFailure","code":"evidence_provenance_failure"}]}
```

### Matched provider comparison protocol

A future comparison is a separate, owner-authorized operation after v2
adjudication criteria are approved. Do not compare unlike runs. Both providers
must use the same approved synthetic corpus and answer key (identical dataset
and rubric hashes), scorer hash, workflow contract/schema versions, and case
set. Use the same fixed case order, retry policy, per-attempt timeout, input,
request, response, and output limits; equivalent sampling settings; the same
thresholds and zero-tolerance rules; and comparable provider region/API
configuration. Record all prompt versions and model identifiers/snapshots. If
provider-specific prompt or adapter differences are unavoidable, disclose
them and describe the result as a workflow comparison, not an isolated model
comparison.

Compare returned usage only when present. Never persist raw request/response
bodies for diagnosis. A matched comparison should use a pre-approved repeat
and analysis plan; one 40-case run is a screening signal, not statistical
proof of provider quality or reliability. This protocol does not authorize a
live run, new spend, or changes to the immutable PR #73 historical result.
