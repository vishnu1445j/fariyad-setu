# api/ — ASP.NET Core 8 Web API

Port **5080**. The core of the system: tickets, routing, the SLA clock, escalation,
notifications and the SignalR hub.

```powershell
powershell -ExecutionPolicy Bypass -File ..\infra\run-all.ps1 -Only api
# then open http://localhost:5080/swagger
```

Or directly: `dotnet run --project FariyadSetu.Api` from this folder.
Tests: `dotnet test` (186 tests).

---

## What exists now (Steps 2 to 8)

| | |
|---|---|
| **Schema** | All 17 tables from CLAUDE.md section 5, plus `ticket_sequence`, snake_case, one EF Core migration |
| **Seeder** | Loads everything in `/data` — idempotent, matches rows on their code |
| **Auth** | JWT bearer; the username is the officer code from `officers.csv` |
| **Routing** | Rules table → level + branch → officer by jurisdiction; external → Forwarded; one re-route then the TDO |
| **Status machine** | Explicit transition table; anything else answers **409** |
| **Ticket numbers** | `BTD-YY-NNNNN`, from a row-locked counter |
| **Privacy** | Mobile numbers AES-GCM encrypted, masked to the last 4 digits in every response |
| **SLA clock** | Working-day deadlines on the Indian calendar; pauses in `WaitingForCitizen`, resumes on reply; a reopened ticket gets a fresh run |
| **Escalation** | 50% reminder → 80% warning (amber) → breach L1 to the TDO (red) → +3 working days L2 to the DDO; each rung fires once and writes a `ticket_event` |
| **Jobs** | Hangfire on PostgreSQL: escalation sweep every 15 min, pendency digest 09:00 IST; dashboard at `/hangfire` |
| **Event bus** | In-process `System.Threading.Channels`, one queue per subscriber - the stand-in for Redis |
| **Demo controls** | `POST /demo/fast-forward` and `POST /demo/reset`, only when `DEMO_MODE=true` |
| **AI** | Every complaint is analysed by the AI service; routed at confidence ≥ 0.75, triage below. Voice complaints are transcribed first |
| **Duplicates** | SQL pre-filter here, cosine in the AI service; a copy is linked to the original and shares its desk and deadline |

| **Live updates** | SignalR hub at `/hubs/tickets`, fed by the event bus; sends ids only |
| **Attachments** | Voice notes, scans, photos and proof-of-work photos, stored under `uploads/`, served only to officers who may see the ticket |

| **Dashboard** | One materialised view `mv_ticket_facts` (one row per ticket, joined to every master), refreshed every 10 min by Hangfire, after each demo action and by `POST /api/dashboard/refresh`; all widgets computed from one snapshot in `DashboardCalculator` |
| **Reports** | Weekly PDF (QuestPDF, Community licence) and an Excel export of every list (ClosedXML). No citizen data in either |
| **Sample history** | `POST /demo/reset` regenerates 300 SAMPLE complaints over 60 days through the real pipeline (routing, SLA, escalation, duplicates), incl. a drinking-water cluster in two sample Gadhada villages |

| **Citizen sign-in** | Mobile + OTP (`OtpService`: 5 min, 5 tries, one use, 30 s between sends, codes kept hashed in memory). DEMO_MODE: always `123456`. Outside demo mode it refuses honestly until Step 8 adds SMS. A 30-day citizen token |
| **Who may call what** | `AuthPolicies`: a plain `[Authorize]` means an officer (needs `officer_id`), so a citizen token is refused by every officer endpoint. The citizen endpoints need `citizen_id`. Filing via `/api/tickets` and `/api/tickets/voice` is now officer-only |
| **Citizen chat** | `CitizenChatService` listens on the event bus and writes a Gujarati bot bubble (`chat_message`) for every status change, the duplicate link and a breach, from `data/templates.json`. Status links in bubbles are relative (`/status/BTD-…`) so they work on any address the app is opened on |
| **Offline resends** | The app sends a `clientRef` with each complaint; `(citizen_id, client_ref)` is unique, so a complaint resent from the phone's offline queue is recognised, not filed twice |
| **GPS** | Optional `gps_lat` / `gps_lng` / `gps_accuracy_m` on the ticket, shown to the officer as an OpenStreetMap link |

| **Notifications** | `CitizenChatService` listens on the event bus; `NotificationService` plans Web Push (to every live subscription of the citizen) and SMS (for the key events in `data/templates.json`, or when push cannot reach the citizen), and officer SMS (assignment, 80% warning, L1 to the TDO, L2 to the DDO). Hangfire delivers each row; a failure is retried as a new row (30 s, 2 min), then a push falls back to SMS. A 404/410 from the push service switches the subscription off. Every attempt is a row in `notification` |
| **SMS** | `ISmsProvider`: `log` (default) or `android_gateway` (docs/sms-gateway-setup.md). Real SMS only to citizens who verified their number by OTP; officer numbers are samples and go to the log. OTP codes go by SMS outside DEMO_MODE, masked in the log |
| **Production stubs** | `DltSmsProvider`, `IChatChannel` with `WhatsAppChatChannel` / `TelegramChatChannel`, each `NotImplementedException` (docs/production-channels.md) |

Still to come: demo polish and metrics (Step 9).

## Endpoints

| Method | Route | Who |
|---|---|---|
| POST | `/api/auth/login` | anyone |
| POST | `/api/auth/change-password` | officer (also with a temporary password) |
| GET, POST | `/api/admin/officers` (+ `/options`, `/{id}/reset-password`, `/disable`, `/enable`, `/unlock`) | DDO, admin |
| GET | `/api/admin/audit` | DDO, admin |
| GET | `/api/public/stats` | anyone (aggregates only, cached 5 min) |
| PUT | `/api/citizen/me` | citizen (name, home village, language) |
| GET | `/api/auth/me` | officer |
| POST | `/api/tickets` | anyone (the citizen app and the operator console) |
| POST | `/api/tickets/voice` | anyone — multipart: `audio`, `mobile`, `villageCode`, optional `subCategoryCode` |
| POST | `/api/speech/transcribe` | anyone — audio to text only, for the citizen app's confirm step |
| GET | `/api/tickets/{ticketNo}/status` | **public** — no personal data at all |
| GET | `/api/tickets/{id}` | officer |
| POST | `/api/tickets/{id}/actions` | officer |
| POST | `/api/tickets/{id}/feedback` | citizen |
| GET | `/api/officer/tickets` | officer — scoped to what they may see |
| POST | `/api/tickets/{id}/attachments` | officer who may see the ticket — `file` + `kind` (ProofPhoto, Photo, Scan, Audio) |
| GET | `/api/attachments/{id}` | officer who may see the ticket — the file itself |
| POST | `/api/ocr` | officer — a scanned letter to text (sample scans only for now) |
| GET | `/api/config` | anyone — `{ demoMode }`, so the web app knows whether to show the demo panel |
| — | `/hubs/tickets` | officer — SignalR; token as `?access_token=` (browsers cannot set headers on SSE) |
| GET / POST | `/api/triage` | operator |
| GET | `/api/masters/sub-categories`, `/villages`, `/branches` | anyone |
| POST | `/demo/fast-forward` | officer, `DEMO_MODE` only (404 otherwise) |
| POST | `/demo/reset` | officer, `DEMO_MODE` only (404 otherwise) |
| GET | `/api/dashboard` | DDO, Admin, TDO (TDO always held to own taluka) — every widget in one answer |
| GET | `/api/dashboard/kpis`, `/ageing`, `/matrix`, `/heatmap`, `/pendency?by=officer\|branch`, `/hotspots`, `/ai-health`, `/options` | same — one widget each |
| POST | `/api/dashboard/refresh` | DDO, Admin — rebuild the view now |
| GET | `/api/dashboard/report.pdf` | DDO, Admin, TDO — weekly report; last 7 days unless `from`/`to` given |
| GET | `/api/dashboard/export.xlsx?list=` | same — `pendency-officer`, `pendency-branch`, `hotspots`, `matrix`, `villages`, `ageing`, `tickets` |
| POST | `/demo/seed-sample?count=300` | officer, `DEMO_MODE` only — add SAMPLE history without clearing |
| POST | `/api/citizen/otp/request`, `/api/citizen/otp/verify` | anyone — mobile → code → citizen token |
| GET | `/api/citizen/me` | citizen |
| POST | `/api/citizen/analyze` | citizen — what the AI makes of the text, before filing (nothing stored) |
| POST | `/api/citizen/tickets` | citizen — multipart: `text`, `villageCode`, `clientRef`, optional `audio`, `photo`, `lat`/`lng`/`accuracy` |
| GET | `/api/citizen/tickets`, `/api/citizen/tickets/{no}`, `/api/citizen/tickets/{no}/messages` | citizen — their own only; anyone else's number answers 404 |
| POST | `/api/citizen/tickets/{no}/messages` | citizen — a reply; if the officer asked a question, this resumes the clock |
| POST | `/api/citizen/tickets/{no}/feedback` | citizen — 👍 / 👎 once per resolution; 👎 within 7 days reopens |
| GET | `/api/citizen/attachments/{id}` | citizen — their own recording / photo, or the officer's proof photo |
| GET | `/api/citizen/push/key` | anyone - the VAPID public key, or null when push is off |
| POST | `/api/citizen/push/subscribe`, `/api/citizen/push/unsubscribe` | citizen - the browser's PushSubscription JSON |
| GET | `/demo/notifications?take=40` | officer, `DEMO_MODE` only - the demo panel's SMS and push log |
| GET | `/hangfire` | Admin; in `DEMO_MODE` also this laptop itself (loopback only) |
| GET | `/health` | anyone |

**Actions:** `start`, `ask_info`, `citizen_replied`, `forward`, `resolve` (needs a remark),
`close`, `reopen`, `reroute` (needs a branch and a reason), `remark`.

## Demo logins

Every seeded sample officer shares the password **`demo1234`** (`DEMO_OFFICER_PASSWORD` in
`infra/.env` overrides it). The username is the officer code:

| Code | Who they are | What they see |
|---|---|---|
| `DDO_BTD` | District Development Officer | everything in the district |
| `TDO_BOT` | Taluka Development Officer, Botad | their whole taluka |
| `BO_BOT_WATER_SUPPLY` | Water Supply branch officer, Botad taluka | their own branch and jurisdiction |
| `TAL_GP_BOT_01` | Talati cum Mantri | their Gram Panchayat |
| `OP_BOT` | Inward clerk, Botad | the triage queue |
| `ADMIN` | System administrator | everything |

`TDO_BAR`, `TDO_GAD`, `TDO_RAN` are the other three talukas. All of this is sample data.

## Trying it in Swagger

1. `POST /api/auth/login` with `{"username":"OP_BOT","password":"demo1234"}`
2. Press **Authorize**, paste the token
3. `GET /api/masters/villages` and `GET /api/masters/sub-categories` for real codes
4. `POST /api/tickets`:

```json
{
  "text": "અમારા ગામમાં ત્રણ દિવસથી પાણી નથી આવતું",
  "mobile": "9876543210",
  "villageCode": "GP-BOT-01-V1",
  "subCategoryCode": "water_no_supply",
  "channel": "CitizenApp"
}
```

It comes back as `BTD-26-00001`, P1, assigned to the Talati of that Gram Panchayat with a
2-working-day deadline. Leave `subCategoryCode` out and it lands in `GET /api/triage` instead.

## The SLA clock and the escalation ladder

Three facts live on the ticket - `sla_started_at`, `due_at`, `paused_at` - and everything
else is derived from them in `SlaClock`:

| | |
|---|---|
| **Deadline** | end of the Nth working day (23:59:59 IST), skipping weekends and the `holiday` table |
| **% used** | wall-clock share of the window between `sla_started_at` and `due_at` |
| **Pause** | `ask_info` stops the clock; `next_check_at` becomes null |
| **Resume** | `citizen_replied` slides the whole window forward by the time waited, so the % used is exactly what it was; a deadline landing on a weekend or holiday rolls to the next working day |
| **Reopen** | a fresh run with the same `sla_days`; the ladder starts again from the bottom |
| **Colour** | green, amber from 80%, red past the deadline, `paused`, `done` - computed from the clock, so it is right between job runs |

The escalation job only touches tickets whose `next_check_at` has passed, so the sweep stays
cheap. If it was down and a ticket passed several rungs, every rung is still written to the
audit trail but only the highest sends a notification.

Times are **stored in UTC** (PostgreSQL `timestamptz`; Npgsql refuses anything else) and
**reasoned about in IST** - `IndiaTime` in `WorkingDayCalculator.cs`. A complaint at 01:30 on
Monday in Botad is a Monday complaint, even though it is still Sunday in UTC.

### Showing the ladder in a demo

`POST /demo/fast-forward` with one of:

```json
{ "ticketNo": "BTD-26-00001", "percent": 50 }
{ "ticketNo": "BTD-26-00001", "percent": 80 }
{ "ticketNo": "BTD-26-00001", "percent": 100 }
{ "ticketNo": "BTD-26-00001", "percent": 100, "workingDaysPastDeadline": 3 }
```

That is: reminder; warning and amber; breach, red and L1 to the TDO; L2 to the DDO.

Fast-forward does not fake anything: it slides the SLA window of the ticket into the past,
as if the complaint had been filed earlier, then runs the real escalation check. It never
moves a ticket backwards, and it writes a `ડેમો: ઘડિયાળ આગળ વધારી` row to the timeline so a
demo-aged ticket can never be mistaken for a real one. `POST /demo/reset` deletes every
ticket and citizen, restarts numbering at 00001 and re-seeds the masters.

## The dashboard's numbers

Filters on every dashboard route: `from`, `to` (IST dates, on the day the complaint was
**received**; default the last 30 days), `taluka`, `branch`, `category` (codes from `/options`).

| Number | Definition |
|---|---|
| **% within SLA** (headline) | (disposed by their deadline + pending and not yet past it) ÷ all complaints with a deadline. A paused clock is judged where it stopped. Triage tickets (no deadline yet) are left out |
| Disposed on time | Of the disposed only, how many by their deadline |
| Pending / Disposed / Overdue | Duplicates are counted as *received* but not as separate work: they share the original's desk and deadline |
| Avg days | Received → resolved, calendar days, disposed only |
| Reopened % | Ever reopened ÷ ever resolved |
| Satisfied % | 👍 ÷ (👍 + 👎), latest feedback per ticket |
| Ageing buckets | Pending work by share of SLA used: < 50%, 50–80%, 80–100%, overdue (L1), 3+ working days late (L2), paused, triage — the escalation ladder's own thresholds |
| Hotspot | The same sub-category in the same village 3+ times in the period (copies included - they *are* complaints) |
| Auto-routed % | AI answer (rules or LLM) at confidence ≥ 0.75 ÷ all analysed |

The PDF uses the Gujarati fonts Windows ships (Nirmala UI, Shruti). QuestPDF 2026.9+ does not
use system fonts by default, so `DashboardReports` turns them on. On a server without a
Gujarati font (e.g. a Linux VM), drop `NotoSansGujarati-*.ttf` next to the API binary —
QuestPDF picks up font files in the app folder — or the report fails with "missing glyphs"
rather than printing empty boxes.

## How it is put together

```
Configuration/   reads infra/.env into IConfiguration, builds the connection string
Domain/          entities and enums - no EF or ASP.NET types in here
Data/            AppDbContext (snake_case convention), the CSV reader, the seeder
Services/        the rules: routing, status machine, SLA maths, encryption, ticket numbers
Controllers/     thin - they bind, authorise, call a service and map to a DTO
Dtos/            what crosses the wire; mobile numbers are masked here and only here
Jobs/            Hangfire jobs (thin wrappers) and the /hangfire access filter
Migrations/      EF Core migrations (a hand-edit is marked with a comment saying why)
```

Things worth knowing before changing anything:

- **The status machine is the only place a status changes.** `TicketService.MoveTo` calls it,
  and every change writes a `ticket_event` row. Do not set `ticket.Status` anywhere else.
- **Routing is data.** To change where a subject goes, edit `data/sla.csv` and re-seed. The
  engine reads the table and nothing else.
- **The AI service is optional at run time.** `AiComplaintAnalyzer` calls `/ai/analyze`; if
  that fails, an operator's chosen sub-category still routes, and anything else goes to
  triage with engine `ai-unavailable`. A complaint is never refused because port 8000 is down.
- **An operator's choice of sub-category stands**, but the AI is still asked: its safety
  words can raise the priority to P1. Priority is always the more urgent of the routing
  rule and the AI - the AI can raise it, never lower it.
- **A duplicate keeps its own ticket number** (the citizen needs something to track), but
  takes the original's officer and deadline, gets no escalation checks of its own, and can
  raise the original's priority. Linking always points at the original, never at a copy.
- **`AI_URL` is `127.0.0.1`, not `localhost`.** The AI service binds IPv4 only, and .NET on
  Windows tries IPv6 first and waits ~2 s for it to fail - on every call. Measured: 2,123 ms
  vs 10 ms.
- **Events are published only after `SaveChanges` succeeds.** `TicketService` queues them and
  flushes after the save, so nobody is ever notified about a change that did not happen.
- **The event bus is not durable.** If the process dies, queued events are gone. Anything
  that must survive a restart is a Hangfire job in PostgreSQL instead.
- **A single ticket is scoped like the queue.** `GET /api/tickets/{id}`, its actions and its
  attachments answer **404** for a ticket outside the officer's jurisdiction - 404, not 403, so
  ids cannot be probed. (Before Step 5 any signed-in officer could open any ticket by id.)
- **The hub sends ids, not data.** Every signed-in officer receives every ping; what each can
  actually see is decided when the screen re-fetches from the scoped endpoints.
- **Embeddings are `real[]`**, not pgvector. Cosine similarity happens in the AI service.
- `--seed` re-runs the seeder, `--seed-only` seeds and exits (used by the setup scripts).

## Tests

`dotnet test` — 149 tests, no database needed (EF Core in-memory):

| File | What it protects |
|---|---|
| `StatusMachineTests` | every legal transition, and the illegal ones that must stay illegal |
| `RoutingEngineTests` | GP / taluka / district / external routing, the TDO fallback, re-routing |
| `TicketServiceTests` | create → triage → assign → resolve → reopen, the audit trail, encryption |
| `TicketNumberTests` | `BTD-YY-NNNNN`, uniqueness, the yearly restart |
| `FieldProtectorTests` | encryption, masking, tamper detection, number normalisation |
| `WorkingDayCalculatorTests` | weekends, holidays and the IST midnight boundary in the deadline maths |
| `SlaClockTests` | start, pause, resume, reopen, the four thresholds, the queue colour |
| `EscalationServiceTests` | each rung and who it notifies, fire-once, catch-up, paused and resolved tickets, the daily digest |
| `DemoServiceTests` | the jury sequence green → amber → red → L2, and that it is the real ladder firing |
| `AiIntegrationTests` | confidence routing, priority merging, AI down, village from AI, duplicate linking and its limits |
| `AttachmentAndScopeTests` | file types and sizes, names on disk, nothing served outside `uploads/`, single-ticket jurisdiction |

`TestWorld` in `TestDb.cs` builds one district / taluka / GP / village with officers and
routing rules at every level. Add to it rather than building a new fixture.
