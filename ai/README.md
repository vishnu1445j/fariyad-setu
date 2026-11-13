# ai/ — Python FastAPI AI service

Port **8000**, bound to **127.0.0.1 only** — nothing but the API talks to it. It holds no
database connection and no citizen records: text goes in, an answer comes out.

```powershell
powershell -ExecutionPolicy Bypass -File ..\infra\run-all.ps1 -Only api,ai
```

Or by hand, from this folder:

```powershell
.\.venv\Scripts\python.exe -m uvicorn app.main:app --host 127.0.0.1 --port 8000
.\.venv\Scripts\python.exe -m pytest -p anyio            # 106 tests
.\.venv\Scripts\python.exe scripts\evaluate.py           # writes ../docs/metrics.md
```

## First-time setup

Python **3.12** in `.venv`, created with `uv` (already on the demo machine):

```powershell
uv venv .venv --python 3.12
uv pip install -r requirements.txt --python .venv
```

`requirements.txt` is small and needs no compiler. Real sentence embeddings are optional and
large (torch + LaBSE ≈ 2.5 GB) — see `requirements-embeddings.txt`.

## Endpoints

| Endpoint | In | Out |
|---|---|---|
| `POST /ai/analyze` | `{text}` | category, sub-category, priority, confidence, `auto_route`, top-3 suggestions, village candidates, entities, summaries, safety override, which engine answered and why |
| `POST /ai/similar` | `{text, candidates[]}` | the new complaint's embedding + a cosine score for each candidate |
| `POST /ai/embed` | `{text}` | an embedding (for back-filling) |
| `POST /ai/transcribe` | audio file (+ optional `hint`) | `{text_gu, confidence, engine, is_demo}` |
| `POST /ai/ocr` | image (+ optional `hint`) | `{text_gu, ...}` — sample scans only |
| `GET /health` | | each engine: `live` or `fallback`, and why |

`/ai/similar` differs from the sketch in CLAUDE.md section 6 on purpose: the API does the SQL
pre-filter (same village, same sub-category, last 30 days, still open) and **sends** the
candidates' stored vectors. That keeps this service stateless — no database password here.

## Every engine has a fallback that needs no key

| | Live (needs a key) | Fallback (what runs today) |
|---|---|---|
| Classifier | Gemini or Azure OpenAI, behind `LlmClient` | keyword rules over `data/keywords.json` |
| Embeddings | LaBSE (`EMBEDDING_PROVIDER=labse`) | hashed character 2–4-grams, 1024 dims |
| Speech | Bhashini, then Azure `gu-IN` | DEMO_MODE: a sample transcript from `data/samples/audio/` |
| OCR | — none chosen yet | DEMO_MODE: a sample transcript from `data/samples/scans/` |

**The demo speech fallback never listens to the audio.** It returns the transcript whose file
name matches the upload (or the `hint`), otherwise the jury-demo sentence at confidence 0.3.
Every such response says `is_demo: true`, and the screen must say so too. For real
recognition in front of the jury, configure a Bhashini or Azure Speech key.

**The Gemini, Azure OpenAI, Bhashini and Azure Speech adapters have never been run against a
real key** — nobody has one configured. They follow the providers' public REST documentation
and are tested against mocked HTTP. Treat the first real call as a check, not a formality.

## The pipeline (`app/analyze.py`)

1. **Normalise** (`normalize.py`) — detect Gujarati / Romanised / mixed; Romanised text is
   transliterated (a word list for the words that matter, a rough letter map for the rest).
2. **Strip personal data** (`privacy.py`) — mobile numbers, Aadhaar-like numbers, emails and
   introduced names become `[MOBILE]`, `[ID]`, `[EMAIL]`, `[NAME]` before any LLM sees the text.
3. **Classify** — the LLM with the fixed JSON schema in `prompts/analyze.md`; the answer is
   validated, retried once with the error shown to the model, and on a second failure (or a
   timeout, or no key) the keyword rules answer instead. `engine` and `fallback_reason` in
   the response always say which.
4. **Safety words override** (`safety.py`) — fallen live wire, contaminated drinking water,
   sewage near a school, no water for 3+ days (any number, in words or digits), disease
   outbreak ⇒ **P1**, whatever the model said.
5. **Village** (`villages.py`) — rapidfuzz against the master; a match is only *accepted* at
   85+ and only if it stands alone (two "નવાગામ" means a human chooses).
6. **Confidence rule** — `auto_route` is true at ≥ 0.75; below it the ticket goes to the
   operator triage queue with the top 3 suggestions.

### How the keyword classifier scores (`rules.py`)

A keyword hit is worth its number of words × how exactly it matched (`matching.py`: exact,
then "all the words in order with up to 3 others between", then fuzzy). Confidence is
**margin × strength**: how far the winner is ahead of its rivals, times how much evidence it
has (1 word 0.63, 2 words 0.86, 3 words 0.95). A rival in the *same* category counts a
quarter — "drainage overflowing… filth everywhere" is one sanitation complaint, not a dispute.

### What the safety rule may and may not change

It always sets P1. It changes the *subject* only when that cannot fake certainty: when the
classifier found nothing at all, or picked a sibling in the same category (it then prefers
the more specific safety subject). If the classifier was torn between two *different*
categories — "dirty water… children have diarrhoea" — it stays torn, and goes to a human at
P1. Making that confident was the single worst mistake the first evaluation run found.

## Duplicates

Cosine ≥ **0.85** between the new complaint and each SQL-filtered candidate. The default
embedder is a fixed hash — the same text gives the same vector forever, which is what makes
storing it in `ticket_embedding` safe. It catches re-tellings with spelling slips and added
words; it will **not** link "પાણી નથી આવતું" with "નળ બંધ છે". LaBSE would. Vectors from
different models are never compared.

## Measuring it

`scripts/evaluate.py` → `docs/metrics.md`. Samples are split 80/20 by a hash of their id, and
the script refuses to run if a held-out text appears in the prompt. It reports top-1, top-3,
macro-F1, routing accuracy, and the number that matters most: **complaints sent to the wrong
desk with no human check**.

`scripts/generate_dataset.py` makes labelled synthetic complaints with the LLM. It refuses to
run without one — complaints built from the keywords and then classified *by* the keywords
would prove nothing.

## Files

```
app/main.py         FastAPI app and endpoints
app/analyze.py      the pipeline above
app/rules.py        keyword classifier          app/matching.py   shared phrase matcher
app/safety.py       P1 overrides                app/villages.py   village fuzzy match
app/llm.py          Gemini / Azure + validation app/privacy.py    PII stripping
app/normalize.py    script + transliteration    app/embeddings.py hashing / LaBSE
app/speech.py       ASR chain + OCR stub        app/masters.py    loads /data
app/config.py       reads infra/.env
prompts/analyze.md  the versioned prompt (its version goes into ai_prediction.model_version)
```
