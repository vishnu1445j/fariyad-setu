# Load test

Run by `infra/load_test.py` on 2026-11-14 11:12 (the demo laptop, everything local: PostgreSQL, API, AI service).

## Complaints under load

200 complaints sent at a steady rate over 60 s (3.3 per second), each through the full pipeline: AI classification, village match, duplicate check, routing, SLA clock, notifications queued.

| | |
|---|---|
| Succeeded | 200 of 200 |
| Failed | 0 |
| Finished in | 59.8 s |
| Median (p50) | 79 ms |
| **p95** | **112 ms** |
| p99 | 134 ms |
| Slowest | 136 ms |
| Mean = average processing time per complaint, end to end | 76 ms |

Outcome of the successful ones: Assigned 161, Forwarded 12, Triage 27.

Measured from the client, so it includes everything a complaint costs the server. It runs with the classifier and embedder in their current mode (keyword rules and hashed n-grams when no LLM key is set); an LLM call would add roughly 1-3 s per complaint, which is network time at the provider, not load on the laptop.
