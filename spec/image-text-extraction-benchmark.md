# Image-to-Text Note Extraction Benchmark Spike (`gpt-6-luna`)

**Related issue:** `#184` (`M17-3`)  
**Owner decision:** `D8` (2026-12-13)  
**Status:** Owner live spike completed (2026-12-14 UTC); production defaults locked.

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

## 4. Owner Live Spike Record & Locked Defaults

### Observed Live Spike Results (2026-12-14 UTC, 4 Local `.jpeg` Samples)

Run against `gpt-6-luna` across 4 local non-sensitive note images (`image0.jpeg`–`image3.jpeg`, no reference `.md` files; 24 total calls, 21 passed, `pass_rate=0.875`, `total_input_tokens=203716`, `total_output_tokens=11362`, `avg_latency_ms=5732.3`):

| `reasoning.effort` | `detail` | Cases | Passed | Pass Rate | Total Input Tokens | Total Output Tokens | Avg Latency (ms) | `[illegible]` Markers (per image) | Notes |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | --- | --- |
| `none` | `low` | 4 | 3 | `0.750` | 1,530 | 1,245 | 4,431.8 | 24, 27, 59 (1 `provider_unavailable`) | 510 input tokens/img; heavy `[illegible]` loss |
| `none` | `high` | 4 | 4 | `1.000` | 12,884 | 1,285 | 5,697.2 | 0, 0, 0, 0 | 3,221 input tokens/img; 0 `[illegible]` markers; 100% pass |
| `none` | `auto` | 4 | 4 | `1.000` | 116,252 | 1,410 | 6,298.5 | 11, 5, 9, 2 | 29,063 input tokens/img (~9× `high`) with worse `[illegible]` rate |
| `low` | `low` | 4 | 4 | `1.000` | 2,040 | 2,974 | 6,914.2 | 21, 28, 28, 22 | 510 input tokens/img; heavy `[illegible]` loss |
| `low` | `high` | 4 | 4 | `1.000` | 12,884 | 2,797 | 6,276.2 | 0, 0, 0, 2 | 3,221 input tokens/img; preserved headings on all 4 images (`3, 2, 4, 2`) |
| `low` | `auto` | 4 | 2 | `0.500` | 58,126 | 1,651 | 4,775.8 | 17, 20 (2 `provider_unavailable`) | 29,063 input tokens/img; 2 transient provider failures |

### Key Findings

1. **`detail="high"` is strictly superior to both `"auto"` and `"low"`:**
   - `"auto"` consumed **29,063 input tokens per image** (~9× more than `"high"` at **3,221 input tokens per image**), produced 2–20 `[illegible]` markers per image, and experienced 2 `provider_unavailable` errors in `effort="low"`.
   - `"low"` consumed only 510 input tokens per image but produced 21–59 `[illegible]` markers per image, making it unusable for dense notes.
   - `"high"` achieved **100% pass rate (8/8 across `none` and `low`)**, predictable **3,221 input tokens per image**, and **0 `[illegible]` markers** on 7 of 8 calls.
2. **`reasoning.effort="none"` vs `"low"` (at `detail="high"`):**
   - `"none"` achieved 100% pass rate, 0 `[illegible]` markers on all 4 images, ~321 output tokens/image, and ~5.7s average latency.
   - `"low"` preserved heading structure more consistently on tricky pages (`image2.jpeg`: `4` headings vs `0` under `"none"`) at ~2.2× output tokens (~699/image) and ~6.3s average latency. Keeping `"none"` as the default and `"low"` for on-demand per-page high-accuracy retry balances cost/latency with recovery quality.

### Locked Production Defaults

- `DefaultReasoningEffort`: `"none"` (`OpenAiImageTextExtractor.DefaultReasoningEffortValue`)
- `HighAccuracyReasoningEffort`: `"low"` (`OpenAiImageTextExtractor.DefaultHighAccuracyReasoningEffortValue`)
- `ImageDetail`: `"high"` (`OpenAiImageTextExtractor.DefaultImageDetailValue`, updated from `"auto"`)
- Recommended client downscale max-long-edge: `2048 px` (JPEG/WebP quality ~0.85 for `M17-4` client preprocessing)
