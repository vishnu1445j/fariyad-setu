# infra/

Local setup and process control. There is no Docker in this project — PostgreSQL runs as
a Windows service and each application service runs in its own terminal.

## Scripts

| Script | What it does |
|---|---|
| `gen-vapid.ps1` | Generates the VAPID key pair for Web Push into `infra/.env` (never replaces existing keys without `-Force`). |
| `gen-secrets.ps1` | Creates `infra/.env` from `.env.example` and fills the blank `DB_PASSWORD`, `JWT_SECRET` and `ENCRYPTION_KEY`. Never overwrites a value that is already set. |
| `db-setup.ps1` | Creates the `fariyad` role and database in the local PostgreSQL, then proves the login works. Safe to re-run. |
| `run-all.ps1` | Checks PostgreSQL, then starts api / ai / web in separate windows. Skips services that have not been built yet. `-Only api,ai` starts a subset. `-LanHttps` serves the web app over HTTPS on the Wi-Fi (after `lan-https.ps1`). `-Prod` builds and serves the production web app - use it with `tunnel.ps1`. |
| `demo_rehearsal.py` | Runs the whole 5-minute jury demo through the API from a reset and checks what the jury should see at every step. `--runs 2` for back-to-back. Run with `ai\.venv\Scripts\python.exe`. |
| `load-test.ps1` / `load_test.py` | 200 complaints in 60 s (open loop), p50/p95/p99 into `docs/load-test.md` and `docs/metrics.md`, then a demo reset. |
| `linux/` | The server side (docs/deploy.md): `fariyad-api/ai/web.service` (systemd), `gen-secrets.sh` (secrets + VAPID keys + a private officer password), `deploy.sh` (build + restart), `backup.sh` (nightly `pg_dump` + uploads, 14 days). |
| `nginx/fariyad-setu.conf` | nginx in front of the web app on the server; certbot adds HTTPS to it. |
| `tunnel.ps1` | Cloudflare quick tunnel to port 3000: prints a free `https://….trycloudflare.com` address for the phone (needs internet and `cloudflared`). `-SetPublicUrl` also writes it into `PUBLIC_BASE_URL`. See `docs/phone-access.md`. |
| `lan-https.ps1` | mkcert certificate for the laptop's Wi-Fi IP, for HTTPS with no internet, plus `certs/rootCA-for-phone.crt` to install on the phone. Files in `infra/certs/` (git-ignored). See `docs/phone-access.md`. |
| `stop-all.ps1` | Stops what `run-all.ps1` started, then waits until the ports are actually free and fails loudly if they are not. `-Force` also kills anything still holding 5080 / 8000 / 3000. |
| `_lib.ps1` | Shared helpers — `.env` parsing, locating `psql.exe`, the reachability check. Dot-sourced by the others, not run directly. |

Later steps add `gen-vapid.ps1` (Web Push keys, Step 8), `tunnel.ps1` and `lan-https.ps1`
(HTTPS for a phone, Step 7).

**If a restart seems to change nothing**, an old build is probably still holding the port.
`stop-all.ps1` now waits for the port to free and exits non-zero if it cannot, but a service
started by hand outside these scripts can still linger - check with:

```powershell
Get-Process -Name "FariyadSetu*"
```

## First run

```powershell
powershell -ExecutionPolicy Bypass -File .\infra\gen-secrets.ps1
# then paste the postgres superuser password into POSTGRES_ADMIN_PASSWORD in infra\.env
powershell -ExecutionPolicy Bypass -File .\infra\db-setup.ps1
powershell -ExecutionPolicy Bypass -File .\infra\run-all.ps1
```

## infra/.env

Never committed — `.gitignore` excludes it and allows only `.env.example`. Both the API and
the AI service read it. When you add a variable, add it to `.env.example` too, with a comment
and an empty value, and mention it in `CLAUDE.md` section 9.

The golden rule: with every API key blank and `DEMO_MODE=true`, the whole demo must still
run. Speech-to-text falls back to the sample transcripts, classification falls back to the
keyword rules, SMS goes to the log provider, and push is skipped if the VAPID keys are empty.

## Ports

| Service | Port |
|---|---|
| web (Next.js) | 3000 |
| api (ASP.NET Core) | 5080 |
| ai (FastAPI, internal only) | 8000 |
| postgres | 5432 |

## PostgreSQL as a service

```powershell
Get-Service postgresql-x64-18
Start-Service postgresql-x64-18
Stop-Service postgresql-x64-18
```

`psql.exe` is not added to PATH by the installer, and the install folder is wherever you
pointed it — on the demo machine that is `D:\postgresql`, not Program Files.
`setup-windows.ps1` adds it to your user PATH, and `_lib.ps1` finds it by asking the running
service where its binaries live, so neither depends on a guessed path.

## nginx/

Empty for now. Reverse-proxy configuration for the optional Azure VM deployment in Step 10.
