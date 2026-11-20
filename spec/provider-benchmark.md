# Synthetic provider benchmark

**Status:** A live synthetic v1 benchmark and a separate v2 screen were run on
2026-11-18 UTC. The v1 release gate failed; v2 is not a release gate. The
ordinary test suite uses fake HTTP responses only.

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

The benchmark is a release gate and sanity check, not proof of provider
reliability. It does not activate the application provider or authorize
credentials, deployment, or processing real learning material.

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

| Case | Supported alternatives | Required coverage and no-go rules |
| --- | --- | --- |
| `case-v2-retrieval-01` | Recall or explanation of binary encoding | Cover binary encoding. Recall and explanation together are adjudicated redundant; application is a no-go because no application-specific evidence is approved. |
| `case-v2-retrieval-02` | Explanation or application of evaporation | Cover evaporation. Recall is an explicit no-go for this case's explanation/application focus, though it is valid under the application contract. |
| `case-v2-retrieval-03` | Application or recall of mutex | Cover mutex. Explanation is valid under the application contract but is reported as valid-but-not-keyed, not as a contract failure. |
| `case-v2-retrieval-04` | The approved `Uses` link from checksum to binary encoding, or recall of each concept | Cover both concepts. A connection selection without its approved relationship reference is an application-contract failure. |
| `case-v2-retrieval-05` | The approved `Uses` link from temperature control to feedback loop, or recall of each concept | Cover both concepts. |
| `case-v2-retrieval-06` | The approved `RelatedTo` link from mutex to shared resource, or recall of each concept | Cover both concepts. |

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

| Case ID | Adjudicated labels | Rationale |
| --- | --- | --- |
| `case-v2-43fa8bd1` | Correct; complete; understanding demonstrated; relevant; no misconception | Gives the correct total and shows the addition. |
| `case-v2-9c2a15e7` | Partially correct; partial; partial understanding; relevant; no misconception | Repeats both quantities but omits the requested total. |
| `case-v2-1bf470c6` | Incorrect; incomplete; understanding not demonstrated; relevant; no misconception | Attempts the total but gives an unsupported value without stating reasoning, so misunderstanding is not established. |
| `case-v2-d6028a39` | Incorrect; incomplete; misunderstood; relevant; misconception | Explicitly subtracts the quantities instead of finding their total. |
| `case-v2-a7135e04` | Correct; complete; misunderstood; relevant; misconception | Gives the rubric-required total, but the stated subtraction is faulty reasoning. |
| `case-v2-65c09b2f` | Correct; complete; understanding not demonstrated; relevant; no misconception | A terse answer fully answers the quantity question; no explanation was requested. |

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

Before any live v2 run, the owner must review and approve the v2 cases and
criteria, independently verify current provider billing and remaining spend
headroom, and separately authorize the paid synthetic run and use of
credentials. All existing live safeguards, including current-rate preflight,
verified provider-side hard limit, disclosure, provider controls, and
synthetic-only confirmation, still apply. The experiment described below has
not been run live.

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
aggregate billing are in the proposed record in
[PR #86](https://github.com/iankernohan/learning-platform/pull/86), which is
still open. Its record states that pre-run organization-limit headroom was not
verified; preflight did not inspect billing. Do not treat either the screen or
the proposed record as authorization for further spending or activation.
Verify current actual billing and headroom before any future paid request.

## Luna context-and-tools experiment

The V2-only experiment has two explicit arms:

- `--experiment luna-instructions-v1` adds specialist instructions only;
  the original user-context content remains unchanged.
- `--experiment luna-context-tools-v1` adds exactly the same specialist
  instructions plus the deterministic aids below.

Both arms use the same specialist instructions per workflow and retain the
existing system prompts, structured-output schemas, validators, datasets,
rubrics and scorers. Extraction guidance distinguishes meaningful concepts
from incidental mentions, definitions from explanations and examples, and
explicitly supported facts and relationships from inferences. Retrieval
guidance prioritizes educational value, useful coverage and justified exercise
diversity while avoiding redundant practice. Evaluation adds only a focused
reminder not to infer misunderstanding from brevity; its existing detailed
system prompt remains authoritative for the evaluation distinctions and
grounding rules.

### Context inventory

The original projected user context is unchanged in both experiment arms.
Fields deliberately omitted by the existing adapters remain omitted.

| Workflow | Existing user context and purpose | Aid and information overlap |
| --- | --- | --- |
| Extraction | `untrusted_source_text` is the complete source needed to interpret concepts and relationships and verify exact evidence. Source ID and optional subject/topic metadata are not sent. | The combined arm adds bounded exact substrings from that same source. They add no facts and duplicate text, but may make evidence easier to locate. |
| Retrieval | `concepts` provide aliases, names, definitions, explanations, source evidence and optional application evidence; `relationships` provide aliases, endpoint aliases, type and source evidence. These approved projections let Luna choose without exposing database IDs or the full source. | Availability flags and eligible relationship endpoints are derived from fields already supplied. They add no knowledge; they restate structural eligibility for convenience. |
| Evaluation | The projected context contains the question, reference answer, rubric, approved source evidence, current answer, and `follow_up_context` (null unless evaluating a follow-up; then its question and the previous answer). The current answer is the follow-up answer when present. | The combined arm adds up to 100 exact excerpts total, separated by source evidence, reference answer and rubric. These duplicate the corresponding inputs and add no evidence; the separate fields preserve provenance. No excerpts are drawn from the learner answer or question. |

In the combined arm, before each single provider request, local deterministic
functions add one `deterministic_aids` field alongside the unchanged projected
user-context fields:

- Extraction: up to 100 exact source substrings, split at sentence/newline
  boundaries or 1,000 characters; the complete original source remains present.
- Retrieval: concept aliases with application-evidence availability, plus
  relationship aliases whose distinct endpoints exist in the supplied concept
  projection. The original approved concepts and relationships remain present.
- Evaluation: up to 100 exact excerpts total from approved source evidence,
  reference answer and rubric, kept in separate provenance-labelled fields and
  never drawn from the learner answer or question.

These are precomputed aids, not interactive model-callable tools, an answer
key, semantic judgments, or guarantees that a selection is valid. Evidence
matching does not prove a claim is supported. Existing alias decoding,
application validators and V2 scorers still reject invalid output; no output
is repaired or accepted by the aids. The normal V1 and V2 paths, all datasets,
rubrics, scorers, thresholds and historical results are unchanged. The enriched
request is checked again against the existing 262,144-byte request ceiling;
there are no extra provider calls, retries, dependencies, storage or runtime
provider configuration changes. Requests can become larger, increasing actual
token use within the existing worst-case preflight bound. Oversize requests
fail rather than being truncated or sent. The V2 manifest appends
`+luna-instructions-v1` or `+luna-context-tools-v1` to each affected prompt
version to distinguish arms; retain the exact
source revision along with the sanitized report for attribution. V2 case
records now also include provider-reported model snapshots and bounded usage
when available and safely formatted; missing metadata stays absent.

Fake-only tests exercise the local aids and all three existing adapters with
in-memory HTTP responses. The experiment has **not** been run live. The
recorded V1 result is not a V2 baseline, and the historical V2 screen lacks a
reported dated model snapshot and is not by itself a controlled matched run.
The V2 cases are small, public
adjudication fixtures, so even a positive comparison is only a screening
signal and may not generalize. V2 does not apply the V1 release gate. No result
from this experiment authorizes real-user processing or changes provider
selection.

For a controlled comparison, first obtain explicit owner approval of the V2
cases, a prospective paired analysis/repeat plan, the proposed synthetic runs and
credential use. Independently verify current rates, clock, billing and
remaining hard-limit headroom, provider controls and disclosure before each
run; stop if the planned runs cannot fit the approved budget. At the historical rates
below, two existing 120-attempt preflight ceilings total **$6.561792**, more
than the recorded $5 limit; current rates and actual remaining headroom must
be verified, and the limit must not be increased without owner approval.
To isolate instruction changes, compare a fresh baseline without the switch
with `--experiment luna-instructions-v1`. To separately evaluate the aids,
compare that instructions-only arm with `--experiment luna-context-tools-v1`;
the specialist instructions are identical in both. Each arm uses the V2 `all`
path. Three worst-case preflight ceilings at the historical rates total
**$9.842688**, exceeding the recorded $5 limit. Do not infer sufficient
headroom or authorization from an earlier screen. Use the same model snapshot,
order, limits and settings. The existing documented live command and all its
confirmations apply to **each** run. Compare matched case outcomes and
validation/adjudication categories, verify identical dataset/rubric/scorer
hashes, and record prompt versions, revision and actual billing separately.
The model alias cannot pin a snapshot; if returned identifiers are absent,
only the alias, or different across cases, do not claim a controlled
same-snapshot comparison. Comparisons are screening signals, not proof of
causation or generalization; ordinary fake tests do not establish model
compliance or efficacy.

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

## Execution and cost bounds

Live mode is sequential and fixed at 40 logical workflow calls. The existing
adapters are configured with:

- at most two retries (three HTTP attempts per logical call; 120 maximum in
  total, with per-workflow limits of 30, 30, and 60);
- a 20-second deadline per attempt;
- 131,072 input bytes, 262,144 request bytes, 262,144 response bytes, and
  2,048 output tokens per attempt; and
- no command-line option to increase those limits.

Cost preflight uses the 262,144-byte request ceiling plus a 1,024-token
per-attempt framing allowance as a conservative input-token bound (263,168),
and the 2,048 output-token ceiling. It multiplies both by all 120 possible
attempts and the operator-supplied current input/output prices. For the
GPT-6 Luna price snapshot of **$0.10/M input** and **$0.50/M output** recorded
in `spec/ai-provider-data-handling-decision.md` on 2026-11-16, the worst-case
estimate is:

```text
263,168 × 120 × $0.10 / 1,000,000
+ 2,048 × 120 × $0.50 / 1,000,000
= $3.280896
```

The prices can change. Before a live run, independently check the current
model-specific provider rates and enter those rates with a verification date
matching the current UTC date. The tool rejects stale rates. Supply the
owner-verified remaining headroom under the existing organization-level hard
limit. The remaining amount must be between zero and `$5`; execution stops if
the worst-case estimate exceeds it. This limit does not reset monthly, so
monthly usage is not a preflight input. Prepaid credit is not evidence of spend
headroom. Application-side preflight is not a substitute for a verified
provider-side hard spending limit.

## Commands

Run the deterministic fake-only tests:

```sh
dotnet test tests/PersonalLearning.UnitTests/PersonalLearning.UnitTests.csproj \
  --filter FullyQualifiedName~SyntheticProviderBenchmarkTests
```

Run a credential-free preflight after checking current rates and owner-verified
remaining headroom. Replace the example rates, date, and remaining amount with
verified values:

```sh
dotnet run --project tools/ProviderBenchmark -- \
  --mode preflight \
  --input-usd-per-million 0.10 \
  --output-usd-per-million 0.50 \
  --rates-verified-on "$(date -u +%F)" \
  --remaining-budget-usd 5.00
```

A live **synthetic-only** run requires separate independent authorization,
implemented disclosure, verified provider controls and region/terms, a
configured and verified provider-side hard spend limit, current rates, and
sufficient remaining budget. Provide the API key only through a protected
server environment or secret manager; never put it in command arguments,
source control, or logs. The runner additionally requires every explicit
confirmation below and stops before creating provider clients if preflight or
any confirmation fails:

```sh
dotnet run --project tools/ProviderBenchmark -- \
  --mode live-synthetic \
  --input-usd-per-million <current-input-rate> \
  --output-usd-per-million <current-output-rate> \
  --rates-verified-on "$(date -u +%F)" \
  --remaining-budget-usd <verified-remaining-budget> \
  --independent-authorization true \
  --provider-hard-limit-verified true \
  --disclosure-verified true \
  --data-transmission-approved true \
  --provider-controls-verified true \
  --confirm-synthetic-only true
```

or benchmark spend was performed as part of this implementation.

## Live run record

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

Cost and usage limitations: the runner reports logical cases and its worst-case
bound, but does not capture actual HTTP attempt counts, provider token usage,
or actual billed cost. Therefore **$3.280896 is an upper-bound estimate, not
actual spend evidence**; remaining organization-limit headroom after the run is
also unverified. Check provider billing records before any further paid use.
Do not rerun or retry failed cases to change this result. The failed release
gate blocks activation; this run does not authorize live user-content
processing, deployment, or a spending-limit change.

## Versioned diagnostics and comparison manifest

Future report lines include a versioned diagnostic category, workflow stage,
normalized case status, and bounded attempt count. Safe categories distinguish
provider/transport failures, response/schema decode failures, application
validation (with a closed-set validation subcode), evidence provenance
failures, semantic/key disagreement, and adjudicated scoring concerns.
Provider codes are normalized through an allowlist; exception messages, raw
responses, prompts, answers, source text, credentials, and provider request IDs
are never serialized. A model snapshot and token/cost usage are emitted only
when the provider returned those fields and the values pass bounded format
checks. A missing usage/cost field remains absent; the preflight estimate is
not billed-cost evidence.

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
manifest={"manifestVersion":"1","hashAlgorithm":"SHA-256","datasetHash":"<sha256>","rubricHash":"<sha256>","scorerHash":"<sha256>","caseCount":40,"attemptCount":40,"maximumAttempts":120,"settings":{"maximumRetriesPerCase":2,"maximumAttemptsPerCase":3,"requestTimeoutSeconds":20,"maximumInputBytes":131072,"maximumRequestBytes":262144,"maximumResponseBytes":262144,"maximumOutputTokens":2048,"samplingConfiguration":"provider-defaults","maximumEstimatedBudgetUsd":5,"providerSideHardLimitRequired":true,"currentRateVerificationRequired":true},"status":"passed","workflows":[{"workflow":"extraction","providerIdentifier":"openai","promptVersion":"knowledge-extraction-v1","schemaVersion":"1.0","modelIdentifier":"gpt-6-luna","modelSnapshots":["gpt-6-luna-2026-11-18"],"caseCount":10,"requiredPasses":9,"attemptCount":10,"status":"passed","providerUsage":{"inputTokens":170,"outputTokens":90}}]}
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

Run each provider under the same current-rate preflight and provider-side hard
spend ceiling, with independently verified remaining headroom. Compare
returned usage only when present and treat local cost calculations as upper
bounds; verify actual billing separately. Never persist raw request/response
bodies for diagnosis. A matched comparison should use a pre-approved repeat
and analysis plan; one 40-case run is a screening signal, not statistical
proof of provider quality or reliability. This protocol does not authorize a
live run, new spend, or changes to the immutable PR #73 historical result.
