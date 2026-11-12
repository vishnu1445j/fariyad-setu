# web/ — Next.js app

Port **3000**. Every screen: officer, operator, DDO, citizen and public.

**Not built yet — this folder is filled in Step 5 of `PROMPTS.md`.**

## Screens

| Route | Who | Step |
|---|---|---|
| `/officer` | Officer queue with colour-coded due dates, filters, live SignalR updates | 5 |
| `/officer/[id]` | Ticket detail — audio, transcript, AI prediction, timeline, actions, proof photo | 5 |
| `/operator` | Quick entry for paper and phone complaints, scan upload, triage queue | 5 |
| `/dashboard` | DDO dashboard — KPIs, SLA ageing, taluka × category matrix, village heat map | 6 |
| `/citizen` | Installable PWA with a chat-style screen, voice complaints, offline queue | 7 |
| `/status` | Public ticket lookup by number, timeline only, no personal data | 7 |
| `/admin` | Masters, routing and SLA rules, holidays, templates | later |

A **Demo controls** panel (fast-forward, reset, and a live SMS and push log) appears on
officer and dashboard screens whenever `DEMO_MODE` is on.

## UI rules

- **Gujarati first**, English only as a toggle. Gujarati is the default on every screen.
- Large tap targets — the citizen app is used on low-end Android phones, one-handed.
- An icon for every category, so a low-literacy user can navigate without reading.
- No screen may require typing to finish a complaint — voice has to be enough.
- GIGW-friendly contrast and labels.

## Stack

TypeScript, Tailwind, TanStack Query, Recharts for charts, react-leaflet with OpenStreetMap
tiles for the heat map, and the SignalR JavaScript client for live queue updates.

## Note on HTTPS

The microphone and Web Push both need a secure context. `localhost` counts as secure, but a
phone opening `http://<laptop-ip>:3000` does not. Step 7 adds two free ways around that —
a Cloudflare quick tunnel and mkcert certificates for the LAN IP — documented in
`docs/phone-access.md`.

```powershell
npm install
npm run dev
```
