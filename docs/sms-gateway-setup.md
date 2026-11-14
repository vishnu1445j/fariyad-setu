# Real SMS from an Android phone (free)

For the demo, SMS go out from a **spare Android phone with a SIM**, running the open-source
app **SMS Gateway for Android** (github.com/capcom6/android-sms-gateway). The phone exposes a
small REST API on the Wi-Fi; the API calls it, and the phone sends the SMS from its own SIM.
The cost is the SIM's normal SMS pack (most prepaid packs include 100 free SMS a day).

Without a phone, `SMS_PROVIDER=log` (the default): nothing is sent, and every message appears
in the notification table and in the demo panel's **SMS & push log** exactly as it would have
gone out.

> Production uses a **DLT-registered government SMS gateway** instead (TRAI rules for bulk
> SMS). See `docs/production-channels.md`. This phone gateway is for the demo only.

## Who gets a real SMS

Even with the gateway switched on, a real SMS only goes to:

- **citizens who signed in to the app with an OTP**, which proves the number is theirs.

Anything else goes to the log and says why in the demo panel ("not sent: number not verified
by OTP" / "not sent: sample officer number"):

- numbers an operator typed at the counter, which could be a typo that texts a stranger;
- the officer numbers in `/data`, which are samples (`99999xxxxx`) until the DDO office
  confirms the real ones.

So for the demo: file the complaint **from the phone app, signed in with your own number**.

## 1. The gateway phone

1. Any Android phone (Android 5 or later) with a SIM that can send SMS, on the **same Wi-Fi as
   the laptop**. Charge it, and turn off battery optimisation for the app.
2. Install **SMS Gateway for Android** from Google Play, or the APK from the GitHub releases
   page. These steps were written against v1.78 (November 2026).
3. Open it, allow the SMS permission.
4. On the **Home** tab, turn on **Local Server**, then tap **Start Service** (it changes to
   "Stop Service"). The Local Server card now shows:
   - the phone's address, e.g. `http://192.168.1.50:8080`
   - a **username** and **password**, used for Basic authentication

   Changes to these switches take effect after the service is restarted.
5. Optional: give the phone a fixed IP in the Wi-Fi router, so the address does not change
   between rehearsals.

## 2. Tell the API about it

In `infra/.env`:

```
SMS_PROVIDER=android_gateway
SMS_GATEWAY_URL=http://192.168.1.50:8080
SMS_GATEWAY_USER=<username shown in the app>
SMS_GATEWAY_PASSWORD=<password shown in the app>
```

Restart the API (`infra\stop-all.ps1`, then `infra\run-all.ps1 -Prod`). If `SMS_GATEWAY_URL`
is empty, the API falls back to `log` and says so in its log.

## 3. Send a test SMS

From the laptop, straight to the phone (put your own number in place of the Xs):

```bash
curl -u USER:PASSWORD -H "Content-Type: application/json" -d "{\"textMessage\":{\"text\":\"ફરિયાદ સેતુ ટેસ્ટ\"},\"phoneNumbers\":[\"+91XXXXXXXXXX\"]}" http://192.168.1.50:8080/message
```

A `202` answer with an `id` means the phone has queued it; the SMS arrives a few seconds later.

Then the real thing: sign in to the citizen app on your phone with your own number, file a
complaint, and the "registered" SMS arrives from the gateway phone. Every attempt is in the
demo panel's log with `via android_gateway`.

## How the API talks to it

`api/FariyadSetu.Api/Services/Sms.cs`, `AndroidGatewaySmsProvider`:

```
POST {SMS_GATEWAY_URL}/message
Authorization: Basic base64(user:password)
{"textMessage": {"text": "..."}, "phoneNumbers": ["+919876543210"], "withDeliveryReport": true}
```

- 2xx = the phone accepted it. We do not poll the message state: the app's docs warn a message
  can stay in "Processed" if a confirmation is lost, and that retrying then can send it twice.
- 401/403/400 = a permanent failure (wrong user/password, bad request). It is not retried, and
  the error says to check the credentials.
- Phone off or unreachable = retried twice (after 30 s and 2 min), each attempt logged.

This follows docs.sms-gate.app as read on 2026-11-14. **The phone's own API page,
`http://<phone-ip>:8080/docs`** (same username/password), is the final word. If a future app
version changes the path or the body, that page shows it.

## SMS length (Gujarati is Unicode)

A Gujarati SMS is sent as Unicode (UCS-2): **70 characters** fit one SMS, and longer messages
go in parts of 67, each charged as one SMS. Our templates (`data/templates.json`, `sms_gu`) are
kept to one or two parts, with the details behind the status link. A test checks every citizen
SMS template stays within two parts, and the demo panel shows the part count of each SMS.

## Troubleshooting

| Symptom | Fix |
|---|---|
| Demo panel: `via log (not sent: number not verified by OTP)` | The complaint came from the operator console or a number not signed in by OTP. File it from the phone app instead |
| `Gateway phone not reachable` | Phone and laptop on different Wi-Fi, the phone's service stopped, or its IP changed. Check the Local Server card |
| `Gateway answered 401` | Username or password in `infra/.env` doesn't match the app |
| SMS queued but never arrives | No SMS balance on the SIM, or Android battery saver killed the app: exclude it from battery optimisation |
