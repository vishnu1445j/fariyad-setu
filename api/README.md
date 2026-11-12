# api/ — ASP.NET Core 8 Web API

Port **5080**. The core of the system: tickets, routing, the SLA clock, escalation,
notifications and the SignalR hub.

```powershell
powershell -ExecutionPolicy Bypass -File ..\infra\run-all.ps1 -Only api
# then open http://localhost:5080/swagger
```

Or directly: `dotnet run --project FariyadSetu.Api` from this folder.
Tests: `dotnet test` (101 tests).

---

## What exists now (Step 2)

| | |
|---|---|
| **Schema** | All 17 tables from CLAUDE.md section 5, plus `ticket_sequence`, snake_case, one EF Core migration |
| **Seeder** | Loads everything in `/data` — idempotent, matches rows on their code |
| **Auth** | JWT bearer; the username is the officer code from `officers.csv` |
| **Routing** | Rules table → level + branch → officer by jurisdiction; external → Forwarded; one re-route then the TDO |
| **Status machine** | Explicit transition table; anything else answers **409** |
| **Ticket numbers** | `BTD-YY-NNNNN`, from a row-locked counter |
| **Privacy** | Mobile numbers AES-GCM encrypted, masked to the last 4 digits in every response |

Still to come: the SLA escalation job and `/demo/*` (Step 3), the AI service (Step 4), the
SignalR hub (Step 5), dashboard endpoints (Step 6), chat and notifications (Steps 7–8).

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

## How it is put together

```
Configuration/   reads infra/.env into IConfiguration, builds the connection string
Domain/          entities and enums - no EF or ASP.NET types in here
Data/            AppDbContext (snake_case convention), the CSV reader, the seeder
Services/        the rules: routing, status machine, SLA maths, encryption, ticket numbers
Controllers/     thin - they bind, authorise, call a service and map to a DTO
Dtos/            what crosses the wire; mobile numbers are masked here and only here
Migrations/      EF Core migrations, never hand-edited SQL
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
- **Embeddings are `real[]`**, not pgvector. Cosine similarity happens in the AI service.
- `--seed` re-runs the seeder, `--seed-only` seeds and exits (used by the setup scripts).

## Tests

`dotnet test` — 101 tests, no database needed (EF Core in-memory):

| File | What it protects |
|---|---|
| `StatusMachineTests` | every legal transition, and the illegal ones that must stay illegal |
| `RoutingEngineTests` | GP / taluka / district / external routing, the TDO fallback, re-routing |
| `TicketServiceTests` | create → triage → assign → resolve → reopen, the audit trail, encryption |
| `TicketNumberTests` | `BTD-YY-NNNNN`, uniqueness, the yearly restart |
| `FieldProtectorTests` | encryption, masking, tamper detection, number normalisation |
| `WorkingDayCalculatorTests` | weekends and holidays in the deadline maths |

`TestWorld` in `TestDb.cs` builds one district / taluka / GP / village with officers and
routing rules at every level. Add to it rather than building a new fixture.
