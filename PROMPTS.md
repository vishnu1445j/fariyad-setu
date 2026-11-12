# PROMPTS.md — Step-by-step prompts for Claude Code

How to use:
1. Put `CLAUDE.md` and this file in the empty project folder (e.g. `fariyad-setu/`).
2. Open a terminal in that folder and run `claude`.
3. Copy **one** step's prompt, paste it, and let it finish. Check the "Done when" list yourself.
4. Commit, then start the next step (a fresh session per step is fine — CLAUDE.md carries the context).

Tip: if something breaks, paste the error and say *"Fix this, then re-run the tests and the service."*

---

## Step 0 — Environment check

```
Read CLAUDE.md. Check my Windows machine for: .NET 8 SDK, Node 20+, Python 3.11+, Git, and PostgreSQL 16 (is the postgresql-x64-16 service running, and is psql on PATH?).
Also check for cloudflared and mkcert (optional, used later so a phone can open the app over HTTPS).
Report versions in a table and tell me exactly what to install for anything missing. We do NOT use Docker.
Do not create project files yet.
```

**Done when:** every tool shows a version, or you have install steps for the missing ones.

---

## Step 1 — Foundation: repo, database, master data

```
Read CLAUDE.md. Do Step 1 (Foundation):
- Create the repo layout from section 2, a root README, .gitignore, and infra/.env.example (section 9).
- infra/db-setup.ps1: reads infra/.env, creates the fariyad user and database in the local PostgreSQL (uses POSTGRES_ADMIN_PASSWORD once), safe to re-run.
- infra/run-all.ps1 and stop-all.ps1 (placeholders for api/ai/web, filled in later steps); run-all checks Postgres is reachable first.
- data/: taxonomy.json (section 4, with Gujarati + English names), sla.csv, keywords.json (Gujarati + Romanised keywords per sub-category), templates.json (section 7), masters/ CSVs for district, 4 talukas, branches, sample villages (is_sample=true), sample officers for every branch and level, holidays for 2026.
- docs/open-questions.md listing everything that needs confirmation from the DDO office.
- git init and first commit.
Then run db-setup.ps1 and confirm I can connect with psql as the fariyad user.
```

**Done when:** the fariyad database exists and accepts a connection; all data files exist and parse; first commit made.

---

## Step 2 — API core: schema, tickets, routing

```
Read CLAUDE.md. Do Step 2 (API core) in /api:
- ASP.NET Core 8 Web API with EF Core + Npgsql (no pgvector; embeddings as real[]), Serilog, Swagger, JWT auth with seeded demo users for every role.
- Entities and the initial migration for all tables in section 5 (snake_case).
- Seeder that loads everything in /data (masters, taxonomy, routing rules, SLA, holidays).
- Endpoints: POST /api/auth/login (demo), POST /api/tickets (text input for now), GET /api/tickets/{no}/status (public, no personal data), GET /api/officer/tickets, POST /api/tickets/{id}/actions, POST /api/tickets/{id}/feedback, GET/POST /api/triage.
- Routing engine exactly as section 4 (rules table → level + branch → officer by jurisdiction; external → Forwarded; one re-route then TDO).
- Status machine as an explicit transition table; illegal transitions return 409. Every change writes ticket_event.
- Ticket numbers BTD-YY-NNNNN. Mobile numbers encrypted and masked.
- xUnit tests: routing, status transitions, ticket number format, masking.
Add the API to run-all.ps1, run migrations + seed, run tests, and create one ticket through Swagger to prove it works.
```

**Done when:** tests pass; creating a text ticket returns a ticket number and it appears in the right officer's queue.

---

## Step 3 — SLA engine and escalation

```
Read CLAUDE.md. Do Step 3 (SLA) in /api:
- Working-day due date calculation using the holiday table; pause in WaitingForCitizen; reopen within 7 days keeps the same SLA.
- Hangfire (Hangfire.PostgreSql storage) recurring job every 15 minutes implementing the escalation ladder in section 4, using next_check_at. Daily 09:00 pendency digest job (log it for now; push + SMS come in Step 8).
- Publish every status/escalation change on the in-process event bus (System.Threading.Channels) for the notification service; no Redis.
- DEMO_MODE only: POST /demo/fast-forward {ticket_id, percent} that moves the ticket's clock (50 / 80 / 100 / breach+3) and runs the escalation check immediately. POST /demo/reset to restore seed state.
- Hangfire dashboard at /hangfire (admin only).
- xUnit tests for working-day maths (weekends + holidays), pause/resume, each escalation threshold.
Run tests and demonstrate fast-forward on one ticket: show the ticket_event rows created.
```

**Done when:** tests pass; fast-forward moves a ticket through amber → red → L2 with events logged.

---

## Step 4 — AI service

```
Read CLAUDE.md. Do Step 4 (AI service) in /ai:
- FastAPI app with the endpoints in section 6 and /health.
- Engines behind interfaces: ASR (Bhashini, Azure gu-IN, demo fallback using data/samples/audio/*.txt), LLM (Gemini, Azure OpenAI, rules fallback from data/keywords.json), embeddings (LaBSE/IndicSBERT, TF-IDF fallback).
- Normalisation: script detection and Romanised Gujarati → Gujarati transliteration (start with a simple mapping + LLM if available).
- LLM extraction with a fixed JSON schema (prompt in /ai/prompts/analyze.md, few-shot Gujarati examples per category). Validate the JSON; retry once; fall back to rules on failure.
- Village fuzzy match with rapidfuzz against the masters; safety-word P1 override; confidence rule 0.75.
- Strip phone numbers/names before calling any external LLM.
- Script ai/scripts/generate_dataset.py that uses the LLM to create labelled synthetic complaints (formal, Kathiawadi, Romanised, mixed, typos) into data/samples/text/; and ai/scripts/evaluate.py that prints accuracy, top-3, macro-F1 and a confusion matrix into docs/metrics.md.
- pytest: fallback classifier, village matching, safety override, duplicate threshold.
Create /ai/.venv with a requirements.txt and add the AI service to run-all.ps1. Then wire the API: POST /api/tickets calls /ai/analyze (and /ai/transcribe for audio), stores ai_prediction, routes if confidence ≥ 0.75 else Triage, and calls /ai/similar to link duplicates (section 6 rule: SQL pre-filter, cosine in Python on real[] embeddings). Run with LLM_PROVIDER=none to prove the fallback works end to end.
```

**Done when:** pytest passes; a Gujarati text ticket is auto-classified and routed with all keys empty; a near-identical second ticket is linked as a duplicate.

---

## Step 5 — Web: officer, operator, ticket detail

```
Read CLAUDE.md. Do Step 5 (web, part 1) in /web:
- Next.js + TypeScript + Tailwind; Gujarati-first UI with an English toggle; login with the demo users.
- Officer queue (colour-coded due dates, filters, SignalR live updates — add the SignalR hub to the API).
- Ticket detail (audio player, transcript, AI prediction + confidence, timeline, actions incl. proof photo upload).
- Operator console: quick entry, scan upload (calls /ai/ocr), triage queue with top-3 suggestions.
- A visible "Demo controls" panel (only when DEMO_MODE) with fast-forward and reset buttons.
Add web to run-all.ps1. Start everything with run-all.ps1 and walk through: create ticket as operator → see it live in the officer queue → resolve with photo.
```

**Done when:** that walk-through works in the browser with no console errors.

---

## Step 6 — DDO dashboard

```
Read CLAUDE.md. Do Step 6 (dashboard) in /web and /api:
- API: GET /api/dashboard/kpis and related endpoints for every widget in section 8, backed by SQL views (materialised, refreshed every 10 minutes) with filters for date range, taluka, branch, category.
- Web: KPI strip with "% within SLA" as the headline, SLA ageing buckets, taluka × category matrix, react-leaflet village heat map, branch/officer pendency (worst first), recurring hotspots, AI health.
- Weekly PDF report endpoint and Excel export of any list.
- Seed ~300 realistic sample tickets spread over the last 60 days (clearly sample data) so the dashboard looks alive, including one water hotspot cluster in one taluka.
Start everything and screenshot-check each widget.
```

**Done when:** every widget shows data, filters work, PDF downloads.

---

## Step 7 — Citizen PWA chat

```
Read CLAUDE.md. Do Step 7 (citizen app) in /web and /api — zero cost, no third-party chat platform:
- Installable PWA at /citizen (manifest, icons, service worker), Gujarati first with English toggle, works on a low-end Android screen.
- Mobile OTP login (DEMO_MODE fixed OTP 123456).
- WhatsApp-style chat screen exactly as CLAUDE.md section 7: big hold-to-record mic (MediaRecorder webm/opus, 2-minute limit) or text → /ai/transcribe → transcript + detected category with ✅ / ✏️ buttons → optional photo + GPS → ticket number bubble. Optional TTS read-back.
- chat_message table + API endpoints for the chat history of each ticket; "My complaints" list with timelines; 👍 / 👎 feedback buttons after resolution (👎 reopens).
- Offline queue in IndexedDB, synced when back online.
- Public status page /status (ticket number → timeline, no personal data).
- docs/phone-access.md and two scripts: infra/tunnel.ps1 (Cloudflare quick tunnel → HTTPS URL for the phone) and infra/lan-https.ps1 (mkcert certificate for the laptop's LAN IP, plus steps to install the root CA on the phone). Explain why HTTPS is required for the mic.
Test the full flow in a phone-sized browser on localhost, then on a real phone through one of the two HTTPS options.
```

**Done when:** a complaint can be filed by voice from a real phone, shows up routed in the officer queue, and can be tracked on /status.

---

## Step 8 — Notifications: Web Push + Android SMS gateway

```
Read CLAUDE.md. Do Step 8 (notifications) — zero cost:
- Script infra/gen-vapid.ps1 (or a dotnet/node one-liner) that generates VAPID keys into infra/.env.
- PWA: ask notification permission after login, subscribe with the VAPID public key, POST the subscription to the API (push_subscription table); service worker shows the notification in Gujarati and opens the ticket chat on tap.
- API notification service on the in-process event bus as CLAUDE.md section 7: chat_message + Web Push (WebPush NuGet package) + SMS for key events or when push fails; retries as Hangfire jobs; remove dead subscriptions on 404/410; log every attempt in notification.
- ISmsProvider with `log` (default) and `android_gateway`. Before writing the adapter, look up the current REST API of an open-source "SMS Gateway for Android" app that offers a local-server mode on the same Wi-Fi, and write docs/sms-gateway-setup.md (install app on a spare phone with a SIM, enable local server, put URL/user/password in infra/.env, send a test SMS). Keep Gujarati SMS short (Unicode, 70 chars per segment).
- Stubs for production channels: IChatChannel (WhatsApp, Telegram) and a DLT government SMS provider, each NotImplemented, plus docs/production-channels.md.
- Demo panel: live "SMS & push log" so the jury sees every message.
Test: status change → push arrives on the phone; with the gateway phone configured, a real SMS arrives; with SMS_PROVIDER=log the message appears in the demo panel.
```

**Done when:** a status change produces a push notification on the phone and an SMS (real via the gateway phone, or logged), with every attempt in the notification table.

---

## Step 9 — Demo polish and metrics

```
Read CLAUDE.md. Do Step 9 (demo readiness):
- Run ai/scripts/evaluate.py on the held-out set and write docs/metrics.md (accuracy, top-3, macro-F1, confusion matrix, duplicate precision, avg processing time).
- docs/demo-script.md: the exact click-by-click 5-minute script from section 12, with what to say at each step.
- POST /demo/reset restores a clean, rehearsable state in one click.
- Load test: 200 tickets in a minute against the local API; report p95 latency.
- Security pass: secrets only from env, rate limit 5 complaints/number/day, masked mobiles, audit trail append-only, CORS locked down.
- Root README: 10-minute setup for a new team member.
Run the whole demo script end to end twice from a reset and fix anything that fails.
```

**Done when:** the demo runs twice in a row from reset without manual fixes; metrics file is filled.

---

## Step 10 — Deploy (optional, after the demo works on the laptop)

```
Read CLAUDE.md. Do Step 10 (deploy) without Docker, using free resources only:
- docs/deploy.md for an Ubuntu VM from Azure for Students credit (smallest B-series size, Central India): install PostgreSQL 16, .NET 8 runtime, Python, Node; run api, ai and web as systemd services; nginx reverse proxy with free HTTPS (Let's Encrypt); Postgres backups with a nightly pg_dump cron job.
- Note the monthly credit burn so we stay inside the $100 student credit, and how to stop the VM when not demoing.
- GitHub Actions workflow (free for public repos / free minutes for private): build + test api, ai and web on every push.
- A health page showing api / ai / db / chat channel / ASR / LLM status (live or fallback).
Walk me through the commands; do not run anything against the VM without asking.
```

**Done when:** the public URL serves the app over HTTPS, the citizen PWA installs from it, and push notifications work from the VM.
