# -*- coding: utf-8 -*-
"""
Automated rehearsal of the 5-minute jury demo (CLAUDE.md section 12, docs/demo-script.md).

    ai\\.venv\\Scripts\\python.exe infra\\demo_rehearsal.py            # one run
    ai\\.venv\\Scripts\\python.exe infra\\demo_rehearsal.py --runs 2   # Step 9: twice in a row

Each run starts with POST /demo/reset and then does, through the same API the screens use,
exactly what the presenter does - and checks what the jury is supposed to see at every step.
It prints PASS / FAIL per check and exits non-zero on any failure.

What it cannot do is hold a real phone: the voice is sent as a recording to the same
endpoints the app uses, and "the push pops up" is checked as "the push was accepted by the
push service" (only if the demo phone has notifications on). Rehearse those two by hand.
"""
from __future__ import annotations

import argparse
import sys
import time
from pathlib import Path

import httpx

ROOT = Path(__file__).resolve().parents[1]
API = "http://127.0.0.1:5080"
PASSWORD = "demo1234"

VILLAGE = "GP-BOT-01-V1"                    # નમૂના ગામ બોટાદ-૧ - the demo village, kept empty by the reset
CITIZEN = "9898012345"                      # the presenter's phone in the rehearsal (made up)
NEIGHBOUR = "9898054321"                    # the second complainant (made up)
SPOKEN = "અમારા ગામમાં ત્રણ દિવસથી પાણી નથી આવતું"
SECOND = "અમારા ગામમાં ત્રણ દિવસથી પીવાનું પાણી નથી આવતું"
PHOTO = ROOT / "data" / "samples" / "photos" / "proof-water-repaired.jpg"


class Rehearsal:
    def __init__(self, client: httpx.Client):
        self.c = client
        self.failures: list[str] = []

    def check(self, ok: bool, what: str, detail: str = "") -> bool:
        print(f"  {'PASS' if ok else 'FAIL'}  {what}{('  - ' + detail) if detail else ''}")
        if not ok:
            self.failures.append(what)
        return ok

    def officer(self, code: str) -> dict:
        r = self.c.post("/api/auth/login", json={"username": code, "password": PASSWORD})
        r.raise_for_status()
        return {"Authorization": f"Bearer {r.json()['token']}"}

    def citizen(self, mobile: str) -> dict:
        self.c.post("/api/citizen/otp/request", json={"mobile": mobile})
        r = self.c.post("/api/citizen/otp/verify", json={"mobile": mobile, "otp": "123456"})
        r.raise_for_status()
        return {"Authorization": f"Bearer {r.json()['token']}"}

    def log(self, ddo: dict, ticket_no: str) -> list[dict]:
        rows = self.c.get("/demo/notifications", params={"take": 200, "includeChat": "true"}, headers=ddo).json()
        return [n for n in rows if n["ticketNo"] == ticket_no]

    def queue_item(self, headers: dict, ticket_no: str) -> dict | None:
        rows = self.c.get("/api/officer/tickets", headers=headers).json()
        return next((t for t in rows if t["ticketNo"] == ticket_no), None)

    # ------------------------------------------------------------------ the script

    def run(self) -> None:
        ddo = self.officer("DDO_BTD")

        print("0. Reset")
        t0 = time.perf_counter()
        r = self.c.post("/demo/reset", headers=ddo, timeout=180)
        self.check(r.status_code == 200, "one-click reset", f"{time.perf_counter() - t0:.0f} s - {r.json().get('message', r.text)[:90]}")
        talati = self.officer("TAL_GP_BOT_01")
        self.check(len(self.c.get("/api/officer/tickets", headers=talati).json()) == 0, "the demo talati's queue starts empty")

        print("1-2. The citizen speaks; the chat shows the transcript, the subject and the ticket number")
        me = self.citizen(CITIZEN)
        audio = ("voice.webm", b"rehearsal-recording", "audio/webm")
        tr = self.c.post("/api/speech/transcribe", files={"audio": audio}, headers=me).json()
        self.check(tr.get("textGu") == SPOKEN, "transcript", tr.get("textGu", "")[:60] + (" (demo transcript)" if tr.get("isDemo") else ""))
        pv = self.c.post("/api/citizen/analyze", json={"text": tr["textGu"], "villageCode": VILLAGE}, headers=me).json()
        self.check(pv.get("subCategoryCode") == "water_no_supply" and pv.get("priority") == "P1",
                   "detected 'પાણી → સપ્લાય નથી, P1'", f"{pv.get('categoryNameGu')} → {pv.get('subCategoryNameGu')}, {pv.get('priority')}")
        filed = self.c.post("/api/citizen/tickets", headers=me, files={"audio": audio},
                            data={"text": tr["textGu"], "villageCode": VILLAGE, "clientRef": f"rehearsal-{time.time_ns()}"}).json()
        ticket = filed["ticket"]
        no = ticket["ticketNo"]
        self.check(no.endswith("00301"), "first demo ticket number", no)
        bot = [m for m in filed["messages"] if m["direction"] == "Outbound"]
        self.check(any(no in (m["bodyGu"] or "") for m in bot), "ticket-number bubble in the chat")
        time.sleep(2)
        sms = [n for n in self.log(ddo, no) if n["channel"] == "Sms" and n["templateKey"] == "ticket_registered"]
        self.check(bool(sms) and sms[0]["status"] == "Sent", "registration SMS", f"via {sms[0]['provider']}" if sms else "none")

        print("3. Officer app: in the water queue for that village, 2-day deadline")
        item = self.queue_item(talati, no)
        self.check(item is not None, "in the talati's queue (TAL_GP_BOT_01)")
        if item is None:
            return
        detail = self.c.get(f"/api/tickets/{item['id']}", headers=talati).json()
        self.check("પાણી" in (detail.get("branchNameGu") or ""), "water supply branch", detail.get("branchNameGu", ""))
        self.check(detail.get("slaDays") == 2 and detail.get("dueAt") is not None, "2 working-day deadline", str(detail.get("dueAt")))
        self.check(any(a["kind"] == "Audio" for a in detail.get("attachments", [])), "the recording is attached for the officer")

        print("4. A second similar complaint from the same village is linked as a duplicate")
        op = self.officer("OP_BOT")
        second = self.c.post("/api/tickets", headers=op, json={
            "text": SECOND, "mobile": NEIGHBOUR, "villageCode": VILLAGE, "channel": "Phone"}).json()
        self.check(second.get("duplicateOfTicketNo") == no, "auto-linked duplicate",
                   f"{second.get('ticketNo')} → {second.get('duplicateOfTicketNo')}")

        print("5. Fast-forward: amber, then red; the TDO is told")
        for pct, stage, colour in ((80, "Warning80", "amber"), (100, "BreachedL1", "red")):
            ff = self.c.post("/demo/fast-forward", headers=talati, json={"ticketNo": no, "percent": pct, "workingDaysPastDeadline": 0}).json()
            self.check(ff.get("slaStage") == stage and ff.get("dueState") == colour, f"{pct}% → {colour}", f"{ff.get('slaStage')} / {ff.get('dueState')}")
        time.sleep(2)
        rows = self.log(ddo, no)
        tdo = [n for n in rows if n["templateKey"] == "escalation_l1_tdo"]
        self.check(bool(tdo) and tdo[0]["status"] == "Sent", "escalation alert to the TDO", (tdo[0]["bodyGu"] or "")[:50] if tdo else "none")
        self.check(any(n["templateKey"] == "deadline_passed" for n in rows), "the citizen is told the deadline passed")

        print("6. The officer resolves with a proof photo; the citizen is told and taps 👍")
        self.c.post(f"/api/tickets/{item['id']}/actions", headers=talati, json={"action": "start"}).raise_for_status()
        up = self.c.post(f"/api/tickets/{item['id']}/attachments", headers=talati,
                         files={"file": (PHOTO.name, PHOTO.read_bytes(), "image/jpeg")}, data={"kind": "ProofPhoto"})
        self.check(up.status_code in (200, 201), "proof photo uploaded")
        res = self.c.post(f"/api/tickets/{item['id']}/actions", headers=talati,
                          json={"action": "resolve", "remark": "પાણીની લાઈન રીપેર કરી, પુરવઠો ચાલુ"})
        self.check(res.status_code == 200 and res.json().get("status") == "Resolved", "resolved")
        time.sleep(2)
        told = [n for n in self.log(ddo, no) if n["templateKey"] == "resolved"]
        kinds = sorted({n["channel"] for n in told})
        self.check("Sms" in kinds and "Chat" in kinds, "citizen told by chat + SMS" + (" + push" if "Push" in kinds else ""), ", ".join(kinds))
        mine = self.c.get(f"/api/citizen/tickets/{no}", headers=me).json()
        self.check(mine["ticket"]["canGiveFeedback"], "👍 / 👎 offered in the chat")
        self.check(any(a["kind"] == "ProofPhoto" for a in mine["attachments"]), "the citizen can see the proof photo")
        fb = self.c.post(f"/api/citizen/tickets/{no}/feedback", headers=me, json={"isSatisfied": True})
        self.check(fb.status_code == 200 and fb.json()["ticket"]["satisfied"] is True, "👍 recorded")

        print("7. DDO dashboard: % within SLA, taluka × category, the water hotspot")
        self.c.post("/api/dashboard/refresh", headers=ddo)
        d = self.c.get("/api/dashboard", headers=ddo).json()
        k = d["kpis"]
        self.check(k["withinSlaPct"] is not None, "% within SLA headline", f"{k['withinSlaPct']}% of {k['received']} received")
        water = [c for c in d["matrix"]["cells"] if c["categoryCode"] == "water" and c["total"] > 0]
        self.check(len(water) >= 3, "taluka × category matrix has water in several talukas", f"{len(water)} talukas")
        hot = [h for h in d["hotspots"] if h["categoryCode"] == "water"]
        self.check(bool(hot), "water hotspot", f"{hot[0]['villageNameGu']} ×{hot[0]['complaints']}" if hot else "none")
        self.check(len(d["heatmap"]) >= 20, "village heat map", f"{len(d['heatmap'])} villages")
        pdf = self.c.get("/api/dashboard/report.pdf", headers=ddo)
        self.check(pdf.status_code == 200 and pdf.content[:5] == b"%PDF-", "weekly PDF downloads")

        print("+ Public status page")
        st = self.c.get(f"/api/tickets/{no}/status")
        self.check(st.status_code == 200 and CITIZEN[-4:] not in st.text, "status page, no personal data", st.json().get("statusGu", ""))


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--runs", type=int, default=1)
    args = parser.parse_args()

    total_failures = 0
    with httpx.Client(base_url=API, timeout=60) as client:
        for run in range(1, args.runs + 1):
            print(f"\n=== Rehearsal {run} of {args.runs} ===")
            r = Rehearsal(client)
            started = time.perf_counter()
            try:
                r.run()
            except Exception as ex:  # noqa: BLE001 - a crash is a failed rehearsal, reported as such
                r.failures.append(f"crashed: {type(ex).__name__}: {ex}")
                print(f"  FAIL  crashed: {type(ex).__name__}: {ex}")
            print(f"=== Rehearsal {run}: {'ALL PASS' if not r.failures else str(len(r.failures)) + ' FAILED'} "
                  f"in {time.perf_counter() - started:.0f} s ===")
            total_failures += len(r.failures)
    return 0 if total_failures == 0 else 1


if __name__ == "__main__":
    sys.exit(main())
