# Image-to-Text Note Extraction Benchmark Spike (`gpt-6-luna`)

**Related issue:** `#184` (`M17-3`)  
**Owner decision:** `D8` (2026-12-13)  
**Status:** Harness implemented and fake-verified; awaiting owner-executed live spike to lock production defaults.

## 1. Objective

Validate `gpt-6-luna` transcription accuracy, Markdown hierarchy preservation, `[illegible]` handling, latency, and token spend across `reasoning.effort` (`none` vs `low`) and `input_image.detail` (`low`, `high`, `auto`) before locking production defaults for `OpenAiImageTextExtractorOptions` and client-side image preprocessing (`M17-4`/`M17-5`).

## 2. Spike Protocol

### Sample Categories (Local-Only, Non-Sensitive)

Assemble a small local folder of non-sensitive synthetic or public sample images (`.png`, `.jpg`, `.jpeg`, `.webp`), optionally paired with `<image-stem>.md` reference Markdown files:

1. **Handwritten notes:** Headings (`#`, `##`), nested bullet lists (`-`, two-space indentation), numbered lists (`1.`, `2.`), callouts (`>`), and at least one intentionally smudged/obscured word to verify `[illegible]` and `warnings` reporting.
2. **Typed/printed material:** Lecture slides, book pages, and technical screenshots with structured headings or lists.

> **Privacy rule:** Never commit personal or sensitive note photos to Git. Keep real/local test photos outside the repository and pass their folder via `--input-dir`.

### Parameter Sweep

The harness sweeps the Cartesian product of:
- `reasoning.effort`: `none`, `low` (configurable via `--reasoning-efforts`)
- `input_image.detail`: `low`, `high`, `auto` (configurable via `--details`)

Each `(effort, detail, image)` cell invokes `OpenAiImageTextExtractor` (1 image per `/v1/responses` call, `store: false`, strict `json_schema` `image_text_extraction_v1`) followed by `ImageTextMarkdownNormalizer`.

### Metrics Recorded

Per-case (`image_text_case`) and per-cell (`image_text_cell_summary`) outputs record:
- **Telemetry:** `input_tokens`, `output_tokens`, `latency_ms`, `attempts`, `passed` (schema/validation pass rate).
- **Uncertainty signals:** `has_illegible_text`, `warnings` count, `illegible_markers` count.
- **Structural Markdown metrics (deterministic):**
  - `headings`, `bullets`, `numbered`, `max_indent`
  - When paired `<stem>.md` is present: `heading_count_match`, `heading_levels_match`, `list_structure_match`, `token_overlap_f1`, `char_similarity` (`1 - CER`).

Raw image bytes and extracted Markdown text are never logged or printed in benchmark output.

## 3. Running the Harness

### Fake Provider (Deterministic, CI-Safe)

Runs the real `OpenAiImageTextExtractor` + `ImageTextMarkdownNormalizer` + `ImageTextMarkdownScorer` pipeline against an in-memory fake HTTP handler with no network calls or API keys:

```bash
dotnet run --project tools/ProviderBenchmark -- \
  --mode image-text-spike \
  --input-dir /path/to/synthetic-samples \
  --provider fake
```

### Live OpenAI Provider (Owner-Authorized Only)

Requires explicit opt-in flags (`--live true`, `--data-transmission-approved true`, `--provider-controls-verified true`) and `OPENAI_API_KEY` in the process environment; otherwise fails closed with exit code `2`:

```bash
OPENAI_API_KEY=... dotnet run --project tools/ProviderBenchmark -- \
  --mode image-text-spike \
  --input-dir /path/to/local-non-sensitive-samples \
  --provider openai \
  --live true \
  --data-transmission-approved true \
  --provider-controls-verified true
```

## 4. Baseline Defaults & Owner Live Spike Record

### Current Baseline Defaults (`OpenAiImageTextExtractorOptions`)

| Setting | Current Default | Notes |
| --- | --- | --- |
| `Model` | `gpt-6-luna` | Multimodal `/v1/responses` |
| `DefaultReasoningEffort` | `none` | Candidate to promote to `low` if cursive/dense handwriting degrades |
| `HighAccuracyReasoningEffort` | `low` | Candidate to promote to `medium` if `DefaultReasoningEffort` becomes `low` |
| `ImageDetail` | `auto` | Compare `low` vs `high` vs `auto` token/accuracy trade-off |
| Client max-long-edge (proposed) | `2048 px` | JPEG/WebP target before upload (`M17-4`) |

### Observed Live Spike Results *(Pending Owner Execution)*

| `reasoning.effort` | `detail` | Cases | Pass Rate | Total Input Tokens | Total Output Tokens | Avg Latency (ms) | Avg Token F1 | Avg Char Similarity | Heading Match Rate | List Match Rate |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| `none` | `low` | — | — | — | — | — | — | — | — | — |
| `none` | `high` | — | — | — | — | — | — | — | — | — |
| `none` | `auto` | — | — | — | — | — | — | — | — | — |
| `low` | `low` | — | — | — | — | — | — | — | — | — |
| `low` | `high` | — | — | — | — | — | — | — | — | — |
| `low` | `auto` | — | — | — | — | — | — | — | — | — |

### Locked Production Defaults *(To Be Completed After Owner Live Spike)*

- `DefaultReasoningEffort`: *TBD after live spike*
- `HighAccuracyReasoningEffort`: *TBD after live spike*
- `ImageDetail`: *TBD after live spike*
- Recommended client downscale max-long-edge (px): *TBD after live spike*
