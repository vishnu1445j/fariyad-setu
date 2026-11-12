# ફરિયાદ સેતુ — Fariyad Setu

**AI-based classification, routing and deadline tracking of citizen complaints in Gujarati.**

SFIC 2026 · Team TM004932 · Government Engineering College, Bhavnagar
Problem statement **PS000190** — District Development Office (DDO), Botad.

A citizen speaks or types a complaint in Gujarati in our own app. AI transcribes it,
classifies it, finds the village, and a rules engine routes it to the right branch and
officer. An SLA clock starts, delays escalate up the ladder automatically, and the citizen
gets Gujarati updates by push notification and SMS.

Everything runs on a laptop, natively, with **no Docker and no paid service**. With every
API key left blank the whole demo still works on local fallbacks.

---

## Repo layout

| Folder | What is in it | Port |
|---|---|---|
| `api/` | ASP.NET Core 8 Web API — tickets, routing, SLA, escalation, notifications | 5080 |
| `ai/` | Python FastAPI service — speech-to-text, classification, village matching, duplicates | 8000 |
| `web/` | Next.js app — officer queue, DDO dashboard, citizen PWA, public status page | 3000 |
| `infra/` | `.env`, database setup and run/stop scripts | — |
| `data/` | Taxonomy, routing + SLA rules, keyword fallback, message templates, master CSVs | — |
| `docs/` | Architecture, API notes, demo script, open questions | — |

Build order is `PROMPTS.md`, one step per session. `CLAUDE.md` is the spec — read it first.

---

## Setup for a new team member (about 10 minutes, plus installer time)

### 1. Install the tools — once, from an **administrator** PowerShell

```powershell
powershell -ExecutionPolicy Bypass -File .\setup-windows.ps1
```

Installs whatever is missing: Git, .NET 8 SDK, Node 20+, Python 3.12, PostgreSQL 16 and the
`dotnet-ef` CLI. The PostgreSQL installer opens interactively — keep port 5432, **write down
the `postgres` password**, and untick Stack Builder at the end.

Then **close that window and open a new terminal** so the PATH changes take effect.

```powershell
git --version ; dotnet --version ; node --version ; python --version ; psql --version
```

### 2. Create your `.env` and its secrets

```powershell
powershell -ExecutionPolicy Bypass -File .\infra\gen-secrets.ps1
```

This copies `infra/.env.example` to `infra/.env` and fills `DB_PASSWORD`, `JWT_SECRET` and
`ENCRYPTION_KEY` with fresh random values. Then open `infra/.env` and paste the `postgres`
password you wrote down into `POSTGRES_ADMIN_PASSWORD`.

`infra/.env` is git-ignored and must never be committed.

### 3. Create the database

```powershell
powershell -ExecutionPolicy Bypass -File .\infra\db-setup.ps1
```

Creates the `fariyad` role and the `fariyad` database, then proves the login works. Safe to
re-run at any time.

### 4. Check the master data parses

```powershell
python .\data\validate.py
```

### 5. Start everything

```powershell
powershell -ExecutionPolicy Bypass -File .\infra\run-all.ps1
```

Each service opens in its own terminal window. Services that have not been built yet are
skipped with a note, so this works from Step 1 onwards. Stop them with:

```powershell
powershell -ExecutionPolicy Bypass -File .\infra\stop-all.ps1
```

---

## Sample data warning

Everything in `data/masters/` is **placeholder data**, not real Botad data:

- villages and Gram Panchayats are named "નમૂના ગામ …" (Sample Village …) and marked `is_sample=true`
- officer names are "નમૂના અધિકારી …" with fake `99999xxxxx` phone numbers
- SLA days are the sample matrix from `CLAUDE.md`, not an official circular
- only fixed-date holidays are listed; festival dates were deliberately not guessed

Replace them with the LGD village directory and the DDO office lists before any real use.
Everything that needs confirming is tracked in [docs/open-questions.md](docs/open-questions.md).

---

## Architecture decisions worth knowing

| Decision | Why |
|---|---|
| No Docker — native Windows install | Lighter on a demo laptop, no WSL2 needed |
| No Redis — in-process event bus + Hangfire on PostgreSQL | Redis has no native Windows build; Hangfire already needs PostgreSQL |
| No pgvector — embeddings as `real[]`, cosine in Python | pgvector has no Windows binary; a SQL pre-filter leaves only a handful of candidates |
| Our own PWA instead of WhatsApp | Zero cost, no third-party platform; `IChatChannel` keeps WhatsApp possible later |
| Web Push + Android SMS gateway | Free notification path that still produces a real SMS in the demo |

---

## Licence and data handling

Never commit `infra/.env`, API keys, real citizen data, or audio of real people without
their consent. Free-tier LLM providers may use prompts to improve their products, so only
synthetic or sample text is ever sent to one.
