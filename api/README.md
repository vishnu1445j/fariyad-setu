# api/ — ASP.NET Core 8 Web API

Port **5080**. The core of the system: tickets, routing, the SLA clock, escalation,
notifications and the SignalR hub.

```powershell
powershell -ExecutionPolicy Bypass -File ..\infra\run-all.ps1 -Only api
# then open http://localhost:5080/swagger
```

Or directly: `dotnet run --project FariyadSetu.Api` from this folder.
Tests: `dotnet test` (149 tests).

---

## What exists now (Steps 2 and 3)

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

Still to come: the AI service (Step 4), the SignalR hub (Step 5), dashboard endpoints
(Step 6), chat and notifications (Steps 7–8).

## Endpoints

| Method | Route | Who |
|---|---|---|
| POST | `/api/auth/login` | anyone |
| GET | `/api/auth/me` | officer |
| POST | `/api/tickets` | anyone (the citizen app and the operator console) |
| GET | `/api/tickets/{ticketNo}/status` | **public** — no personal data at all |
| GET | `/api/tickets/{id}` | officer |
| POST | `/api/tickets/{id}/actions` | officer |
| POST | `/api/tickets/{id}/feedback` | citizen |
| GET | `/api/officer/tickets` | officer — scoped to what they may see |
| GET / POST | `/api/triage` | operator |
| GET | `/api/masters/sub-categories`, `/villages`, `/branches` | anyone |
| POST | `/demo/fast-forward` | officer, `DEMO_MODE` only (404 otherwise) |
| POST | `/demo/reset` | officer, `DEMO_MODE` only (404 otherwise) |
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
- **`IComplaintAnalyzer` is the seam for the AI service.** Today `ManualComplaintAnalyzer`
  trusts the sub-category the operator typed (confidence 1.0) or admits it knows nothing
  (0.0, straight to triage). Step 4 replaces it with an HTTP client against `/ai/analyze`;
  the 0.75 confidence rule, the triage queue and the `ai_prediction` row already work.
- **Events are published only after `SaveChanges` succeeds.** `TicketService` queues them and
  flushes after the save, so nobody is ever notified about a change that did not happen.
- **The event bus is not durable.** If the process dies, queued events are gone. Anything
  that must survive a restart is a Hangfire job in PostgreSQL instead.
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

`TestWorld` in `TestDb.cs` builds one district / taluka / GP / village with officers and
routing rules at every level. Add to it rather than building a new fixture.
