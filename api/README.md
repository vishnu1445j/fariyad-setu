# api/ — ASP.NET Core 8 Web API

Port **5080**. The core of the system: tickets, routing, the SLA clock, escalation,
notifications and the SignalR hub.

**Not built yet — this folder is filled in Step 2 of `PROMPTS.md`.**

## What goes here

| Step | What is added |
|---|---|
| Step 2 | EF Core entities and the initial migration, the seeder that loads `/data`, JWT auth with demo users, ticket endpoints, the routing engine and the status transition table |
| Step 3 | Working-day SLA maths, the Hangfire escalation job, the in-process event bus, `/demo/fast-forward` and `/demo/reset` |
| Step 4 | Calls out to the AI service — classify, transcribe, find duplicates |
| Step 5 | The SignalR hub for live officer queue updates |
| Step 6 | Dashboard endpoints backed by materialised views, PDF and Excel export |
| Step 7 | Chat message endpoints for the citizen PWA |
| Step 8 | Web Push, the SMS provider interface and the notification service |

## Conventions once it exists

- `snake_case` table and column names, EF Core migrations only — never hand-edited SQL.
- Mobile numbers are encrypted at column level and masked to the last 4 digits in every
  response that an officer or a dashboard can see.
- Every status change writes an append-only `ticket_event` row.
- Illegal status transitions return **409**, decided by an explicit transition table.
- Configuration comes from `infra/.env` — no secrets in `appsettings.json`.
- Tests are xUnit: routing, working-day maths, status transitions, escalation thresholds,
  ticket number format, mobile masking.

Run it with `infra\run-all.ps1`, or directly with `dotnet run` from this folder.
