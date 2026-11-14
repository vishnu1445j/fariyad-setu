# Team build spec vs what is built

The team's build spec ("SFIC PS000190 – Botad Grievance Portal: Claude Code Build Spec",
Hardik, 2026-11-14) describes the portal as a Next.js-only app with Prisma and MySQL. **Decision
(2026-11-14): keep the working stack** (ASP.NET Core API + Python AI service + PostgreSQL +
Next.js, as in `CLAUDE.md`) and add what the spec adds, stage by stage. This file tracks it.

## Done

| Spec item | Where | Notes |
|---|---|---|
| No officer self sign-up; the DDO creates accounts | `/admin/officers`, `api/admin/officers` | Temporary password shown once |
| First login forces a password change | `/change-password` | The API refuses everything else until then |
| 5 failed attempts lock the account for 15 min; admin can unlock | `AuthController.Login` | HTTP 423; unlock / reset / disable / enable on `/admin/officers` |
| Officer login with email (or ID) + password | `/login` | Sample officers: code + `demo1234`; no demo users shown |
| Landing page `/` with public stats | `web/app/page.tsx` | Stat cards (count-up once), on-time meter, taluka bars, category bars, 12-week trend, recently resolved, top talukas, how it works, footer |
| `GET /api/public/stats`, aggregates only, cached 5 min | `PublicController`, `PublicStats.cs` | Tested: no names, villages, officers or ticket numbers in the answer |
| Colours, icons | `globals.css`, Lucide | Brand `#1E3A8A`, accent `#F59E0B`, surface `#F8FAFC`; Lucide icons on the landing page |
| Citizen OTP: 6 digits, 5 min, 5 tries, resend after 30 s, SMS gateway | already built (Step 7/8) | |
| Status timeline + deadline countdown, escalation job every 15 min | already built (Steps 3, 5, 7) | |
| Reports (PDF / Excel), AI review queue (low confidence) | already built (Step 6 dashboard exports; operator triage) | |

## Done in stages 3-5

| Spec item | Where | Notes |
|---|---|---|
| Routes `/citizen/login`, `/citizen/signup`, `/citizen/dashboard`, `/citizen/complaints/new`, `/citizen/complaints/[id]`, `/officer/login`, `/officer/dashboard`, `/officer/complaints/[id]`, `/admin/reports` | `web/next.config.ts` redirects; `/officer/dashboard` page | Mapped onto the existing screens; the old paths keep working for the demo script |
| Citizen sign-up: full name, taluka, village, preferred language; no ID number | `/citizen` (asked once after the first OTP), `PUT /api/citizen/me` | The home village starts the new-complaint screen |
| A citizen opening an officer URL is redirected; the API answers 403 | `AppShell`, `/officer/dashboard` | Checked: `/api/triage` and `/api/admin/officers` answer 403 to a citizen token |
| Lucide icons instead of emoji | citizen app, officer queue and ticket, operator console, dashboard, demo panel | `components/CategoryIcon.tsx`; message templates (SMS/push text) keep their 👍 / 👎 wording as CLAUDE.md specifies |
| Audit log of logins and key actions | `/admin/audit`, `audit_entry` table (append-only trigger) | Sign-ins, wrong passwords, locks, password and account changes, merged with re-route / status change / escalation / resolve / reopen from `ticket_event` |

## Still to do

| Spec item | Plan |
|---|---|
| Officer workload bars and reassign for the TDO / department head | Partly in the DDO dashboard (branch/officer pendency); a TDO reassign screen is next |
| An officer opening the citizen app is redirected to their dashboard | Left out on purpose for now: on the demo laptop the same browser opens both; the API already keeps them apart |
| Lighthouse accessibility >= 90 on `/`, keyboard-only check of every screen | To run before the demo |
| Optional: officer OTP second step; dark mode | After the core flows |

## Kept on purpose (spec differs)

| Spec says | We keep | Why |
|---|---|---|
| Next.js-only, Prisma, MySQL | ASP.NET + Python + PostgreSQL | Working, tested, demo-rehearsed stack (CLAUDE.md section 3) |
| bcrypt / Argon2 | PBKDF2 (100k iterations, ASP.NET built-in style) | Standard and already in use; no new package |
| JWT 15 min + refresh cookie | 12 h officer token in session storage | Simpler for the demo; refresh tokens are a production item |
| Status values submitted / assigned / in_progress / resolved / closed / escalated | CLAUDE.md state machine (New, Triage, Assigned, InProgress, WaitingForCitizen, Resolved, Closed, Reopened, Forwarded); escalation is a level, not a status | The SLA engine, tests and SMS templates are built on it |
| Roles field_officer / dept_head / tdo / ddo_admin | talati / branch_officer / tdo / ddo / operator / admin | Matches the real Panchayat structure in CLAUDE.md |
| Noto Sans Gujarati + Inter as web fonts | System fonts (Noto Sans Gujarati / Nirmala UI first) | The demo must work offline; a web-font download would break that |
