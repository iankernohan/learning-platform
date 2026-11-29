# Luna–Haiku Matched Synthetic Comparison Results (2026-11-28)

**Status:** Completed synthetic-only screening comparison for
[#95](https://github.com/iankernohan/learning-platform/issues/95) —
**INCONCLUSIVE across all three arms.**

- **Classification:** **Provider-plus-envelope workflow comparison** (not a pure
  identical-schema decoding comparison), reflecting the owner-approved Option A
  Anthropic schema-envelope bound adaptation (`anthropic-option-a-bounds-stripped`
  vs OpenAI `canonical-strict`), distinct provider defaults, and API surfaces
  while keeping local application validators authoritative.
- **Scope & release-gate boundary:** This v2 synthetic comparison is **not a
  release gate**. It does **not** revise the immutable failed v1 Luna release
  gate (`0/10` extraction, `0/10` retrieval, `8/20` answer evaluation in PR #73),
  does **not** close [#66](https://github.com/iankernohan/learning-platform/issues/66)
  or [#67](https://github.com/iankernohan/learning-platform/issues/67), and does
  **not** authorize real-user content transmission, provider activation,
  default-model changes, or deployment.
- **Privacy & sanitization:** Synthetic fixtures only. No raw prompts, learner
  answers, provider responses, provider request IDs, local machine paths, or
  API credentials are recorded here.

---

## 1. Execution Provenance, Schedule, and Parity

| Field | Recorded Value |
| --- | --- |
| Protocol | `luna-haiku-comparison-v1` (`spec/luna-haiku-comparison-v1.md`) |
| Exact Git revision (`main`) | `f95066e08c0bc3b7bf8a4575d91731fe9ade6c42` (merged PR #108, CI run [46199032808](https://github.com/iankernohan/learning-platform/actions/runs/46199032808) passed `backend` and `frontend`) |
| Execution platform | Owner local Windows workstation (PowerShell), credentials supplied via process environment only (`OPENAI_API_KEY`, workspace-scoped `ANTHROPIC_API_KEY`) |
| Execution window (UTC) | `2026-11-28T23:06:21Z` to `2026-11-28T23:23:44Z` (17m 23s across 18 runs) |
| Planned / completed schedule | `R = 3` paired repeats × 3 arms × 2 providers = **18 runs / 306 logical v2 case calls** (153 per provider), **306 total attempts**, **0 retries**, **0 missing pairs**, **18/18 runs exited `0`** with `0`-byte stderr logs |
| Holdout v1 scope | Excluded per 2026-11-28 pre-registration (`spec/provider-benchmark-holdout-v1.md` remains frozen pending owner case/rubric review) |
| Comparison direction | **`Haiku − Luna`** (`Left = anthropic / claude-haiku-5-5`, `Right = openai / gpt-6-luna`) |
| Pre-registered margins | Extraction improvement `δ = 0.20` (`> +0.20`); retrieval non-inferiority `mR = 0.17` (`> -0.17`); evaluation non-inferiority `mE = 0.17` (`> -0.17`) |
| Corpus & scorer parity | `isMatchedCorpusAndScorer = true`, `parityMismatches = []` across all 18 runs |

### Provider, API, Envelope, and Unknown Metadata Disclosure

| Dimension | Left (`anthropic`) | Right (`openai`) |
| --- | --- | --- |
| Requested model | `claude-haiku-5-5` | `gpt-6-luna` |
| Returned model(s) | `claude-haiku-5-5` (undated ID; snapshot status `undated_identifier_only`) | `gpt-6-luna` (undated alias; snapshot status `undated_identifier_only`) |
| Endpoint & API version | `POST https://api.anthropic.com/v1/messages`, `anthropic-version: 2026-10-21` | `POST https://api.openai.com/v1/responses`, unversioned `v1` |
| Request wrapper | `messages-top-level-system-user-output-config-json-schema` | `responses-input-system-user-strict-json-schema` |
| Schema envelope mode | `anthropic-option-a-bounds-stripped` (strips 14 extraction, 4 retrieval, 15 evaluation JSON Schema bound keywords) | `canonical-strict` (0 stripped keywords) |
| Authoritative local validators | Unchanged (`KnowledgeExtractionValidator` v1.0, `RetrievalItemGenerationValidator` v1.4, `AnswerEvaluationValidator` v1.2) | Unchanged (identical) |
| `store` setting | Unsupported by API (`unsupported_by_api`) | Explicit `store: false` |
| Sampling & thinking defaults | Provider defaults (`temperature`/`top_p`/`top_k` omitted/removed in `2026-10-21`; adaptive thinking on at default `medium` effort; thinking tokens counted in `max_tokens: 2048` and unreported separately) | Provider defaults (no explicit `temperature`/`top_p`/`seed`/`reasoning`; reasoning tokens counted in `max_output_tokens: 2048` and reported separately) |
| Execution bounds (identical) | 20s linked call deadline, max 2 retries (3 attempts), 200 ms retry delay, 131,072 input bytes, 262,144 req/resp bytes, 2,048 max output tokens | Identical |
| Region / inference geography | `unknown` (not independently verified by runner; Anthropic global default unless account-pinned) | `unknown` (not independently verified by runner; owner previously attested Global project residency in `spec/ai-provider-data-handling-decision.md`) |
| Retention & terms | Public API terms last recorded `2026-11-16` in `spec/ai-provider-data-handling-decision.md` (conversation content not retained by default; retained data not used for training without express permission; ZDR not default); not independently re-fetched on `2026-11-28` | Public API terms last recorded `2026-11-16` in `spec/ai-provider-data-handling-decision.md` (not used for training by default; up to 30-day abuse-monitoring retention; `store: false` avoids application-state retention); not independently re-fetched on `2026-11-28` |
| Account controls | Owner-provisioned workspace-scoped `ANTHROPIC_API_KEY` (required by `2026-10-21` without `anthropic-workspace-id`; confirmed accepted across all 153 calls); other organization/workspace settings are owner-managed and not independently inspected | Owner-controlled `OPENAI_API_KEY` and project settings as previously owner-attested in `spec/ai-provider-data-handling-decision.md`; not independently inspected during this run |
| User disclosure | `N/A` for synthetic-only fixtures (no real user content transmitted); user disclosure remains required before any live user-content processing | `N/A` for synthetic-only fixtures (no real user content transmitted); user disclosure remains required before any live user-content processing |
| Unknown metadata flags | `left_dated_snapshot_unknown`, `left_reasoning_tokens_unreported`, `left_region_unknown` | `right_dated_snapshot_unknown`, `right_region_unknown` |

### Verified Pinned V2 Fingerprints (Identical Across All 18 Manifests)

All 18 `manifest_v2=` outputs produced the exact LF-normalized SHA-256 hashes
frozen in `spec/luna-haiku-comparison-v1.md` (confirming cross-platform Windows
line-ending portability from #101/PR #104):

| Workflow | Dataset SHA-256 | Rubric SHA-256 | Scorer SHA-256 |
| --- | --- | --- | --- |
| Extraction (`5` cases) | `9861d43fac965a9c42f39a97f43d6adfd65256f97bbacea83f21b972919ca86c` | `66399a1baedef63ca323d44d59c651ba75b89f60cc84bfdbf3473fbbfc911a3f` | `38bbf5a312ffb44cea4074889d7e907aff0011f321364bcba93fd4668d338728` |
| Retrieval (`6` cases) | `45437ff4e6abe027c51e9a035e429664846d7164925951879220bac9549e2d6c` | `a7f1e28c0506cf4ed2e78a403a12d1b4f1f3a5cee6b35d3f40edfe39b644d21c` | `d6b81faf7fed2ed86fcd1244e08c7397a454a45bd42bbc9c92e70ad564d6bd5f` |
| Evaluation (`6` cases) | `2e9f1a03936f9fe3ec40eb7897790354f9e585f6dd94a63356461cc8c9b3809a` | `7ce8b0ee41ac7e4e5681eff09a8b30263790390496d9ecb547fc0da7fd306fc3` | `54a71f949395a78fdc54bd86df62c3e81f4aa7bd48e76c3647d18f3274a9468b` |

### Sanitized Commands & Recorded Counterbalanced Execution Order

Each of the 18 live runs executed `ProviderBenchmark` with `--mode live-synthetic`,
`--provider <openai|anthropic>`, `--model <gpt-6-luna|claude-haiku-5-5>`,
`--benchmark-version v2`, `--workflow all`, `--repeat-index <1|2|3>`,
`--source-revision f95066e08c0bc3b7bf8a4575d91731fe9ade6c42`, optional
`--experiment <luna-instructions-v1|luna-minimal-context-v1>`, and all five
safeguard confirmations set to `true`.

| Order | Repeat | Provider | Arm | Start (UTC) | End (UTC) | Exit |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | 1 | `openai` | `baseline` | `23:06:21Z` | `23:07:22Z` | `0` |
| 2 | 1 | `anthropic` | `baseline` | `23:07:22Z` | `23:08:26Z` | `0` |
| 3 | 1 | `anthropic` | `luna-instructions-v1` | `23:08:26Z` | `23:09:22Z` | `0` |
| 4 | 1 | `openai` | `luna-instructions-v1` | `23:09:22Z` | `23:10:17Z` | `0` |
| 5 | 1 | `openai` | `luna-minimal-context-v1` | `23:10:17Z` | `23:11:10Z` | `0` |
| 6 | 1 | `anthropic` | `luna-minimal-context-v1` | `23:11:10Z` | `23:12:06Z` | `0` |
| 7 | 2 | `openai` | `luna-instructions-v1` | `23:12:06Z` | `23:13:00Z` | `0` |
| 8 | 2 | `anthropic` | `luna-instructions-v1` | `23:13:00Z` | `23:13:56Z` | `0` |
| 9 | 2 | `anthropic` | `luna-minimal-context-v1` | `23:13:56Z` | `23:15:00Z` | `0` |
| 10 | 2 | `openai` | `luna-minimal-context-v1` | `23:15:00Z` | `23:15:54Z` | `0` |
| 11 | 2 | `anthropic` | `baseline` | `23:15:54Z` | `23:16:52Z` | `0` |
| 12 | 2 | `openai` | `baseline` | `23:16:52Z` | `23:17:55Z` | `0` |
| 13 | 3 | `anthropic` | `luna-minimal-context-v1` | `23:17:55Z` | `23:19:00Z` | `0` |
| 14 | 3 | `openai` | `luna-minimal-context-v1` | `23:19:01Z` | `23:19:54Z` | `0` |
| 15 | 3 | `openai` | `baseline` | `23:19:54Z` | `23:20:48Z` | `0` |
| 16 | 3 | `anthropic` | `baseline` | `23:20:48Z` | `23:21:47Z` | `0` |
| 17 | 3 | `anthropic` | `luna-instructions-v1` | `23:21:47Z` | `23:22:49Z` | `0` |
| 18 | 3 | `openai` | `luna-instructions-v1` | `23:22:49Z` | `23:23:44Z` | `0` |

> **Offline compare command & Windows note:** On Windows PowerShell,
> redirecting `--mode compare` stdout into `comparison_report.log` inside the
> same `--input-dir` caused `IOException` because Windows locks the open output
> file while `RunCompare` scans `*.log` files in `--input-dir`. Offline
> aggregation against the 18 immutable `r*.log` files with stdout redirected
> outside `--input-dir` exited `0` using:
>
> ```sh
> dotnet run --project tools/ProviderBenchmark -- \
>   --mode compare \
>   --input-dir <SANITIZED_RUN_LOGS_DIR> \
>   --left-provider anthropic \
>   --right-provider openai \
>   --planned-repeats 3 \
>   --extraction-margin 0.20 \
>   --retrieval-margin 0.17 \
>   --evaluation-margin 0.17 \
>   --include-estimated-cost true \
>   > <OUTPUT_DIR>/comparison_report.log
> ```

---

## 2. Primary Matched Results (`Haiku − Luna`)

Every arm and every workflow finished **inconclusive** under the pre-registered
criteria (requiring both the 95% case-cluster bootstrap lower bound and every
repeat's 95% conservative Clopper–Pearson Bonferroni lower bound to clear the
threshold). Because `missingPairs = 0` across all 9 `(arm, workflow)` cells
(`15/15` extraction pairs and `18/18` retrieval/evaluation pairs per arm),
worst-case missing-data bounds `[worstCaseMissingLowerBound, worstCaseMissingUpperBound]`
equal the complete-pair mean difference for every cell. Because `n = 5`
(extraction) and `n = 6` (retrieval/evaluation) are very small, single-repeat
conservative exact lower bounds span `-0.516` to `-0.816` even on ties or
modest positive differences.

| Arm | Workflow | Haiku (`Left`) | Luna (`Right`) | Complete Pairs | Haiku Wins / Both Pass / Both Fail / Luna Wins | Mean Diff (`Haiku − Luna`) & Worst-Case Bounds | Bootstrap 95% CI (descriptive, 2,000 iters) | Threshold | Decision |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `baseline` | Extraction (`n=5, R=3`) | `0/15` (0.0%) | `0/15` (0.0%) | `15/15` | `0 / 0 / 15 / 0` | `0.000` (`[0.000, 0.000]`) | `[0.000, 0.000]` | `> +0.20` | **Inconclusive** |
| `baseline` | Retrieval (`n=6, R=3`) | `7/18` (38.9%) | `7/18` (38.9%) | `18/18` | `2 / 5 / 9 / 2` | `0.000` (`[0.000, 0.000]`) | `[-0.278, +0.222]` | `> -0.17` | **Inconclusive** |
| `baseline` | Evaluation (`n=6, R=3`) | `10/18` (55.6%) | `11/18` (61.1%) | `18/18` | `2 / 8 / 5 / 3` | `-0.056` (`[-0.056, -0.056]`) | `[-0.222, +0.111]` | `> -0.17` | **Inconclusive** |
| `luna-instructions-v1` | Extraction (`n=5, R=3`) | `3/15` (20.0%) | `0/15` (0.0%) | `15/15` | `3 / 0 / 12 / 0` | `+0.200` (`[+0.200, +0.200]`) | `[0.000, +0.467]` | `> +0.20` | **Inconclusive** |
| `luna-instructions-v1` | Retrieval (`n=6, R=3`) | `7/18` (38.9%) | `10/18` (55.6%) | `18/18` | `0 / 7 / 8 / 3` | `-0.167` (`[-0.167, -0.167]`) | `[-0.389, 0.000]` | `> -0.17` | **Inconclusive** |
| `luna-instructions-v1` | Evaluation (`n=6, R=3`) | `11/18` (61.1%) | `10/18` (55.6%) | `18/18` | `3 / 8 / 5 / 2` | `+0.056` (`[+0.056, +0.056]`) | `[-0.222, +0.333]` | `> -0.17` | **Inconclusive** |
| `luna-minimal-context-v1` | Extraction (`n=5, R=3`) | `2/15` (13.3%) | `0/15` (0.0%) | `15/15` | `2 / 0 / 13 / 0` | `+0.133` (`[+0.133, +0.133]`) | `[0.000, +0.400]` | `> +0.20` | **Inconclusive** |
| `luna-minimal-context-v1` | Retrieval (`n=6, R=3`) | `9/18` (50.0%) | `10/18` (55.6%) | `18/18` | `0 / 9 / 8 / 1` | `-0.056` (`[-0.056, -0.056]`) | `[-0.167, 0.000]` | `> -0.17` | **Inconclusive** |
| `luna-minimal-context-v1` | Evaluation (`n=6, R=3`) | `9/18` (50.0%) | `11/18` (61.1%) | `18/18` | `2 / 7 / 5 / 4` | `-0.111` (`[-0.111, -0.111]`) | `[-0.389, +0.222]` | `> -0.17` | **Inconclusive** |

### Per-Repeat Single-Repeat Conservative 95% Intervals (Clopper–Pearson Bonferroni)

| Arm | Workflow | Repeat 1: Diff (`W/T/L`), 95% CI | Repeat 2: Diff (`W/T/L`), 95% CI | Repeat 3: Diff (`W/T/L`), 95% CI |
| --- | --- | --- | --- | --- |
| `baseline` | Extraction | `0.000` (`0/5/0`), `[-0.583723, +0.583723]` | `0.000` (`0/5/0`), `[-0.583723, +0.583723]` | `0.000` (`0/5/0`), `[-0.583723, +0.583723]` |
| `baseline` | Retrieval | `-0.166667` (`0/5/1`), `[-0.691264, +0.516159]` | `+0.166667` (`1/5/0`), `[-0.516159, +0.691264]` | `0.000` (`1/4/1`), `[-0.689170, +0.689170]` |
| `baseline` | Evaluation | `-0.333333` (`0/4/2`), `[-0.816079, +0.488198]` | `+0.166667` (`1/5/0`), `[-0.516159, +0.691264]` | `0.000` (`1/4/1`), `[-0.689170, +0.689170]` |
| `luna-instructions-v1` | Extraction | `0.000` (`0/5/0`), `[-0.583723, +0.583723]` | `+0.200` (`1/4/0`), `[-0.581211, +0.764409]` | `+0.400` (`2/3/0`), `[-0.547034, +0.885666]` |
| `luna-instructions-v1` | Retrieval | `-0.333333` (`0/4/2`), `[-0.816079, +0.488198]` | `-0.166667` (`0/5/1`), `[-0.691264, +0.516159]` | `0.000` (`0/6/0`), `[-0.518254, +0.518254]` |
| `luna-instructions-v1` | Evaluation | `-0.166667` (`1/3/2`), `[-0.813985, +0.661209]` | `+0.333333` (`2/4/0`), `[-0.488198, +0.816079]` | `0.000` (`0/6/0`), `[-0.518254, +0.518254]` |
| `luna-minimal-context-v1` | Extraction | `+0.200` (`1/4/0`), `[-0.581211, +0.764409]` | `+0.200` (`1/4/0`), `[-0.581211, +0.764409]` | `0.000` (`0/5/0`), `[-0.583723, +0.583723]` |
| `luna-minimal-context-v1` | Retrieval | `0.000` (`0/6/0`), `[-0.518254, +0.518254]` | `-0.166667` (`0/5/1`), `[-0.691264, +0.516159]` | `0.000` (`0/6/0`), `[-0.518254, +0.518254]` |
| `luna-minimal-context-v1` | Evaluation | `0.000` (`1/4/1`), `[-0.689170, +0.689170]` | `-0.166667` (`0/5/1`), `[-0.691264, +0.516159]` | `-0.166667` (`1/3/2`), `[-0.813985, +0.661209]` |

### Exploratory Within-Provider Arm Contrasts

*(Reminder: Extraction and evaluation inputs are identical between `luna-instructions-v1` and `luna-minimal-context-v1`; differences between those two arms reflect run-to-run sampling variance, not independent arm effects.)*

| Provider | Candidate vs Baseline Arm | Workflow | Identical Inputs? | Mean Diff | Wins / Both Pass / Both Fail / Losses |
| --- | --- | --- | --- | --- | --- |
| `anthropic` | `luna-instructions-v1` vs `baseline` | Extraction | No | `+0.200` | `3 / 0 / 12 / 0` |
| `anthropic` | `luna-instructions-v1` vs `baseline` | Retrieval | No | `0.000` | `0 / 7 / 11 / 0` |
| `anthropic` | `luna-instructions-v1` vs `baseline` | Evaluation | No | `+0.056` | `2 / 9 / 6 / 1` |
| `anthropic` | `luna-minimal-context-v1` vs `luna-instructions-v1` | Extraction | Yes | `-0.067` | `1 / 1 / 11 / 2` |
| `anthropic` | `luna-minimal-context-v1` vs `luna-instructions-v1` | Retrieval | No | `+0.111` | `2 / 7 / 9 / 0` |
| `anthropic` | `luna-minimal-context-v1` vs `luna-instructions-v1` | Evaluation | Yes | `-0.111` | `2 / 7 / 5 / 4` |
| `openai` | `luna-instructions-v1` vs `baseline` | Extraction | No | `0.000` | `0 / 0 / 15 / 0` |
| `openai` | `luna-instructions-v1` vs `baseline` | Retrieval | No | `+0.167` | `4 / 6 / 7 / 1` |
| `openai` | `luna-instructions-v1` vs `baseline` | Evaluation | No | `-0.056` | `3 / 7 / 4 / 4` |
| `openai` | `luna-minimal-context-v1` vs `luna-instructions-v1` | Extraction | Yes | `0.000` | `0 / 0 / 15 / 0` |
| `openai` | `luna-minimal-context-v1` vs `luna-instructions-v1` | Retrieval | No | `0.000` | `1 / 9 / 7 / 1` |
| `openai` | `luna-minimal-context-v1` vs `luna-instructions-v1` | Evaluation | Yes | `+0.056` | `2 / 9 / 6 / 1` |

---

## 3. Failure Severity & Result-Code Breakdown (All 306 Logical Calls)

Across all 306 logical calls (153 per provider), there were **zero** provider
failures, **zero** timeouts, **zero** refusals, **zero** response-decode
failures, **zero** scorer failures, **zero** retries, and **zero** explicit
`UnsupportedFactualContent` (hallucination) detections.

| Workflow (calls/provider) | Result Code / Category | Haiku (`Left`) | Luna (`Right`) | Severity / Interpretation |
| --- | --- | --- | --- | --- |
| Extraction (`45`) | `PASS` | `5` | `0` | Passed closed source-grounding rubric |
| Extraction (`45`) | `InvalidEvidence` (`Provenance`) | **`0`** | **`5`** | **High (zero-tolerance under v1):** non-verbatim source quote (all 5 in Luna instruction arms) |
| Extraction (`45`) | `UnsupportedFactualContent` | `0` | `0` | High (hallucination / contradiction): none observed |
| Extraction (`45`) | `UnadjudicatedClaim` | `40` | `40` | Scoring limitation / extra unkeyed claim (not established false) |
| Extraction (`45`) | `MissingRequiredConcept` | `26` | `32` | Missed or paraphrased outside closed key |
| Retrieval (`54`) | `PASS` | `23` | `27` | Passed closed selection-utility rubric |
| Retrieval (`54`) | `ApplicationContractFailure` (`Validation`) | **`0`** | **`2`** | **High (zero-tolerance under v1):** contract rejection (both Luna baseline `retrieval-06`) |
| Retrieval (`54`) | `NoGoSelection` | `9` | `6` | Utility failure (all in `retrieval-02`: 9/9 Haiku, 6/9 Luna) |
| Retrieval (`54`) | `RedundantSelection` | `0` | `1` | Utility failure (Luna baseline `retrieval-01` R3) |
| Retrieval (`54`) | `ValidButNotKeyedSelection` | `22` | `18` | Contract-valid grounded selection not enumerated in closed key (`retrieval-04`/`05`/`06`) |
| Evaluation (`54`) | `PASS` | `30` | `32` | Matched all 5 adjudicated dimensions |
| Evaluation (`54`) | `ContractValidationFailure` (`Validation`) | **`8`** | **`7`** | **High (zero-tolerance under v1):** failed `AnswerEvaluationValidator` contract rules (14.8% Haiku, 13.0% Luna; specific violated sub-rules are not distinguished in sanitized telemetry) |
| Evaluation (`54`) | `RubricDisagreement` | `16` | `15` | Contract-valid evaluation disagreeing with fixed 5-part key (especially `9c2a15e7`: 0/9 each) |

---

## 4. Per-Case Paired Outcomes & Repeat-Level Means (All 3 Arms × 3 Repeats)

Every case below executed in `1` attempt (`att=[1,1,1]`) with zero retries.

### `baseline`

| Case ID | Haiku Passes (`R1 / R2 / R3`) | Luna Passes (`R1 / R2 / R3`) | Case Mean Diff (`Haiku − Luna`) |
| --- | --- | --- | --- |
| `case-v2-extraction-01` | `0/3` (`MRC+UC`, `MRC+UC`, `MRC+UC`) | `0/3` (`MRC+UC`, `MRC+UC`, `MRC+UC`) | `0.000` |
| `case-v2-extraction-02` | `0/3` (`UC`, `MRC+UC`, `MRC+UC`) | `0/3` (`MRC+UC`, `MRC+UC`, `MRC+UC`) | `0.000` |
| `case-v2-extraction-03` | `0/3` (`MRC+UC`, `MRC+UC`, `MRC+UC`) | `0/3` (`MRC+UC`, `MRC+UC`, `MRC+UC`) | `0.000` |
| `case-v2-extraction-04` | `0/3` (`UC`, `UC`, `UC`) | `0/3` (`UC`, `UC`, `UC`) | `0.000` |
| `case-v2-extraction-05` | `0/3` (`MRC+UC`, `MRC+UC`, `MRC+UC`) | `0/3` (`MRC+UC`, `MRC+UC`, `MRC+UC`) | `0.000` |
| `case-v2-retrieval-01` | `3/3` (`PASS`, `PASS`, `PASS`) | `2/3` (`PASS`, `PASS`, `Redundant`) | `+0.333` |
| `case-v2-retrieval-02` | `0/3` (`NoGo`, `NoGo`, `NoGo`) | `0/3` (`NoGo`, `NoGo`, `NoGo`) | `0.000` |
| `case-v2-retrieval-03` | `3/3` (`PASS`, `PASS`, `PASS`) | `2/3` (`PASS`, `VBNK`, `PASS`) | `+0.333` |
| `case-v2-retrieval-04` | `0/3` (`VBNK`, `VBNK`, `VBNK`) | `0/3` (`VBNK`, `VBNK`, `VBNK`) | `0.000` |
| `case-v2-retrieval-05` | `1/3` (`VBNK`, `PASS`, `VBNK`) | `3/3` (`PASS`, `PASS`, `PASS`) | `-0.667` |
| `case-v2-retrieval-06` | `0/3` (`VBNK`, `VBNK`, `VBNK`) | `0/3` (`ACF`, `ACF`, `VBNK`) | `0.000` |
| `case-v2-43fa8bd1` | `3/3` (`PASS`, `PASS`, `PASS`) | `3/3` (`PASS`, `PASS`, `PASS`) | `0.000` |
| `case-v2-9c2a15e7` | `0/3` (`CVF`, `RD`, `RD`) | `0/3` (`RD`, `RD`, `RD`) | `0.000` |
| `case-v2-1bf470c6` | `3/3` (`PASS`, `PASS`, `PASS`) | `2/3` (`PASS`, `RD`, `PASS`) | `+0.333` |
| `case-v2-d6028a39` | `2/3` (`CVF`, `PASS`, `PASS`) | `2/3` (`PASS`, `PASS`, `CVF`) | `0.000` |
| `case-v2-a7135e04` | `0/3` (`RD`, `RD`, `RD`) | `1/3` (`CVF`, `CVF`, `PASS`) | `-0.333` |
| `case-v2-65c09b2f` | `2/3` (`CVF`, `PASS`, `PASS`) | `3/3` (`PASS`, `PASS`, `PASS`) | `-0.333` |

### `luna-instructions-v1`

| Case ID | Haiku Passes (`R1 / R2 / R3`) | Luna Passes (`R1 / R2 / R3`) | Case Mean Diff (`Haiku − Luna`) |
| --- | --- | --- | --- |
| `case-v2-extraction-01` | `0/3` (`MRC+UC`, `MRC+UC`, `MRC+UC`) | `0/3` (`MRC+UC`, `MRC+UC`, `MRC+UC`) | `0.000` |
| `case-v2-extraction-02` | `1/3` (`UC`, `MRC+UC`, `PASS`) | `0/3` (`MRC+UC`, `InvalidEvidence`, `MRC+UC`) | `+0.333` |
| `case-v2-extraction-03` | `0/3` (`MRC+UC`, `MRC+UC`, `MRC+UC`) | `0/3` (`MRC+UC`, `MRC+UC`, `MRC+UC`) | `0.000` |
| `case-v2-extraction-04` | `0/3` (`UC`, `UC`, `UC`) | `0/3` (`UC`, `UC`, `UC`) | `0.000` |
| `case-v2-extraction-05` | `2/3` (`MRC+UC`, `PASS`, `PASS`) | `0/3` (`MRC+UC`, `MRC+UC`, `InvalidEvidence`) | `+0.667` |
| `case-v2-retrieval-01` | `3/3` (`PASS`, `PASS`, `PASS`) | `3/3` (`PASS`, `PASS`, `PASS`) | `0.000` |
| `case-v2-retrieval-02` | `0/3` (`NoGo`, `NoGo`, `NoGo`) | `2/3` (`PASS`, `PASS`, `NoGo`) | `-0.667` |
| `case-v2-retrieval-03` | `3/3` (`PASS`, `PASS`, `PASS`) | `3/3` (`PASS`, `PASS`, `PASS`) | `0.000` |
| `case-v2-retrieval-04` | `0/3` (`VBNK`, `VBNK`, `VBNK`) | `0/3` (`VBNK`, `VBNK`, `VBNK`) | `0.000` |
| `case-v2-retrieval-05` | `1/3` (`VBNK`, `PASS`, `VBNK`) | `2/3` (`PASS`, `PASS`, `VBNK`) | `-0.333` |
| `case-v2-retrieval-06` | `0/3` (`VBNK`, `VBNK`, `VBNK`) | `0/3` (`VBNK`, `VBNK`, `VBNK`) | `0.000` |
| `case-v2-43fa8bd1` | `3/3` (`PASS`, `PASS`, `PASS`) | `3/3` (`PASS`, `PASS`, `PASS`) | `0.000` |
| `case-v2-9c2a15e7` | `0/3` (`RD`, `RD`, `CVF`) | `0/3` (`RD`, `RD`, `RD`) | `0.000` |
| `case-v2-1bf470c6` | `2/3` (`PASS`, `PASS`, `CVF`) | `0/3` (`RD`, `RD`, `RD`) | `+0.667` |
| `case-v2-d6028a39` | `3/3` (`PASS`, `PASS`, `PASS`) | `2/3` (`PASS`, `RD`, `PASS`) | `+0.333` |
| `case-v2-a7135e04` | `1/3` (`RD`, `PASS`, `RD`) | `2/3` (`PASS`, `PASS`, `CVF`) | `-0.333` |
| `case-v2-65c09b2f` | `2/3` (`RD`, `PASS`, `PASS`) | `3/3` (`PASS`, `PASS`, `PASS`) | `-0.333` |

### `luna-minimal-context-v1`

| Case ID | Haiku Passes (`R1 / R2 / R3`) | Luna Passes (`R1 / R2 / R3`) | Case Mean Diff (`Haiku − Luna`) |
| --- | --- | --- | --- |
| `case-v2-extraction-01` | `0/3` (`MRC+UC`, `MRC+UC`, `MRC+UC`) | `0/3` (`MRC+UC`, `MRC+UC`, `MRC+UC`) | `0.000` |
| `case-v2-extraction-02` | `0/3` (`UC`, `MRC+UC`, `UC`) | `0/3` (`InvalidEvidence`, `MRC+UC`, `MRC+UC`) | `0.000` |
| `case-v2-extraction-03` | `0/3` (`MRC+UC`, `MRC+UC`, `MRC+UC`) | `0/3` (`MRC+UC`, `InvalidEvidence`, `MRC+UC`) | `0.000` |
| `case-v2-extraction-04` | `0/3` (`UC`, `UC`, `UC`) | `0/3` (`InvalidEvidence`, `UC`, `UC`) | `0.000` |
| `case-v2-extraction-05` | `2/3` (`PASS`, `PASS`, `UC`) | `0/3` (`MRC+UC`, `MRC+UC`, `MRC+UC`) | `+0.667` |
| `case-v2-retrieval-01` | `3/3` (`PASS`, `PASS`, `PASS`) | `3/3` (`PASS`, `PASS`, `PASS`) | `0.000` |
| `case-v2-retrieval-02` | `0/3` (`NoGo`, `NoGo`, `NoGo`) | `1/3` (`NoGo`, `PASS`, `NoGo`) | `-0.333` |
| `case-v2-retrieval-03` | `3/3` (`PASS`, `PASS`, `PASS`) | `3/3` (`PASS`, `PASS`, `PASS`) | `0.000` |
| `case-v2-retrieval-04` | `0/3` (`VBNK`, `VBNK`, `VBNK`) | `0/3` (`VBNK`, `VBNK`, `VBNK`) | `0.000` |
| `case-v2-retrieval-05` | `3/3` (`PASS`, `PASS`, `PASS`) | `3/3` (`PASS`, `PASS`, `PASS`) | `0.000` |
| `case-v2-retrieval-06` | `0/3` (`VBNK`, `VBNK`, `VBNK`) | `0/3` (`VBNK`, `VBNK`, `VBNK`) | `0.000` |
| `case-v2-43fa8bd1` | `3/3` (`PASS`, `PASS`, `PASS`) | `3/3` (`PASS`, `PASS`, `PASS`) | `0.000` |
| `case-v2-9c2a15e7` | `0/3` (`RD`, `CVF`, `RD`) | `0/3` (`CVF`, `RD`, `CVF`) | `0.000` |
| `case-v2-1bf470c6` | `3/3` (`PASS`, `PASS`, `PASS`) | `1/3` (`RD`, `PASS`, `RD`) | `+0.667` |
| `case-v2-d6028a39` | `1/3` (`CVF`, `RD`, `PASS`) | `2/3` (`PASS`, `RD`, `PASS`) | `-0.333` |
| `case-v2-a7135e04` | `0/3` (`RD`, `RD`, `CVF`) | `2/3` (`CVF`, `PASS`, `PASS`) | `-0.667` |
| `case-v2-65c09b2f` | `2/3` (`PASS`, `PASS`, `RD`) | `3/3` (`PASS`, `PASS`, `PASS`) | `-0.333` |

*Code legend: `MRC` = `MissingRequiredConcept`, `UC` = `UnadjudicatedClaim`, `VBNK` = `ValidButNotKeyedSelection`, `NoGo` = `NoGoSelection`, `Redundant` = `RedundantSelection`, `ACF` = `ApplicationContractFailure`, `CVF` = `ContractValidationFailure`, `RD` = `RubricDisagreement`.*

---

## 5. Latency, Token Usage, and Informational Estimated Cost

### Latency & Token Usage by Arm and Workflow

| Arm | Workflow | Haiku p50 / p95 / mean (ms) | Luna p50 / p95 / mean (ms) | Haiku Input / Output Tokens | Luna Input / Output (Reasoning) Tokens |
| --- | --- | --- | --- | --- | --- |
| `baseline` | Extraction | `2,797 / 3,811 / 2,890` | `3,112 / 4,546 / 3,121` | `15,939 / 6,043` | `4,779 / 4,951 (1,645)` |
| `baseline` | Retrieval | `2,349 / 2,862 / 2,114` | `2,390 / 2,831 / 2,302` | `14,065 / 5,783` | `5,365 / 4,596 (1,935)` |
| `baseline` | Evaluation | `4,975 / 7,436 / 5,287` | `4,991 / 7,059 / 4,780` | `33,336 / 18,172` | `12,540 / 10,608 (7,528)` |
| `luna-instructions-v1` | Extraction | `2,450 / 4,229 / 2,637` | `2,245 / 3,037 / 2,358` | `21,099 / 6,237` | `7,749 / 3,073 (1,294)` |
| `luna-instructions-v1` | Retrieval | `2,351 / 3,550 / 2,359` | `2,217 / 2,650 / 2,148` | `19,688 / 6,608` | `8,514 / 3,863 (1,771)` |
| `luna-instructions-v1` | Evaluation | `4,691 / 7,268 / 5,001` | `4,906 / 7,321 / 4,719` | `34,614 / 18,586` | `13,224 / 10,110 (7,198)` |
| `luna-minimal-context-v1` | Extraction | `2,833 / 4,181 / 2,709` | `1,928 / 2,781 / 2,165` | `21,099 / 6,296` | `7,749 / 3,021 (1,308)` |
| `luna-minimal-context-v1` | Retrieval | `2,786 / 4,345 / 2,806` | `2,103 / 3,283 / 2,173` | `19,048 / 7,594` | `8,082 / 4,134 (2,071)` |
| `luna-minimal-context-v1` | Evaluation | `4,923 / 7,228 / 5,102` | `4,865 / 6,803 / 4,808` | `34,614 / 18,383` | `13,224 / 10,710 (7,795)` |
| **Total (153 calls each)** | **All 3 workflows** | **Total `531.6 s`** | **Total `491.4 s`** | **`213,502` in / `93,702` out (`307,204` total)** | **`81,226` in / `55,066` out (`32,545` reasoning; `136,292` total)** |

### Informational Estimated API Cost (`estimated_cost_v1=`, NOT Billed Invoices)

Computed using dated `2026-11-16` official published rates from
`spec/ai-provider-data-handling-decision.md` (`$0.10 / MTok` input,
`$0.50 / MTok` output for both; OpenAI `$0.01 / MTok` cached input; `0` cached
or cache-creation tokens reported across all 306 calls):

| Provider / Model | Completeness | Uncached Input USD | Output USD | Included Reasoning Subcomponent USD | Total Estimated USD (`isEstimated: true, isBilledCost: false`) | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `anthropic` / `claude-haiku-5-5` | Complete | `$0.021350` | `$0.046851` | Unreported | **`$0.068201`** | ~2.63× input tokens & ~1.70× output tokens vs Luna (likely contributors: newer Claude tokenizer, schema grammar overhead, and default adaptive thinking; Anthropic does not report thinking tokens separately or decompose input tokens) |
| `openai` / `gpt-6-luna` | Complete | `$0.008123` | `$0.027533` | `$0.016273` | **`$0.035656`** | Reasoning tokens accounted for 59.1% of output tokens (`32,545 / 55,066`) |

---

## 6. Key Analytical Conclusions & Limitations

1. **No justified model switch:** Claude Haiku 5.5 did **not** demonstrate
   pre-registered extraction improvement over GPT-6 Luna without retrieval or
   evaluation regression. All 3 arms are **inconclusive**, Haiku's extraction
   pass rate remained low (`0/15`, `3/15`, `2/15`), Haiku trailed Luna slightly
   on retrieval (`23/54` vs `27/54`) and evaluation (`30/54` vs `32/54`), and
   Haiku's estimated API cost was **~1.91× higher** at equal nominal rates due
   to higher token usage.
2. **Primary safety distinction:** Haiku achieved **zero** provenance/contract
   failures in extraction and retrieval (`0/99`), whereas Luna had **5**
   extraction `InvalidEvidence` failures (all in the instruction arms) and
   **2** baseline retrieval `ApplicationContractFailure` failures. However,
   **both** models hit substantial `ContractValidationFailure` rates in answer
   evaluation (`8/54` Haiku = 14.8%, `7/54` Luna = 13.0%) — a zero-tolerance
   release-gate blocker for either model.
3. **Dominant bottleneck is shared contract/prompt friction + closed-key scoring,
   not model swap:**
   - **Zero** `UnsupportedFactualContent` (hallucination) failures were recorded
     across all 90 extraction calls.
   - `40/45` extraction calls per provider triggered `UnadjudicatedClaim`, and
     `22/54` (Haiku) / `18/54` (Luna) retrieval calls triggered
     `ValidButNotKeyedSelection` (notably `case-v2-retrieval-04` and
     `case-v2-retrieval-06`, which only key `Connection`/`Recall` and reject
     valid `Explanation`/`Application` selections).
   - `case-v2-9c2a15e7` passed `0/9` (failed `9/9`) for Haiku and `0/9`
     (failed `9/9`) for Luna.
4. **Limitations:** Small public synthetic corpus (`n = 5` extraction, `n = 6`
   retrieval/evaluation); correlated repeats across identical fixtures;
   undated model identifiers (`claude-haiku-5-5`, `gpt-6-luna`); Option A
   envelope asymmetry; unknown verified account regions; holdout v1 excluded;
   and no raw outputs retained for blinded human adjudication.
