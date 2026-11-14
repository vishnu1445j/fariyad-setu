# -*- coding: utf-8 -*-
"""
Load test (PROMPTS.md Step 9): files N complaints in a fixed time against the running API and
reports latency percentiles. Writes docs/load-test.md, which ai/scripts/evaluate.py copies
into docs/metrics.md.

    ai\\.venv\\Scripts\\python.exe infra\\load_test.py              # 200 complaints in 60 s
    ai\\.venv\\Scripts\\python.exe infra\\load_test.py --count 50 --seconds 20

Or through infra\\load-test.ps1, which also resets the demo data afterwards.

How it works
  - Requests start on a fixed schedule (open loop): complaint i is sent at i * seconds/count,
    whether or not earlier ones have answered. A closed loop (wait, then send the next) hides
    a slow server by slowing the test down with it.
  - Each one goes through the whole pipeline the operator console uses: POST /api/tickets
    with no sub-category, so the AI service classifies it, the village is resolved, the
    duplicate check runs, routing assigns an officer, the SLA clock starts, and notifications
    are queued. Measured from the client, so this is the true end-to-end processing time.
  - Texts are the team's sample complaints (data/samples/text), villages are the sample
    masters, and every complaint uses a different made-up number: the 5-per-day limit is
    per number. SMS stay in the log provider unless a number was OTP-verified, and none are.

It files real rows - run /demo/reset afterwards (load-test.ps1 does).
"""
from __future__ import annotations

import argparse
import asyncio
import csv
import json
import random
import statistics
import sys
import time
from datetime import datetime, timezone
from pathlib import Path

import httpx

ROOT = Path(__file__).resolve().parents[1]
API = "http://127.0.0.1:5080"


def percentile(values: list[float], p: float) -> float:
    if not values:
        return float("nan")
    ordered = sorted(values)
    k = (len(ordered) - 1) * p / 100
    lo, hi = int(k), min(int(k) + 1, len(ordered) - 1)
    return ordered[lo] + (ordered[hi] - ordered[lo]) * (k - lo)


def load_texts() -> list[str]:
    texts = []
    for f in sorted((ROOT / "data" / "samples" / "text").glob("*.jsonl")):
        for line in f.read_text(encoding="utf-8").splitlines():
            if line.strip():
                texts.append(json.loads(line)["text"])
    return texts


def load_villages() -> list[str]:
    path = ROOT / "data" / "masters" / "jurisdictions.csv"
    with path.open(encoding="utf-8") as fh:
        return [row["code"] for row in csv.DictReader(fh) if row.get("level") == "Village"]


async def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--count", type=int, default=200)
    parser.add_argument("--seconds", type=float, default=60)
    parser.add_argument("--user", default="OP_BOT", help="operator who files them")
    parser.add_argument("--password", default="demo1234")
    parser.add_argument("--no-write", action="store_true", help="print only, do not write docs/load-test.md")
    args = parser.parse_args()

    texts, villages = load_texts(), load_villages()
    rng = random.Random(42)

    async with httpx.AsyncClient(base_url=API, timeout=120) as client:
        login = await client.post("/api/auth/login", json={"username": args.user, "password": args.password})
        login.raise_for_status()
        headers = {"Authorization": f"Bearer {login.json()['token']}"}

        health = (await client.get("/health")).json()
        results: list[tuple[int, float, str]] = []     # (status, seconds, ticket status or error)

        async def one(i: int) -> None:
            await asyncio.sleep(i * args.seconds / args.count)
            body = {
                "text": rng.choice(texts),
                # 60xxxxxxxx: made up, and a different number every time.
                "mobile": f"60{i:08d}",
                "villageCode": rng.choice(villages),
                "channel": "Phone",
            }
            started = time.perf_counter()
            try:
                r = await client.post("/api/tickets", json=body, headers=headers)
                elapsed = time.perf_counter() - started
                results.append((r.status_code, elapsed, r.json().get("status", "") if r.status_code < 300 else r.text[:120]))
            except Exception as ex:  # noqa: BLE001 - every failure is a result here
                results.append((0, time.perf_counter() - started, type(ex).__name__))

        wall = time.perf_counter()
        await asyncio.gather(*(one(i) for i in range(args.count)))
        wall = time.perf_counter() - wall

    ok = [s for code, s, _ in results if 200 <= code < 300]
    failed = [(code, note) for code, _, note in results if not 200 <= code < 300]
    statuses: dict[str, int] = {}
    for code, _, note in results:
        if 200 <= code < 300:
            statuses[note] = statuses.get(note, 0) + 1

    ms = lambda s: f"{s * 1000:.0f} ms"  # noqa: E731
    summary = {
        "count": args.count, "seconds": args.seconds, "wall": wall, "ok": len(ok), "failed": len(failed),
        "p50": percentile(ok, 50), "p95": percentile(ok, 95), "p99": percentile(ok, 99),
        "max": max(ok) if ok else float("nan"), "mean": statistics.mean(ok) if ok else float("nan"),
    }
    print(f"{len(ok)}/{args.count} ok in {wall:.1f} s  p50 {ms(summary['p50'])}  p95 {ms(summary['p95'])}  "
          f"p99 {ms(summary['p99'])}  max {ms(summary['max'])}")
    for code, note in failed[:10]:
        print(f"  FAILED {code}: {note}")

    if args.no_write:
        return 0 if not failed else 1

    engines = health.get("ai", health) if isinstance(health, dict) else {}
    lines = [
        "# Load test",
        "",
        f"Run by `infra/load_test.py` on {datetime.now(timezone.utc).astimezone().strftime('%Y-%m-%d %H:%M')} "
        "(the demo laptop, everything local: PostgreSQL, API, AI service).",
        "",
        "## Complaints under load",
        "",
        f"{args.count} complaints sent at a steady rate over {args.seconds:.0f} s "
        f"({args.count / args.seconds:.1f} per second), each through the full pipeline: AI classification, "
        "village match, duplicate check, routing, SLA clock, notifications queued.",
        "",
        "| | |",
        "|---|---|",
        f"| Succeeded | {len(ok)} of {args.count} |",
        f"| Failed | {len(failed)} |",
        f"| Finished in | {wall:.1f} s |",
        f"| Median (p50) | {ms(summary['p50'])} |",
        f"| **p95** | **{ms(summary['p95'])}** |",
        f"| p99 | {ms(summary['p99'])} |",
        f"| Slowest | {ms(summary['max'])} |",
        f"| Mean = average processing time per complaint, end to end | {ms(summary['mean'])} |",
        "",
        "Outcome of the successful ones: " + ", ".join(f"{k} {v}" for k, v in sorted(statuses.items())) + ".",
        "",
        "Measured from the client, so it includes everything a complaint costs the server. It runs "
        "with the classifier and embedder in their current mode (keyword rules and hashed n-grams "
        "when no LLM key is set); an LLM call would add roughly 1-3 s per complaint, which is "
        "network time at the provider, not load on the laptop.",
        "",
    ]
    if failed:
        lines += ["Failures:", ""] + [f"- {code}: {note}" for code, note in failed[:20]] + [""]
    out = ROOT / "docs" / "load-test.md"
    out.write_text("\n".join(lines), encoding="utf-8")
    print(f"Wrote {out}")
    return 0 if not failed else 1


if __name__ == "__main__":
    sys.exit(asyncio.run(main()))
