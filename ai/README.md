# ai/ — Python FastAPI AI service

Port **8000**, internal only — nothing but the API talks to it.

**Not built yet — this folder is filled in Step 4 of `PROMPTS.md`.**

## Endpoints it will expose

| Endpoint | In | Out |
|---|---|---|
| `POST /ai/transcribe` | audio (webm/opus from the PWA, wav, ogg) | `{text_gu, confidence, engine}` |
| `POST /ai/analyze` | `{text}` | category, sub-category, priority, village candidates, entities, summaries, confidence |
| `POST /ai/similar` | `{text, village_id, sub_category}` | duplicate candidates with cosine score |
| `POST /ai/ocr` | image | `{text_gu}` |
| `GET /health` | — | which engine is live and which is on fallback |

## Everything has a local fallback

The demo must work on a laptop with no internet and no API keys:

| Engine | Primary | Fallback with no key |
|---|---|---|
| Speech-to-text | Bhashini, then Azure Speech `gu-IN` | the matching transcript in `data/samples/audio/*.txt` |
| Classification | Gemini or Azure OpenAI behind one `LlmClient` | keyword rules from `data/keywords.json` |
| Embeddings | LaBSE / IndicSBERT, running locally | TF-IDF cosine |

## Pipeline

speech-to-text → normalise (detect script, transliterate Romanised Gujarati such as
"pani nathi aavtu") → LLM extraction against a fixed JSON schema → fuzzy-match the village
against the masters with rapidfuzz → classify → **safety words override the model** (fallen
wire, contaminated drinking water, sewage near a school, no water for 3+ days ⇒ P1) →
embedding and duplicate check.

- Confidence ≥ 0.75 routes automatically; below that the ticket goes to the operator triage
  queue with the top 3 suggestions.
- Duplicates: SQL pre-filters on same village + same sub-category + last 30 days, then cosine
  ≥ 0.85 in Python over `real[]` embeddings. There is no pgvector in this project.

## Privacy

Mobile numbers and names are stripped before any text leaves the machine. Free-tier LLM
providers may use prompts to improve their products, so only synthetic or sample text is
ever sent to one.

## Local setup (from Step 4 onwards)

```powershell
python -m venv .venv
.\.venv\Scripts\Activate.ps1
pip install -r requirements.txt
uvicorn app.main:app --reload --port 8000
pytest
```

Prompts live in `ai/prompts/*.md`, versioned, and the version used is written into
`ai_prediction.model_version` for every prediction.
