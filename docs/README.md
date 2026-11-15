# docs/

Project documentation. Most of these files arrive with the step that needs them.

| File | What it is | Added in |
|---|---|---|
| [open-questions.md](open-questions.md) | Everything that needs confirming by the DDO office or the LGD directory, plus the architecture decisions we made ourselves | **Step 1 — exists** |
| `architecture.md` | How api / ai / web / PostgreSQL fit together, the ticket lifecycle, the event flow | Step 2–3 |
| `api.md` | Endpoint reference beyond what Swagger generates | Step 2 |
| [metrics.md](metrics.md) | Classification accuracy, top-3, macro-F1, confusion matrix, duplicate precision, processing time, load test | **Step 9 - exists** |
| [load-test.md](load-test.md) | 200 complaints in a minute: p50 / p95 / p99 (copied into metrics.md) | **Step 9 - exists** |
| [phone-access.md](phone-access.md) | Getting the app onto a real phone over HTTPS (Cloudflare quick tunnel, or mkcert on the LAN) and why the microphone needs it | Step 7 |
| [sms-gateway-setup.md](sms-gateway-setup.md) | Turning a spare Android phone into the SMS gateway | Step 8 |
| [production-channels.md](production-channels.md) | What WhatsApp, Telegram and a DLT government SMS gateway would take, and what they cost | Step 8 |
| [demo-script.md](demo-script.md) | The click-by-click 5-minute jury demo, with what to say at each step; `infra/demo_rehearsal.py` runs and checks it unattended | **Step 9 - exists** |
| [deploy.md](deploy.md) | Azure for Students VM, without Docker: install, systemd, nginx + Let's Encrypt, backups, CI, the monthly credit burn and how to stop the VM | **Step 10 - exists** |
| [free-hosting.md](free-hosting.md) | Free options without Azure: laptop + Cloudflare quick tunnel (default), Tailscale Funnel for a fixed address, Oracle Cloud Always Free VM | **Step 10 - exists** |
| [design-reference.md](design-reference.md) | The team's reference design (Stitch): colours, type, components. The home page, officer login and citizen sign-in follow it | **exists** |
| [spec-gaps.md](spec-gaps.md) | Team build spec vs what is built, and what we keep on purpose | **exists** |

A recorded backup video of the demo also belongs in this folder, in case the live run fails
in front of the jury.

## Writing rules

- Never state anything about Botad — villages, officers, branches, SLA days — as fact unless
  it came from the DDO office or the LGD directory. Everything else is sample data and must
  say so.
- Keep it readable for a student team: short sentences, real commands that can be copied.
