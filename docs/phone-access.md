# Opening the citizen app on a phone

The citizen app (`/citizen`) runs on the laptop. A phone on the same Wi-Fi *can* open
`http://<laptop-ip>:3000/citizen`, but then **the microphone does not work**, and neither does
the offline mode or (Step 8) push notifications. This page explains why, and the two free ways
around it.

## Why HTTPS is required

Browsers only give a page the microphone (`getUserMedia`), a service worker (offline mode,
"install app") and Web Push when the page is a **secure context**: loaded over `https://`, or
from the device's own `localhost`.

- On the laptop, `http://localhost:3000` counts as secure, so everything works there.
- On the phone, `http://192.168.1.23:3000` is plain HTTP from another machine. It is **not** a
  secure context, and Chrome hides `navigator.mediaDevices` entirely. The app then shows
  "the microphone is not available here (needs HTTPS)", and typing still works.

So the phone needs an `https://` address for the laptop. There are two options:

| | A. Cloudflare quick tunnel | B. mkcert on the LAN |
|---|---|---|
| Needs internet | Yes, on the laptop and the phone | **No.** Just the same Wi-Fi |
| One-time setup on the phone | None | Install one certificate file |
| Address | Random `https://….trycloudflare.com`, new each run | `https://<laptop-ip>:3000`, fixed while the IP stays |
| Cost | Free, no account | Free |
| Push notifications (Step 8) | Work | Need internet anyway (push goes through Google's servers) |
| Best for | Rehearsals, and a demo hall with good internet | A demo hall with poor or no internet |

**Plan for demo day:** set up B in advance as the backup, and use A if the hall's internet is good.

---

## Option A: Cloudflare quick tunnel (needs internet)

One-time install on the laptop (free, from Cloudflare):

```bash
winget install --id Cloudflare.cloudflared
```

Start the app with the **production build** of the web app. The development server's scripts
are about 10 MB (unminified) and take minutes to reach a phone through the tunnel, so the page
appears but nothing responds. The production build is about 135 KB and loads in under a second:

```bash
powershell -ExecutionPolicy Bypass -File .\infra\stop-all.ps1
```

```bash
powershell -ExecutionPolicy Bypass -File .\infra\run-all.ps1 -Prod
```

(`-Prod` runs `next build` first, about a minute; code changes then need a restart to show up.)
Then open a new terminal:

```bash
powershell -ExecutionPolicy Bypass -File .\infra\tunnel.ps1
```

It prints something like:

```
  On the phone, open:
    https://quiet-river-example.trycloudflare.com/citizen
```

Open that on the phone, sign in (demo OTP **123456**), and use Chrome's menu → **Add to Home
screen / Install app**. Keep the tunnel window open; Ctrl+C closes it.

- The address changes every run, so an installed app icon from an earlier run won't open.
  Re-open the new address (or use option B for a fixed one).
- Add `-SetPublicUrl` to also write the address into `PUBLIC_BASE_URL` in `infra\.env`, so
  SMS links (Step 8) point at it. Restart the API afterwards. Chat bubbles don't need this:
  their status links are relative and work on any address.
- Only port 3000 is exposed. The API (5080) and the AI service (8000) stay on the laptop; the
  phone reaches the API through the web app's own proxy.
- Anyone who learns the random address can open the sign-in page while the tunnel runs.
  Every complaint and officer screen still needs a sign-in.

## Option B: HTTPS on the Wi-Fi with mkcert (no internet)

One-time install on the laptop (free, open source):

```bash
winget install --id FiloSottile.mkcert
```

Make the certificate (again whenever the laptop's Wi-Fi IP address changes):

```bash
powershell -ExecutionPolicy Bypass -File .\infra\lan-https.ps1
```

The script does three things:

1. **`mkcert -install`** creates a small private certificate authority on this laptop and
   adds it to Windows' trusted list. Windows asks you to confirm.
2. Makes a certificate for the laptop's Wi-Fi IP (plus `localhost`) in `infra\certs\`
   (git-ignored).
3. Copies the authority's **public** certificate to `infra\certs\rootCA-for-phone.crt`.

**Install that `.crt` on the demo phone** (USB cable or pen drive):

- **Android:** Settings → Security → More security settings → Encryption & credentials →
  Install a certificate → **CA certificate** → pick the file. Android warns that a network
  may be monitored; that is expected for a private authority. Chrome trusts it after this.
- **iPhone:** open the file → install the profile (Settings → Profile downloaded), then
  Settings → General → About → **Certificate Trust Settings** → turn it on.

> Never copy `rootCA-key.pem` (it sits in mkcert's own folder, shown by `mkcert -CAROOT`).
> Whoever has it can impersonate any website to every device that trusts this authority.
> Only the `.crt` goes on the phone.

**Let the phone reach port 3000.** Windows Firewall blocks it by default. Run this once in an
Administrator PowerShell, for Private networks only:

```bash
New-NetFirewallRule -DisplayName "Fariyad Setu web (3000)" -Direction Inbound -Protocol TCP -LocalPort 3000 -Action Allow -Profile Private
```

(Mark the demo Wi-Fi as a **Private** network in Windows settings.)

**Start the app on the Wi-Fi:**

```bash
powershell -ExecutionPolicy Bypass -File .\infra\stop-all.ps1
```

```bash
powershell -ExecutionPolicy Bypass -File .\infra\run-all.ps1 -LanHttps
```

On the phone (same Wi-Fi), open `https://<laptop-ip>:3000/citizen`. The script printed the
address. On the laptop itself, `https://localhost:3000` also works in this mode.

**Afterwards:** remove the certificate from the phone in the same settings screen, and the
authority from the laptop with `mkcert -uninstall`.

---

## Checking it works

On the phone, after signing in:

1. The big 🎤 button appears. If it says "needs HTTPS", the page isn't a secure context:
   check the address starts with `https://` and has no certificate warning.
2. Hold it, say "અમારા ગામમાં ત્રણ દિવસથી પાણી નથી આવતું", let go. The bot shows what it heard
   and "પાણી પુરવઠો → પીવાનું પાણી આવતું નથી, P1".
3. ✅ → Send. A ticket number bubble arrives, and the ticket appears in the officer queue
   (`/officer`, as `TAL_GP_BOT_01` for the Botad sample villages).
4. Turn on flight mode, file another complaint by typing. The app says it is saved. Turn flight
   mode off and it is sent by itself within seconds.

With no speech key configured (`BHASHINI_*` / `AZURE_SPEECH_*` empty), the app shows a
**sample transcript** and says so. The recording is still attached to the ticket for the
officer to hear.

## Troubleshooting

| Symptom | Cause / fix |
|---|---|
| "Microphone not available (needs HTTPS)" | Opened over `http://`. Use option A or B |
| Certificate warning on the phone | The `.crt` isn't installed or trusted (iPhone: Certificate Trust Settings), or the IP changed. Re-run `lan-https.ps1` |
| Phone can't connect at all (option B) | Firewall rule missing, the Wi-Fi is marked Public, or the phone is on mobile data instead of the same Wi-Fi |
| "Microphone permission was refused" | Chrome → ⋮ → Settings → Site settings → Microphone → allow the site |
| Page appears on the phone but buttons do nothing (tunnel) | The web app is in development mode. Restart with `run-all.ps1 -Prod` |
| Tunnel prints no address | No internet on the laptop, or a firewall blocking outbound QUIC/HTTPS. Use option B |
| "Install app" not offered | Only over HTTPS; on iPhone use Share → Add to Home Screen |
