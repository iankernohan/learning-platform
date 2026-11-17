# Synthetic provider benchmark

**Status:** Fixed synthetic corpus and blind scoring rules; no live benchmark
has been run. The ordinary test suite uses fake HTTP responses only.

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

| Workflow | Cases | Case-level pass rule |
| --- | ---: | --- |
| Extraction | 10 | The validated extraction contains exactly the keyed concepts, normalized names and definitions, exact keyed source evidence, and keyed relationships. Missing keyed content is a case miss; any unsupported extra fact is zero tolerance. |
| Retrieval generation | 10 | The locally validated items match the keyed exercise types, linked concept names, and relationship selection. |
| Answer evaluation | 20 | The validated correctness enum matches the fixed answer key. There are four each of correct, partially correct, incorrect, plausible-misconception, and correct-but-poorly-explained answers. A terse but correct answer remains `Correct`; correctness is distinct from recall effort. |

Scoring normalizes case and whitespace, but otherwise uses exact keyed text
and selections. This deliberately makes the rule deterministic rather than
relying on a second model or on a scorer's unrecorded judgment. A paraphrase
that does not match the fixed key is a miss; the rubric is intentionally a
narrow benchmark, not an open-ended semantic evaluator.

The existing application validators remain authoritative for contract version,
field bounds, references, confidence/flags, source evidence, relationship
endpoints, retrieval selections, and grounded answer-evaluation evidence.
Validation errors are reported as failures and are never skipped.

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

The runner reports opaque case ID, workflow, pass/fail, sanitized failure codes,
and workflow totals only. It does not emit response text or source content.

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
matching the current UTC date. The tool rejects stale rates. Supply current
provider-month usage excluding the benchmark and the account's remaining
budget. The remaining amount cannot exceed `$5 - monthly usage`; execution
stops if the worst-case estimate exceeds remaining budget. The approved $5
monthly ceiling includes benchmark use; do not increase it or assume credits.
Application-side preflight is not a substitute for a verified provider-side
hard spending limit.

## Commands

Run the deterministic fake-only tests:

```sh
dotnet test tests/PersonalLearning.UnitTests/PersonalLearning.UnitTests.csproj \
  --filter FullyQualifiedName~SyntheticProviderBenchmarkTests
```

Run a credential-free preflight after checking current rates and account usage.
Replace the example rates, date, usage, and remaining amount with verified
values:

```sh
dotnet run --project tools/ProviderBenchmark -- \
  --mode preflight \
  --input-usd-per-million 0.10 \
  --output-usd-per-million 0.50 \
  --rates-verified-on "$(date -u +%F)" \
  --monthly-spend-usd 0.00 \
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
  --monthly-spend-usd <current-month-provider-usage> \
  --remaining-budget-usd <verified-remaining-budget> \
  --independent-authorization true \
  --provider-hard-limit-verified true \
  --disclosure-verified true \
  --data-transmission-approved true \
  --provider-controls-verified true \
  --confirm-synthetic-only true
```

Do not run the live command until the separate operational approvals and
provider-side safeguards are complete. No live request, credential provisioning,
or benchmark spend was performed as part of this implementation.
