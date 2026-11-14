# Open questions — things only the DDO office (or the LGD directory) can confirm

Everything listed here is currently **placeholder sample data** in `/data`, marked
`is_sample=true` wherever the file format allows it. Nothing here may be presented to the
jury, or to anyone else, as real Botad data.

Status key: ⬜ not asked yet · 🟡 asked, waiting · ✅ confirmed and loaded

Last updated: 2026-11-13 (Step 4)

---

## 1. Jurisdiction — the big one

| # | Question | Why it matters | Status |
|---|---|---|---|
| 1.1 | The **full village list** for Botad district with LGD codes, the Gram Panchayat each village belongs to, and its taluka | Routing picks the officer from the village. Our 24 "Sample Village …" rows are invented placeholders. | ⬜ |
| 1.2 | Village **latitude/longitude** (or permission to geocode the LGD list) | The DDO heat map plots per village. Our coordinates are random points scattered around approximate taluka centres. | ⬜ |
| 1.3 | The **Gram Panchayat list** — how many GPs, and which are group panchayats covering several villages | We assumed 3 GPs per taluka with 2 villages each. Reality will be very different. | ⬜ |
| 1.4 | LGD codes for the district and the 4 talukas | `lgd_code` is empty everywhere. Needed if the data is ever exchanged with a state system. | ⬜ |
| 1.5 | Are there any **nagarpalika / urban** areas inside the district that the DDO does *not* handle? | Those complaints should be routed out, not to a Talati. | ⬜ |

Taluka coordinates currently used (approximate, for the map only):
Botad 22.169/71.666 · Barwala 22.165/71.896 · Gadhada 21.966/71.575 · Ranpur 22.362/71.757.

---

## 2. Branches and officers

| # | Question | Why it matters | Status |
|---|---|---|---|
| 2.1 | The **real branch list** of the District Panchayat and of a Taluka Panchayat, with Gujarati names | `data/masters/branches.csv` has 11 branches we inferred from the SLA table in CLAUDE.md. | ⬜ |
| 2.2 | Which **branch handles which subject** at each level | This is the whole routing table. Our `sla.csv` mapping is a guess. | ⬜ |
| 2.3 | Is the **Talati cum Mantri** really the single point of contact for every Gram Panchayat level subject, or do water/sanitation have their own GP staff? | We assign all GP-level tickets to the Talati. | ⬜ |
| 2.4 | How many officers per branch per taluka, and **who covers when one is on leave** | CLAUDE.md puts leave logic out of scope for the demo, but the real system needs it. | ⬜ |
| 2.5 | Official **designations in Gujarati** for every role | They appear on screen and in messages. | ⬜ |
| 2.6 | Do officers get **individual logins**, or does the branch share one? | Decides whether pendency is per officer or per branch. Built now: individual email + password accounts, self sign-up at `/signup`. | 🟡 |
| 2.8 | **Who approves a new officer account?** Sign-up currently has no approval: anyone with the link can register as TDO or DDO of any area and read its complaints (names masked, mobiles masked, but complaint text visible). Before real use: admin approval, an official-domain email check (`@gujarat.gov.in`), or accounts created by the DDO office only. | Data protection - complaint text can be personal. | ⬜ |
| 2.7 | Which **external organisations** receive forwarded complaints (electricity company, water board, R&B state division…), and the contact point for each | Status `Forwarded` still needs an owner and an SLA. Only "electricity company" is modelled now. | ⬜ |

---

## 3. SLA and escalation

| # | Question | Why it matters | Status |
|---|---|---|---|
| 3.1 | The **official SLA days** per subject — is there a government circular or a citizen charter we should follow? | Every number in `data/sla.csv` is a placeholder from the CLAUDE.md sample matrix. The demo headline KPI is "% within SLA", so these must be defensible. | ⬜ |
| 3.2 | Are SLA days **working days or calendar days**? | We assume working days. | ⬜ |
| 3.3 | Is the **escalation ladder** (50% → 80% → breach → breach+3) the office's real practice, or should it match an existing circular? | Drives the Hangfire job in Step 3. | ⬜ |
| 3.4 | Who exactly is notified at each rung — branch head, TDO, DDO? | Our ladder follows CLAUDE.md section 4. | ⬜ |
| 3.6 | Who is the **"branch head"** warned at 80%? | Not defined in the problem statement. We take it to be whoever holds the same branch one level up (the taluka water officer for a water ticket on a Talati's desk), falling back to the TDO. | ⬜ |
| 3.7 | Should "50% / 80% of the SLA" be measured in **working hours** or on the plain clock? | We use the plain clock between filing and the deadline. Simple and explainable, but a weekend inside the window counts toward the percentage. | ⬜ |
| 3.8 | Does the SLA clock start when the complaint is **filed** or when it is **assigned**? | We start at filing, so time spent in triage counts against the office. | ⬜ |
| 3.5 | Is **7 days** the right window for a citizen to reopen a resolved complaint? | Affects `reopen_count` and the satisfaction KPI. | ⬜ |

---

## 4. Calendar

| # | Question | Why it matters | Status |
|---|---|---|---|
| 4.1 | The **official Gujarat government holiday list for 2026** | `data/masters/holidays_2026.csv` contains only the fixed-date holidays (Republic Day, Gujarat Day, Independence Day, Gandhi Jayanti, Christmas). Every festival holiday — Dhuleti, Ram Navami, Janmashtami, Dussehra, Diwali, Bhai Bij, Eid — moves each year and has deliberately **not** been guessed. | ⬜ |
| 4.2 | Is **Uttarayan 2026** on 14 January, and is it a one-day or two-day holiday? | Currently in the file with `is_confirmed=false`. | ⬜ |
| 4.3 | Are the **2nd and 4th Saturdays** non-working for Panchayat offices, and is every Sunday off? | The working-day calculation in Step 3 needs an exact rule. Right now only Saturdays and Sundays are assumed off. | ⬜ |
| 4.4 | Do **local holidays** differ by taluka? | The `holiday` table would need a jurisdiction column. | ⬜ |

---

## 5. Complaint subjects and language

| # | Question | Why it matters | Status |
|---|---|---|---|
| 5.1 | A sample of **real complaint text** (anonymised) from the inward register or SWAGAT | Our 15 labelled samples are written by the team. Real phrasing is what decides whether the classifier works, and we need a held-out test set (CLAUDE.md section 11). | ⬜ |
| 5.2 | The **top 10 complaint subjects by volume** | Tells us where classification accuracy actually matters. | ⬜ |
| 5.3 | Are the taxonomy's 9 categories and 39 sub-categories the right split? Anything missing? | `data/taxonomy.json`. | ⬜ |
| 5.4 | The **SWAGAT export format** (columns, encoding) | Step 1 of the CSV import path. | ⬜ |
| 5.5 | Local **village nicknames** people use on the phone that differ from the official name | The fuzzy village matcher needs aliases. | ⬜ |

---

## 5b. Things the team must check (not questions for the DDO office)

| # | Item | Why it matters | Status |
|---|---|---|---|
| 5b.1 | **Get a Bhashini or Azure Speech key and make one real call.** | Without it the demo speech engine returns a sample transcript and never listens to the audio. The adapters follow the public docs but have never run. | ⬜ |
| 5b.2 | **Get a Gemini key (free tier) and make one real call.** | The LLM adapter is tested only against mocked HTTP. Check the model id in `GEMINI_MODEL` is one the key can use. | ⬜ |
| 5b.3 | **Install ffmpeg** (`winget install Gyan.FFmpeg`). | Browsers record webm; Bhashini and Azure want WAV. Without ffmpeg, browser audio can only reach the demo transcript. | ⬜ |
| 5b.4 | **Label 100+ anonymised real complaints.** | `docs/metrics.md` is computed on 15 team-written ones; the same team wrote the keywords. | ⬜ |
| 5b.5 | **Decide whether to install LaBSE** (~2.5 GB). | The default embedder links re-tellings with spelling slips, not paraphrases. | ⬜ |

## 6. Process and policy

| # | Question | Why it matters | Status |
|---|---|---|---|
| 6.8 | When an original complaint is **resolved**, should its linked duplicates close with it? | Today a copy keeps its own status. Closing them together needs a rule for who confirms each citizen's satisfaction. | ⬜ |
| 6.9 | Is a **resolved** complaint that recurs within 30 days a duplicate, or new work? | We treat it as new work - linking it to a finished ticket would hide it. | ⬜ |
| 6.1 | Can an officer really **re-route once** before it goes to the TDO, or is re-routing free? | Implemented as "one re-route, then TDO". | ⬜ |
| 6.2 | Is a **proof photo mandatory** to resolve a complaint? | We make it optional but prompt for it. | ⬜ |
| 6.3 | What **personal data** may be shown to officers — full mobile number, or masked? | We encrypt mobiles and mask to the last 4 digits everywhere. Confirm this is acceptable. | ⬜ |
| 6.4 | **Retention**: how long are complaints and attachments kept? | Nothing is deleted today. | ⬜ |
| 6.5 | Who may see the **public status page**, and what may it show? | Currently: timeline only, no personal data. | ⬜ |
| 6.6 | Is there an existing **grievance number series** we must match, instead of `BTD-YY-NNNNN`? | Ticket numbering is in Step 2. | ⬜ |
| 6.8 | Which **dashboard numbers** does the DDO report upward, and how are they defined there? We use "% within SLA" = disposed on time + pending still in time, of all complaints with a deadline (`api/README.md`). If the state portal defines it differently, we should match it. | Headline KPI in Step 6. | ⬜ |
| 6.9 | Does the weekly report have a **fixed format** (a CM-dashboard or SWAGAT review sheet) the office must submit? | The PDF layout is our own. | ⬜ |
| 6.10 | **Citizen sign-in outside the demo**: is an SMS OTP acceptable to the office (cost per SMS on the government DLT gateway), or should citizens also be able to file at the GP office without a phone? | Step 7 uses OTP; DEMO_MODE uses the fixed code 123456. | ⬜ |
| 6.11 | **Officers' real mobile numbers**, and whether officers agree to get SMS for new work, the 80% warning and escalations (L1 TDO, L2 DDO) | Officer SMS go only to the log until real numbers are confirmed. | ⬜ |
| 6.7 | For production messaging: does the office have a **DLT-registered SMS sender ID**, or an approved WhatsApp Business account? | The demo uses an Android phone gateway; production needs one of these. | ⬜ |

---

## 7. Decisions we made ourselves (not questions — just so they are written down)

| Decision | Reason |
|---|---|
| **No Docker.** PostgreSQL 18 runs as a Windows service; `infra/db-setup.ps1` creates the database. | The demo laptop has limited disk and no WSL2; native install is lighter and starts faster. |
| **No Redis.** Events travel on an in-process `System.Threading.Channels` bus inside the API; durable retries are Hangfire jobs in PostgreSQL. | Redis has no supported native Windows build, and Hangfire already needs PostgreSQL. |
| **No pgvector.** Embeddings are stored as `real[]`; cosine similarity is computed in the AI service over candidates pre-filtered by SQL (same village + sub-category + last 30 days). | pgvector has no Windows binary and needs an MSVC build. At district scale the SQL pre-filter leaves only a handful of rows. |
| **Sample village names are visibly fake** ("નમૂના ગામ બોટાદ-૧"). | CLAUDE.md forbids presenting invented villages as real data. Replacing them is question 1.1. |
| **Officer phone numbers are fake** (`99999xxxxx`) and emails use `example.com`. | No real contact details in the repo. |
| **Festival holidays are omitted rather than guessed.** | A wrong holiday silently shifts every SLA due date. See 4.1. |
| **PDF via QuestPDF (Community licence), Excel via ClosedXML (MIT).** | Both free and native .NET. QuestPDF's Community licence is free for organisations under USD 1M annual revenue - a government office using it in production should confirm it qualifies, or switch library. |
| **Officer self sign-up with email + password, no approval, no email sent** (2026-11-14). | Chosen by the team for the demo: simple and free (no mail server). The risk is written down as question 2.8. |
| **Map tiles from the public OpenStreetMap server.** | Free and no key; fine for a demo. Production traffic should use a self-hosted or paid tile source, per OSM's tile usage policy. |
