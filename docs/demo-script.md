# Jury demo: 5 minutes, click by click

The acceptance test from CLAUDE.md section 12. Two people: **the citizen** (holds the phone)
and **the presenter** (drives the laptop and talks). Times are cumulative.

The same flow runs unattended with `ai\.venv\Scripts\python.exe infra\demo_rehearsal.py`,
which resets and checks every step. Run it the morning of the demo.

---

## Before the jury walks in (15 minutes earlier)

**Laptop**

1. Plugged in, sleep off, notifications silenced, browser zoom 110%.
2. Start everything in production mode:
   `powershell -ExecutionPolicy Bypass -File .\infra\run-all.ps1 -Prod`
3. Phone access (docs/phone-access.md):
   - internet available: `powershell -ExecutionPolicy Bypass -File .\infra\tunnel.ps1 -SetPublicUrl`,
     then **restart the API** so SMS links use the tunnel address
     (`.\infra\stop-all.ps1`, `.\infra\run-all.ps1 -Prod`; the tunnel window stays open);
   - no internet: the LAN option (`run-all.ps1 -LanHttps`). Push needs internet, so skip
     that part and show the SMS log instead.
4. Real SMS (optional): gateway phone on the same Wi-Fi, app's Local Server on,
   `SMS_PROVIDER=android_gateway` (docs/sms-gateway-setup.md).
5. Run the rehearsal once: `ai\.venv\Scripts\python.exe infra\demo_rehearsal.py`. It must
   end with **ALL PASS**. It also leaves a reset, clean state. If not, see "If something
   goes wrong" below.
6. Press **Reset** once more in the 🎬 demo panel, so the numbering starts at `BTD-26-00301`.
7. Browser tabs, in this order (each tab is its own sign-in):
   - **Tab 1, Officer:** `/login` → `TAL_GP_BOT_01` (Talati, GP Botad-1). Queue is empty.
     Open the 🎬 demo panel and press **મોટું કરો** (Wider) above the SMS & push log.
   - **Tab 2, Operator:** `/login` → `OP_BOT` (inward clerk). The operator console.
   - **Tab 3, DDO:** `/login` → `DDO_BTD`. The dashboard, last 30 days.
   - **Tab 4:** the impact slide.
8. Have `data\samples\photos\proof-water-repaired.jpg` ready to pick (Desktop shortcut).

**Demo phone**

1. Chrome, the app installed from the tunnel address (Add to Home screen), signed in with
   the citizen's **own number** (OTP 123456 in demo mode). Then real SMS can go to it: the
   gateway only texts OTP-verified numbers. The first sign-in asks once for name, taluka,
   village and language: fill them in **before** the demo.
2. Notifications **on**; volume up; screen timeout 5 minutes.
3. Village chosen: **બોટાદ → નમૂના ગામ બોટાદ-૧** (set as the home village in step 1).
4. Mobile data or Wi-Fi on (push needs internet).

---

## The run

### 0:00 Opening (presenter, 20 s)

> "In Botad district, a complaint written on paper or said at a counter can take days just to
> reach the right desk, and nobody tracks the deadline. Fariyad Setu turns every complaint
> (voice, text, paper, phone) into one ticket that routes itself, starts a clock, and
> escalates on its own. Let me show you, starting with a citizen."

### 0:20 Step 1: the citizen speaks (citizen + presenter, 40 s)

**Citizen:** in the app, **hold 🎤** and say clearly:

> "અમારા ગામમાં ત્રણ દિવસથી પાણી નથી આવતું"

then let go.

**Presenter:**
> "No typing, no form. She just speaks Gujarati, like a voice note."

### 1:00 Step 2: the chat answers (30 s)

On the phone (hold it up or mirror it): the bot shows what it heard, then
**💧 પાણી પુરવઠો → પીવાનું પાણી આવતું નથી · તાત્કાલિક P1**.

**Citizen:** taps **✅ સાચું** → **ફરિયાદ મોકલો ➤**.
The bubble arrives: **તમારી ફરિયાદ નં. BTD-26-00301 નોંધાઈ ગઈ છે**. An **SMS** arrives from the
gateway phone, or shows in the 🎬 panel's **SMS & push log** on the laptop.

**Presenter:**
> "The AI understood the subject (drinking water) and marked it P1, because 'three days
> without water' is a safety rule that overrides the model. She has a ticket number and an
> SMS, in Gujarati."

*If no speech key is configured, the app shows a note: "sample transcript". Say: "on the
laptop we run the free speech engine's offline fallback; in production this is Bhashini".*

### 1:30 Step 3: it is already on the right desk (Tab 1, 30 s)

The talati's queue already shows **BTD-26-00301** (it appeared live, no refresh):
water supply branch, **નમૂના ગામ બોટાદ-૧**, due date **2 working days** away, green.
Click it: the recording plays, the transcript, the AI prediction with its confidence, and the timeline.

**Presenter:**
> "Nobody forwarded this. A rules table routed it to the water branch of that village's Gram
> Panchayat with a two-working-day deadline, holidays excluded."

### 2:00 Step 4: a duplicate (Tab 2, operator console, 30 s)

Quick entry: mobile `9898054321`, village
**નમૂના ગામ બોટાદ-૧**, text:

> અમારા ગામમાં ત્રણ દિવસથી પીવાનું પાણી નથી આવતું

"કેવી રીતે આવી" (received by) **ફોન**, then **ફરિયાદ નોંધો** (save). The green card shows **🔗 આની નકલ: BTD-26-00301** (duplicate of).

**Presenter:**
> "A neighbour phoned in the same problem. Instead of a second ticket for the same broken
> pipe, it was linked automatically, and she is a co-applicant who gets the same updates."

### 2:30 Step 5: the clock runs out (back to Tab 1, ticket BTD-26-00301, 45 s)

Open BTD-26-00301 again. In the 🎬 panel: **80% - ચેતવણી** → the ticket turns **amber**;
then **100% - મુદત વીતી (L1)** → **red**. The panel's log shows **L1: ફરિયાદ BTD-26-00301 મુદત
વીતી** sent to the **TDO** (👮), and the citizen's phone gets "સમયમર્યાદા વીતી".

**Presenter:**
> "Two days have passed. We fast-forward the clock, but the escalation you see is the real
> code. At 80% the officer and branch head are warned. At the deadline it escalates to the
> TDO, and three working days later to the DDO. Every step is in an audit trail that cannot
> be edited, not even in the database."

### 3:15 Step 6: resolved, with proof (Tab 1, 45 s)

On BTD-26-00301: **કામ શરૂ કરો** (start work), then **કામ પૂર્ણ - ફોટા સાથે** (resolve with
proof photo): remark *"પાણીની લાઈન રીપેર કરી, પુરવઠો ચાલુ"*, **📷** pick
`proof-water-repaired.jpg`, save.

The phone gets a **push notification** "કામ પૂર્ણ થયું" (plus an SMS). **Citizen:** taps it, so
the chat opens with the proof photo and **👍 / 👎**, and taps **👍 હા, થયું**.

**Presenter:**
> "The citizen sees the proof and confirms. Had she tapped thumbs-down, the complaint would
> reopen automatically with the same deadline. Nobody can close a complaint the citizen says
> isn't fixed."

### 4:00 Step 7: the DDO's view (Tab 3, 45 s)

Click **⟳ Refresh now**. Point at:
- **% within SLA** (the headline);
- the **taluka × category** matrix: Gadhada × water is the darkest cell;
- the **village map**: the Gadhada sample villages are the biggest circles, a **water hotspot**
  (also listed under Recurring hotspots);
- **pendency, worst first**: who is behind;
- the **AI health** card: how much was routed without a human.

Optional: **⬇ Weekly report (PDF)**.

**Presenter:**
> "The DDO doesn't chase files. She sees which desk is late, which village keeps
> complaining about water, and how much of the district is within its deadlines, with a
> weekly report ready to forward. The history here is clearly marked sample data."

### 4:45 Close (Tab 4, 15 s)

The impact slide.

> "Free to run, Gujarati first, and every complaint tracked from the citizen's voice to the
> DDO's dashboard. Thank you."

---

## If something goes wrong

| Problem | Do this, without stopping the story |
|---|---|
| Mic does nothing / "needs HTTPS" | Type the same sentence in the app's text box. The rest is identical |
| No push on the phone | Point at the 🎬 panel's log: "push sent, and here is the SMS fallback" |
| Gateway SMS doesn't arrive | Point at the log row `via android_gateway` or `log`; keep going |
| The ticket isn't in the talati's queue | It went to triage (low confidence): show the operator console's triage queue, pick the first suggestion, and it routes |
| Duplicate not linked | Use exactly the sentence above, same village. Say "here it would be linked" and move on |
| Anything is broken | 🎬 **Reset** (20 s) and restart from step 1, or play the recorded backup video in `docs/` |

## After the demo

Press **Reset**. To stop: `.\infra\stop-all.ps1`, and Ctrl+C in the tunnel window. Remove the
mkcert certificate from the phone if the LAN option was used.
