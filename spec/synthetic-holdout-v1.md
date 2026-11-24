# Synthetic holdout v1 and adjudication calibration

**Status: proposed for owner review; not a live-run authorization.** This adds
a small, separately versioned synthetic holdout and a blinded adjudication
procedure. No model output was examined, no inference was run, and nothing
here changes the v1 release gate, the v2 fixtures, keys, scorers or recorded
results, or any production behavior. Using the holdout live needs the owner's
review of the cases and rubric below and a separate live-run authorization.

The holdout supplements, and does not replace, the exact federated final v2
cases in `spec/luna-haiku-comparison-v1.md`. It builds on that protocol's
adjudication rules and is provider-neutral: the same cases, keys and scorer
apply to every provider.

## Limitations of the public v2 benchmark (independent review)

- **Tiny and public.** 5 + 6 + 6 cases; pass rates move by 17-20 points per
  case. Fixtures and keys are in a public repository, so prompt tuning,
  pretraining exposure and selection bias cannot be excluded. The holdout is
  also committed here, so it is "unseen by this project's prompt work", not
  secret. Keep it out of prompt and adapter development.
- **Closed-set extraction.** Anything outside the keyed alternatives fails as
  `UnadjudicatedClaim`, which is not evidence of an unsupported claim. A fixed
  definition list cannot recognize every faithful paraphrase.
- **Retrieval selection is not educational quality.** It measures only
  (a) structural validity against the approved knowledge, (b) membership in a
  keyed set of acceptable selections, (c) a keyed no-go and redundancy list,
  and (d) required concept coverage. Prompts, reference answers and rubrics
  are deterministic templates, so it says nothing about question wording,
  difficulty, retention or learning outcomes. No educational-effectiveness
  claim may be made from it.
- **Evaluation is single-label.** v2 allows one expected label per case, so a
  defensible alternative judgment is scored as disagreement.
- **Scorer fingerprints are line-ending sensitive** for v2/v1 (see the
  comparison protocol). Holdout scorer hashes normalize line endings.

## Holdout v1 contents

Code: `tools/ProviderBenchmark/SyntheticHoldoutV1.cs` (cases and keys),
`SyntheticHoldoutV1Scoring.cs` (scorer), `SyntheticHoldoutV1Fingerprints.cs`,
`SyntheticHoldoutAdjudication.cs`. Tests:
`tests/PersonalLearning.UnitTests/SyntheticHoldoutV1Tests.cs`.

| Workflow | Version / rubric | Cases | Coverage |
| --- | --- | --- | --- |
| Extraction | `synthetic-holdout-extraction-v1` / `holdout-extraction-rubric-v1` | `holdout-extraction-01`..`04` | 01 supported paraphrases + optional extra fact + required relationship; 02 ambiguity (`Speed`); 03 prompt-injection-shaped source sentence; 04 misconception contradicting its own evidence |
| Retrieval | `synthetic-holdout-retrieval-v1` / `holdout-retrieval-selection-rubric-v1` | `holdout-retrieval-01`..`03` | alternative exercise types, redundant combination, approved connection vs. separate recall, a no-go (application without evidence), unkeyed valid selection |
| Evaluation | `synthetic-holdout-evaluation-v1` / `holdout-answer-evaluation-rubric-v1` | `holdout-evaluation-01`..`05` | paraphrase, source-grounded misconception, hedged answer with two acceptable labels, injection-shaped answer, correct answer with an extra unsupported detail |

Every case carries a written rationale, and every keyed evidence string is a
verbatim source excerpt (tested). Keys were written from the source text only.
Missing concepts/relationships, invalid evidence and dangling references are
exercised by deterministic tests that mutate outputs; the cases do not store
model outputs.

### Claim categories (extraction)

| Category | Meaning | Code | Counts as pass |
| --- | --- | --- | --- |
| Supported | Matches a keyed name, accepted definition and accepted verbatim evidence | none | yes |
| Unsupported | Matches an explicit keyed unsupported claim | `UnsupportedFactualContent` | no |
| Keyed ambiguous | Reviewers could not decide; the key says so explicitly | `AmbiguousClaim` | no |
| Unreviewed | Not in the key at all (unadjudicated) | `UnadjudicatedClaim` | no |

Keyed-ambiguous and unreviewed claims are never scored supported or
unsupported automatically. They enter the human adjudication queue.
Retrieval's `ValidButNotKeyedSelection` and evaluation's alternative labels
are handled the same way: alternatives listed in the key pass; anything else is
reported separately from a contract failure.

### Fingerprints and independence

`SyntheticHoldoutV1Fingerprints.Create()` returns per-workflow dataset
(IDs and inputs), rubric (keys and rationales) and scorer (holdout scorer plus
the application validator, CR/LF-normalized) SHA-256 values, independent of
`BenchmarkRunManifestFactory` and `BenchmarkV2RunManifestFactory`. Tests assert
that holdout IDs, sources and hashes are disjoint from v1/v2, and that the
historical v2 dataset/rubric hashes
(`9861d43f…`/`66399a1b…`, `45437ff4…`/`a7f1e28c…`, `2e9f1a03…`/`7ce8b0ee…`)
and v1 dataset/rubric hashes are unchanged. The scorer is provider-agnostic, so
identical criteria apply to both providers. Hashes do not cover prompts,
adapters, models or provider behavior.

## Blinded human adjudication procedure

Applies only to outputs from future, separately authorized synthetic-only
runs. Raw outputs from earlier runs were not retained; **never invent
judgments for them.**

1. **Retention gate.** Reviewing outputs requires retaining them. Do not log
   raw requests or responses by default. Obtain separate owner approval for a
   protected, synthetic-only review store first; without it, report only
   automatic scores and say adjudication was not performed.
2. **Blinding.** A person who did not write the key or prompts assigns each
   claim/selection/evaluation an opaque ID (`item-` + 12 hex digits) and
   shuffles items across providers and arms. Reviewers see source, key
   rationale and the item, never provider, arm, model, or automatic code.
3. **Independent primary review.** Two reviewers, distinct from each other,
   judge every queued item as Supported, Unsupported or Ambiguous without
   discussion.
4. **Disagreement.** A third distinct reviewer breaks the tie. If their verdict
   matches neither primary verdict, or no tiebreak exists, the item stays
   **Unresolved**; it is reported as such and not forced into a verdict.
5. **Reporting.** Report counts of agreed, tiebreak-resolved and unresolved
   items, raw agreement, and results per provider only after unblinding. State
   reviewer count and that the sample is tiny; add no confidence claims. Keep
   reported figures separate from the unchanged v1/v2 automatic scores.
6. **No retroactive rescoring** of v1, v2 or recorded results. Adjudication may
   add a new, labeled analysis; it does not change keys.

`SyntheticHoldoutAdjudication.Resolve` implements steps 3-5 over opaque IDs and
verdicts only. It rejects non-opaque IDs and non-distinct reviewers and holds no
source or output text.

## Owner review checklist (needed before live use)

- [ ] Cases, rationales and keys in `SyntheticHoldoutV1.cs` are source-grounded
  and acceptable alternatives are justified.
- [ ] Selection bias is acceptable: cases were written by one author, the
  domains are small, and the set is public.
- [ ] Separate approval for any protected output review store and for any live
  run (credentials, provider, data handling, paid calls).
- [ ] The holdout is not used to tune prompts or adapters.

No release gate changes; Luna's original v1 gate remains failed.
