# CLAUDE.md — Fariyad Setu (ફરિયાદ સેતુ)

SFIC 2026 · Team TM004932 · Government Engineering College, Bhavnagar
Problem statement **PS000190** — District Development Office (DDO), Botad:
AI-based classification, routing and deadline tracking of citizen complaints/applications via Gujarati voice and text.

Read this whole file before every task. Work on **one step at a time** (see `PROMPTS.md`), and finish each step with the app running and tests passing.

---

## 1. What we are building

One platform where every complaint or application — Gujarati voice, Gujarati text, scanned paper, phone/IVR, or a SWAGAT entry — becomes **one ticket**. AI classifies it, a rules engine routes it to the right branch and officer, an SLA clock starts, delays escalate, and the citizen gets Gujarati status updates on a chat channel.

**Zero-cost rule:** the demo uses only free tools (section 3) and **no third-party chat platform**:
- Citizens file complaints in **our own installable web app (PWA)** with a WhatsApp-style chat screen (voice + text).
- Status updates go out as **Web Push notifications** (free) and as **real SMS from an Android phone used as an SMS gateway** (cost = the SIM's free daily SMS).
- WhatsApp / Telegram / government SMS gateway are the **production** channels: only an `IChatChannel` / `ISmsProvider` interface and a stub exist now, so they can be added later without touching the core.

**Primary goal right now: a reliable 5-minute jury demo** (section 12). Build what the demo shows for real; keep everything else simple or mocked.

| Build for real | Keep simple / mock | Skip for now |
|---|---|---|
| Citizen PWA chat (voice + text) | SMS via Android phone gateway (log provider when no phone) | IVR / missed call |
| Web Push notifications | | WhatsApp / Telegram bots (stub only) |
| Gujarati speech-to-text | SWAGAT (CSV import) | Fine-tuned MuRIL model |
| | | Docker, Redis, pgvector |
| LLM classification + village extraction | OCR (1–2 sample scans) | Play Store app |
| Routing rules + SLA engine + escalation | Citizen PWA (one screen) | Officer leave logic |
| Officer queue | Auth (DDO-created officer accounts, email + password, JWT; seeded sample officers) | DLT registration |
| DDO dashboard + heat map | | |
| Duplicate detection | | |

**Golden rule:** the demo must never break. Every external dependency (ASR, LLM, push, SMS) has a local fallback that works with no API key.

---

## 2. Repo layout

```
/api      ASP.NET Core 8 Web API (C#)          → port 5080
/ai       Python 3.11 FastAPI AI service       → port 8000 (internal only)
/web      Next.js 14+ (App Router, TypeScript) → port 3000
/infra    .env.example, run-all.ps1, stop-all.ps1, db-setup.ps1, nginx (for later deploy)
/data     masters/ (CSV), taxonomy.json, sla.csv, seed/, samples/ (text + audio)
/docs     architecture.md, api.md, demo-script.md
```

**No Docker.** Everything runs natively on Windows:
- PostgreSQL 18 installed on the laptop (service `postgresql-x64-18`, port 5432, installed to `D:\postgresql` on the demo machine).
- `infra\db-setup.ps1` creates the `fariyad` database and user from `.env`.
- `infra\run-all.ps1` opens three terminals: API (`dotnet run`), AI (`uvicorn`), Web (`npm run dev`), after checking Postgres is up. `infra\stop-all.ps1` stops them.
- Python uses a virtual env at `/ai/.venv`.

---

## 3. Tech stack (do not swap without asking)

Only free tools. Ask before adding anything that costs money.

- **API:** ASP.NET Core 8, EF Core 8 + Npgsql, Hangfire with `Hangfire.PostgreSql` storage, SignalR, Serilog, Swagger, JWT bearer auth, FluentValidation.
- **Events (instead of Redis):** an in-process `System.Threading.Channels` event bus inside the API; durable work (escalation checks, notification retries) runs as Hangfire jobs stored in Postgres.
- **AI:** Python 3.11+, FastAPI, httpx, pydantic v2, rapidfuzz (village fuzzy match), sentence-transformers (LaBSE or IndicSBERT, runs locally, free) for embeddings, scikit-learn (TF-IDF fallback + metrics).
- **Web:** Next.js + TypeScript + Tailwind, Recharts (charts), react-leaflet + OpenStreetMap tiles (free map), TanStack Query, SignalR JS client.
- **DB:** PostgreSQL 18, **no pgvector** (hard to install on Windows). Embeddings are stored as `real[]`; cosine similarity is computed in the AI service over candidates pre-filtered by SQL (same village + same sub-category + last 30 days). Fine for thousands of tickets.
- **Speech:** Bhashini ASR/TTS (free, primary), Azure AI Speech `gu-IN` free tier F0 (5 audio hours/month, secondary).
- **LLM:** Gemini API free tier (Flash models) behind one `LlmClient` interface; Azure OpenAI optional via Azure for Students credit. Free-tier prompts may be used by the provider to improve products, so **send only synthetic/sample text, never real citizen data**.
- **Citizen channel:** our own Next.js PWA (manifest + service worker) with a chat-style screen. Voice via `MediaRecorder` (webm/opus).
- **Push:** standard Web Push with VAPID keys we generate ourselves (free, no account): `WebPush` NuGet package in the API, service worker in the PWA. Works on Android Chrome; on iPhone only for a PWA added to the home screen (iOS 16.4+). Push delivery needs internet.
- **SMS:** `ISmsProvider` with `log` (default: writes to the notification table and shows in the demo panel) and `android_gateway` (a spare Android phone with a SIM running an open-source "SMS gateway for Android" app that exposes a local REST API on the Wi-Fi network). Check that app's current API docs before coding the adapter. Government SMS gateway (DLT) is production-only.
- **Phone access during the demo:** the mic and push require a **secure context (HTTPS)**, and a phone opening `http://<laptop-ip>:3000` is not secure. Support both: (a) a free Cloudflare quick tunnel (`cloudflared tunnel --url http://localhost:3000`, gives a temporary HTTPS URL, needs internet), and (b) an offline option with `mkcert` certificates for the laptop's LAN IP (install the mkcert root CA on the demo phone). Document both in `docs/phone-access.md`.
- **Hosting:** the laptop for the demo. Later: an Azure for Students VM (free $100 credit, no card).

---

## 4. Domain rules

### Jurisdiction hierarchy
District **Botad** → 4 talukas: **Botad, Barwala, Gadhada, Ranpur** → Gram Panchayats → villages.
Store `name_gu`, `name_en`, `lgd_code`, `lat`, `lng`. The real village list comes from the LGD directory / DDO office; until we have it, seed rows must be marked `is_sample = true`. **Never present invented villages as real data.**

### Roles
`citizen`, `operator` (GP computer operator / inward clerk / SWAGAT desk), `talati`, `branch_officer`, `tdo`, `ddo`, `admin`. Every officer sees only their own jurisdiction and branch.

**Officer accounts** (team build spec, 2026-11-14): **no public officer sign-up.** The DDO (or admin) creates each account at `/admin/officers` with name, official email, optional mobile, role, area and branch, and gets a **temporary password** to hand over. The officer signs in with **email + password** and must **change the temporary password at first sign-in** (the API refuses everything but `/api/auth/me` and `/api/auth/change-password` until then). **Five wrong passwords lock the account for 15 minutes**; the DDO can unlock, reset the password, disable or re-enable. Rules: talati → a Gram Panchayat (Panchayat branch); branch_officer → district or taluka + a branch working at that level; tdo → a taluka; ddo → the district; operator → district or taluka. Email unique (case-insensitive); password ≥ 8 characters with a letter and a number; PBKDF2 hash. A real (non-sample) officer takes over routing from the sample officer holding the same desk. Sample officers keep signing in with their code and the demo password; the sign-in page shows no demo users or password.

### Taxonomy (two levels) — `data/taxonomy.json`
Categories: Water, Roads, Sanitation, Electricity, Pension, Scheme benefit, Health, Education, Other.
Example sub-categories for Water: no supply, leakage, contaminated water, hand-pump repair, new connection.
Every category and sub-category has `name_gu`, `name_en`, `default_priority`.

### Routing (rules table, not code)
1. `routing_rule(sub_category)` → level (GramPanchayat / Taluka / District / External) + branch + `sla_days` + priority.
2. Officer = whoever holds that branch for the complaint village's jurisdiction.
3. External subjects (e.g. electricity) → status `Forwarded`, still tracked with its own SLA.
4. Officer may re-route **once** with a reason; a second re-route goes to the TDO.

### Sample SLA matrix (placeholders until the DDO office confirms) — `data/sla.csv`
| Sub-category | Level | Branch | SLA (working days) | Priority |
|---|---|---|---|---|
| Drinking water not supplied | Gram Panchayat | Water supply | 2 | P1 |
| Pipeline leakage | Gram Panchayat | Water supply | 3 | P2 |
| Drainage / garbage not cleared | Gram Panchayat | Sanitation | 3 | P2 |
| Street light not working | Gram Panchayat | Panchayat | 5 | P3 |
| Village road damaged | Taluka | Construction (R&B Panchayat) | 15 | P3 |
| Old-age / widow pension not received | District | Social Justice | 21 | P2 |
| Scheme benefit pending (housing, toilet) | Taluka | Rural Development | 30 | P3 |
| Fallen electric wire | External | Electricity company | 1 | P1 |

### SLA clock
- Working days from a `holiday` table.
- Pauses in `WaitingForCitizen`, resumes on reply.
- Citizen marks "not resolved" within 7 days → `Reopened`, same SLA, `reopen_count++`.

### Escalation ladder (Hangfire recurring job every 15 min; checks `now >= next_check_at`)
| When | Action | Notify |
|---|---|---|
| 50% of SLA used | Reminder | Assigned officer |
| 80% used | Warning; ticket amber | Officer + branch head |
| Breached | Escalation L1; ticket red | TDO |
| Breach + 3 working days | Escalation L2 | DDO |
| Daily 09:00 | Pendency digest | Each officer + TDO (push + SMS) |

Every escalation writes a `ticket_event` row.

### Ticket status machine (only these transitions)
`New → Triage (only if AI confidence < 0.75, or the citizen asked for a person) → Assigned → InProgress ⇄ WaitingForCitizen → Resolved → Closed`
`Resolved/Closed → Reopened → Assigned` · `Assigned → Forwarded` (external).
Implement as an explicit transition table; any other transition returns 409.

### Ticket number format
`BTD-YY-NNNNN` (e.g. `BTD-26-00412`).

---

## 5. Database tables (PostgreSQL)

`jurisdiction`, `branch`, `officer`, `category`, `sub_category`, `routing_rule`, `citizen`, `ticket`, `ticket_event` (append-only), `attachment`, `ai_prediction`, `ticket_embedding (embedding real[], model text)`, `notification`, `feedback`, `holiday`, `chat_message` (citizen ↔ system chat history per ticket/draft), `push_subscription` (citizen_id, endpoint, p256dh, auth, created_at), `audit_entry` (append-only: sign-ins, locked accounts, password and officer-account changes).

Key `ticket` columns: `id, ticket_no, citizen_id, channel, text_original, text_gu, summary_en, village_id, sub_category_id, priority, status, assigned_officer_id, due_at, next_check_at, escalation_level, reopen_count, duplicate_of_id, swagat_ref, created_at, closed_at`.

Rules: use EF Core migrations; `snake_case` table/column names; mobile numbers encrypted at column level and masked (last 4 digits) in every API response for officers/dashboards.

---

## 6. AI pipeline (FastAPI, internal only)

| Endpoint | Input | Output |
|---|---|---|
| `POST /ai/transcribe` | audio (webm/opus from the PWA, wav, ogg) | `{text_gu, confidence, engine}` |
| `POST /ai/analyze` | `{text}` | `{category, sub_category, priority, village_candidates[], entities, summary_gu, summary_en, confidence}` |
| `POST /ai/similar` | `{ticket_id}` or `{text, village_id, sub_category}` | top-k duplicate candidates with cosine score |
| `POST /ai/ocr` | image | `{text_gu}` |
| `GET /health` | | which engines are live vs fallback |

Steps: ASR → normalise (detect script; transliterate Romanised Gujarati like "pani nathi aavtu") → LLM extraction with a **fixed JSON schema** → fuzzy-match village against masters (rapidfuzz) → classify → **safety-word rules override the model** (fallen wire, contaminated drinking water, sewage near school, no water 3+ days ⇒ P1) → embedding + duplicate check.

- **Confidence rule:** ≥ 0.75 → auto-route; below → operator triage queue showing the top 3 suggestions.
- **Citizen override:** if the citizen taps 🙋 "વિષય ખોટો - અધિકારીને મોકલો" in the chat, the ticket goes to the triage queue however confident the AI was (`ticket.citizen_asked_review = true`, shown as a badge to the operator). The AI's guess stays among the suggestions; the operator picks the branch. The citizen's tap overrules the AI, never the other way round.
- **Duplicate rule:** SQL pre-filter (same village + same sub-category + last 30 days), then cosine ≥ 0.85 computed in Python → link to the existing ticket (citizen added as co-applicant).
- **Fallbacks (mandatory):** no LLM key → keyword/rules classifier over Gujarati + Romanised keywords in `data/keywords.json`; no ASR key → return the transcript of a matching file in `data/samples/audio/*.txt` (demo mode) or a clear error; no embedding model → TF-IDF cosine.
- **Privacy:** strip mobile numbers and names before any text goes to an external LLM.
- Keep prompts in `/ai/prompts/*.md`, versioned; log `model_version` into `ai_prediction`.

---

## 7. Citizen chat and notifications

**Citizen chat (in our PWA, `/citizen`):** looks like a messaging app, Gujarati first.
1. Mobile number + OTP (DEMO_MODE: fixed OTP `123456`) → the browser asks permission for notifications → save the `push_subscription`.
2. Bot bubble: "તમારી ફરિયાદ બોલો અથવા લખો" → citizen holds the big 🎤 button (2-minute limit) or types.
3. Audio → `/ai/transcribe` → bot shows the transcript and the detected category ("પાણી → સપ્લાય નથી") with buttons ✅ સાચું / ✏️ ફરી બોલો / 🙋 વિષય ખોટો - અધિકારીને મોકલો (sends it to the operator triage queue, section 6); optional TTS read-back for low-literacy users.
4. Optional photo + GPS → ticket created → bot bubble with the ticket number.
5. Every later status change appears as a new bot bubble in that ticket's chat **and** as a push notification; after resolution, 👍 / 👎 buttons record feedback (👎 reopens).
6. Offline: drafts and recordings are queued in IndexedDB and sent when the connection returns.

**Notification service** (API hosted service on the in-process event bus): for each status change → write a `chat_message` → Web Push to every subscription of the citizen → SMS via `ISmsProvider` for key events (registered, escalated, resolved) or when push fails / the citizen has no subscription. Retries as Hangfire jobs; every attempt logged in `notification`. Gujarati SMS is Unicode (70 characters per segment), so keep SMS short and put details behind the status link. Templates in `data/templates.json`, e.g.:
- Registered: `તમારી ફરિયાદ નં. {ticket_no} નોંધાઈ ગઈ છે. વિષય: {category_gu}. સ્થિતિ: {link}`
- Resolved: `કામ પૂર્ણ: {remark}. ફોટો: {link}. એપમાં 👍 કે 👎 આપો.`

**Production channels (not built now):** `IChatChannel` for WhatsApp/Telegram and an `ISmsProvider` for the government DLT gateway, each with a stub that throws `NotImplementedException` and a short note in `docs/production-channels.md`. Pitch note: WhatsApp Cloud API bills service replies per message since 1 Oct 2026, so include it in the production cost estimate.

## 8. Screens (web)

1. Officer queue — colour-coded due dates (green / amber / red), filters, live updates via SignalR.
2. Ticket detail — audio playback, transcript, AI prediction + confidence, history timeline, actions (accept, re-route, ask info, remark, resolve with proof photo).
3. Operator console — quick entry for paper/phone, scan upload, triage queue.
4. DDO dashboard — KPI strip (received, pending, disposed, **% within SLA** as the headline, avg days, reopened %, satisfaction %), SLA ageing buckets, taluka × category matrix, village heat map, branch/officer pendency (worst first), recurring hotspots, AI health.
5. Admin — masters, routing/SLA rules, holidays, templates.
6. Public status page — enter ticket number, see the timeline (no personal data).
7. Citizen PWA chat (section 7) — the main citizen channel for the demo.
8. Demo panel (DEMO_MODE only): fast-forward / reset buttons and a live "SMS & push log" so the jury sees every message sent.

UI rules: Gujarati first (English toggle), large tap targets, icons for every category, no screen that needs typing to finish a complaint, GIGW-friendly contrast and labels.

---

## 9. Environment variables (`infra/.env`, never committed)

```
DB_HOST=localhost
DB_PORT=5432
DB_NAME=fariyad
DB_USER=fariyad
DB_PASSWORD=
POSTGRES_ADMIN_PASSWORD=       # the password chosen while installing PostgreSQL (used only by db-setup.ps1)
JWT_SECRET=
ENCRYPTION_KEY=
LLM_PROVIDER=gemini            # gemini | azure_openai | none
GEMINI_API_KEY=
AZURE_OPENAI_ENDPOINT=
AZURE_OPENAI_KEY=
BHASHINI_USER_ID=
BHASHINI_API_KEY=
AZURE_SPEECH_KEY=
AZURE_SPEECH_REGION=centralindia
VAPID_PUBLIC_KEY=              # generate once (script in Step 8); free
VAPID_PRIVATE_KEY=
VAPID_SUBJECT=mailto:team@example.com
SMS_PROVIDER=log               # log | android_gateway
SMS_GATEWAY_URL=               # e.g. http://192.168.1.50:8080 (the Android phone on the same Wi-Fi)
SMS_GATEWAY_USER=
SMS_GATEWAY_PASSWORD=
DEMO_MODE=true                 # enables /demo/* endpoints and fallbacks
PUBLIC_BASE_URL=
```

Keep `infra/.env.example` up to date with every new variable. With all keys empty and `DEMO_MODE=true`, the whole demo must still run (PWA chat, SMS in log mode, push skipped if VAPID keys are empty). The API and AI service read `infra/.env`.

---

## 10. Working rules for Claude Code

- One step from `PROMPTS.md` per session. Before coding, restate the step's "Done when" list; at the end, report which items pass.
- After every change: build, run tests, and actually start the affected service. Fix errors yourself before reporting.
- Tests: xUnit for the API (routing, SLA working-day maths, status transitions, escalation thresholds); pytest for AI (fallback classifier, village matching, duplicate threshold). Seed-data sanity tests too.
- Small commits with clear messages after each working sub-part. Never commit `.env`, keys, real citizen data, or audio of real people without consent.
- Do not invent facts about Botad (villages, officers, branches, SLA days). Use clearly marked sample data and list what needs confirming in `docs/open-questions.md`.
- Ask before: adding a new major dependency, changing the stack, deleting data, or anything that costs money.
- Keep code readable for a student team: comments on non-obvious logic, a README in each folder.

---

## 11. Accuracy numbers to report (put in `docs/metrics.md`)

Category accuracy (target ≥ 85% top-1, ≥ 95% top-3), macro-F1, confusion matrix, ASR word error rate on our own clips, duplicate precision (target ≥ 90%), average processing time per complaint. Hold out 20% of labelled data as a test set that is never used in prompts.

---

## 12. Jury demo script (5 minutes) — the acceptance test

1. A team member opens the Fariyad Setu app on a phone and **speaks in Gujarati**: "અમારા ગામમાં ત્રણ દિવસથી પાણી નથી આવતું".
2. The chat shows the transcript, "પાણી → સપ્લાય નથી, P1", and a ticket number; a **real SMS** arrives from the Android gateway phone.
3. Officer app: the ticket is already in the Water branch queue for that village with a 2-day deadline.
4. A second similar complaint from the same village is auto-linked as a duplicate.
5. `POST /demo/fast-forward` (button in UI): ticket turns amber, then red; TDO gets the escalation alert.
6. Officer resolves with a proof photo; the citizen's phone gets a **push notification** + SMS, and they tap 👍 in the chat.
7. DDO dashboard: % within SLA, taluka × category matrix, heat map with a water hotspot.
8. Close on the impact slide.

Also keep a recorded backup video of this flow in `docs/`.
