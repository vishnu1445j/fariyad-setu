# web/ — Next.js app

Port **3000**. Every screen: officer, operator, DDO, citizen and public.

```powershell
powershell -ExecutionPolicy Bypass -File ..\infra\run-all.ps1      # api + ai + web
```

Or from this folder: `npm install` once, then `npm run dev`. Checks: `npx tsc --noEmit`,
`npm run lint`, `npm run build`.

Next.js 15 (App Router) · React 19 · TypeScript · Tailwind 4 · TanStack Query · SignalR client.

## Screens

| Route | Who | What | Step |
|---|---|---|---|
| `/login` | everyone | Officer sign-in with email + password (sample officers: code + `demo1234`) | 5 ✅ |
| `/change-password` | officer | Forced at first sign-in with a temporary password | ✅ |
| `/admin/officers` | DDO, admin | Create officer accounts (temporary password), disable / enable, reset password, unlock | ✅ |
| `/admin/audit` | DDO, admin | Audit log: sign-ins, account changes, key complaint actions | ✅ |
| `/officer/dashboard` | officer | Each role's own start screen (spec URL) | ✅ |
| `/` | everyone | Public landing page with district statistics (`/api/public/stats`) | ✅ |
| `/officer` | officers | The queue — colour-coded deadlines, filters, **live** updates | 5 ✅ |
| `/officer/tickets/[id]` | officers | One ticket — voice note, transcript, AI prediction and confidence, routing, timeline, the actions the status machine allows, resolve with proof photo | 5 ✅ |
| `/operator` | operators, TDO, DDO, admin | Quick entry for paper / phone / SWAGAT, scan-to-text, the triage queue with the AI's top 3 | 5 ✅ |
| `/dashboard` | DDO, TDO (own taluka), admin | One filter row (period, taluka, branch, category) for: % within SLA headline + KPI strip, SLA ageing (Recharts), taluka × category matrix, village heat map (Leaflet + OSM), pendency worst first by officer / branch, recurring hotspots, AI health. Weekly PDF and an Excel button on every list | 6 ✅ |
| `/citizen` | citizens | Installable PWA (manifest, icons, service worker). Mobile + OTP; village picker (taps only); hold-to-record 🎤 (or tap to start / tap to stop, 2-minute limit) or type → transcript → "પાણી પુરવઠો → પીવાનું પાણી આવતું નથી, P1" with ✅ / ✏️ / 🔊 → optional photo + GPS → ticket number bubble. "My complaints" with status and due date. Offline: complaints wait in IndexedDB and send on reconnect | 7 ✅ |
| `/citizen/t/[no]` | citizens | One complaint's chat: every status change as a bot bubble, replies (typed or spoken), proof photo, 👍 / 👎 after resolution, full history | 7 ✅ |
| `/status`, `/status/[no]` | public | Ticket number → timeline, no personal data | 7 ✅ |

The **demo panel** (bottom right, collapsed until opened) appears whenever the API reports
`DEMO_MODE=true`: fast-forward a ticket to 50% / 80% / breach / breach + 3 days, and reset.

## How it talks to the API

**Every request goes to this app's own origin**, and `next.config.ts` proxies `/api`, `/demo`,
`/hubs` and `/health` on to port 5080. The browser needs no CORS and never learns where the API
is — and a phone that reaches this app through one tunnel (Step 7) reaches the API too.

- **Sign-in is per tab** (`sessionStorage`). The jury demo runs the operator console and the
  officer queue side by side on one laptop; a shared `localStorage` token would have quietly
  turned the officer's tab into the operator's. Closing the tab signs out.
- **Live updates:** one SignalR connection per tab, opened at sign-in and shared by every page
  (`lib/live.tsx`). The hub sends only "ticket X changed" — ids, never complaint text or
  names — and each screen re-fetches what it shows, so the API still decides what each officer
  may see. Server-Sent Events, not WebSockets: the Next.js proxy does not pass WebSocket
  upgrades, and a failed attempt would print an error on every page.
- **Photos and voice notes** need the officer's token, which an `<img>` or `<audio>` cannot
  send — they are fetched with it and shown from memory (`components/AuthedMedia.tsx`).
- **Dates** are stored in UTC and always shown in Indian time.

## Gujarati first

Every label is in `lib/i18n.tsx`, Gujarati and English. Master data (villages, branches,
sub-categories) arrives from the API in both languages and is picked with `pick()`. The
language choice is shared by all tabs; the sign-in is not.

No web font is downloaded — the demo must run offline. Windows has Nirmala UI, Android has
Noto Sans Gujarati, Apple devices have Gujarati Sangam.

UI rules (CLAUDE.md section 8): large tap targets, an icon for every category, colour is never
the only signal (each deadline state also has a symbol, a word and a border), visible focus
outline, light theme only — the green / amber / red code was chosen for contrast on light.

## Files

```
app/                 routes (login, officer, officer/tickets/[id], operator, dashboard)
app/providers.tsx    TanStack Query, language, auth, the live connection
components/          AppShell (header + sign-in guard), badges, DemoPanel, AuthedMedia
components/dashboard/ VillageMap (Leaflet, client-only) and viz.ts (every chart colour, one place)
lib/api.ts           the one fetch wrapper; token handling; ApiError
lib/auth.tsx         who is signed in
lib/live.tsx         the shared SignalR connection
lib/i18n.tsx         every label, both languages
lib/types.ts         the API's DTOs as TypeScript - keep in step with api/.../Dtos.cs
lib/format.ts        IST dates, category icons, the colour code
lib/citizen.ts       the citizen app's API wrapper and token (localStorage, not sessionStorage - an installed app must remember you)
lib/outbox.ts        the offline queue (IndexedDB) and its resend logic
lib/push.ts          Web Push: permission, subscribe with the VAPID key, re-sync on start, unsubscribe on sign-out
components/citizen/  CitizenFrame (phone frame, offline banner), Recorder (🎤), Chat (bubbles, TTS), PwaSetup (service worker, install button)
public/sw.js         the service worker: network first, cache as fallback, never caches /api
public/manifest.webmanifest, public/icons/   the installable app
```

## Known

- The microphone, the service worker and (Step 8) push only work in a **secure context**:
  `https://` or the device's own `localhost`. A phone opening `http://<laptop-ip>:3000` gets
  the "needs HTTPS" note and can only type. See `docs/phone-access.md` for the two fixes
  (Cloudflare tunnel, or mkcert on the LAN).
- The Claude desktop app's built-in browser pane cannot register service workers ("unknown
  error when fetching the script"). Chrome/Edge register it fine; that's how it was tested.
- With no speech key, `/api/speech/transcribe` returns the sample transcript and says so
  (`isDemo`). The app shows that note so nobody thinks the voice was understood.

- The village map's tiles come from OpenStreetMap's public tile server and **need internet**.
  Offline the circles and tooltips still draw, on a grey background. Village positions are
  sample data (approximate), like the villages themselves.
- Leaflet is used directly, not through react-leaflet: under React 19's dev StrictMode,
  react-leaflet's `MapContainer` broke on a full page load ("Map container is being reused").

- `npm audit` reports two advisories, both in the PostCSS that Next.js bundles for
  **build-time** CSS processing. They need attacker-controlled CSS; the only CSS here is ours.
  The suggested `npm audit fix --force` jumps to Next 16, a breaking major — not taken.
- The routing explanation in a ticket's timeline ("Drinking water not supplied -> Water
  Supply at ...") is written by the API in English.
