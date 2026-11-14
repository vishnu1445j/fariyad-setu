# Production channels (not built for the demo)

The demo uses only free channels: our own PWA chat, Web Push, and SMS from an Android phone
(`docs/sms-gateway-setup.md`). A real deployment for the DDO office needs the channels below.
Each already has an interface and a stub in `api/FariyadSetu.Api/Services/Sms.cs`. A stub
throws `NotImplementedException`, so adding the real one changes no other code: the
notification service, the templates and the notification log stay as they are.

| Channel | Stub | Why it is not in the demo |
|---|---|---|
| Government SMS (DLT) | `DltSmsProvider : ISmsProvider` | Needs a DLT-registered sender ID and approved templates |
| WhatsApp | `WhatsAppChatChannel : IChatChannel` | Needs a verified business account; billed per message |
| Telegram | `TelegramChatChannel : IChatChannel` | Free, but little used by citizens in Botad |
| Officer push | (none yet) | Needs an officer app or officer push subscriptions |

## Government SMS gateway (DLT)

Bulk / application SMS in India must follow TRAI's DLT rules:

- the **entity** (the DDO office or the state department) registers on a DLT platform;
- a **sender ID** (header, e.g. `GJBTDO`) is registered;
- every message **template** is registered and approved. The text sent must match a template,
  with only the `{variables}` changing. Our `sms_gu` texts in `data/templates.json` are written
  to be registered as they are;
- SMS go through the state's SMS gateway (Gujarat has a government gateway) or an empanelled
  aggregator, which charges per SMS. A Gujarati (Unicode) SMS is charged per 70-character part.

To do: implement `DltSmsProvider.SendAsync` with the gateway's API, set `SMS_PROVIDER=dlt`, and
register it in `Program.cs` next to the others. The real-SMS safety rule (only OTP-verified
citizens) can then be relaxed for numbers the office has verified.

Open question 6.7 in `docs/open-questions.md`: does the office already have a DLT sender ID?

## WhatsApp (Cloud API)

Most citizens already use WhatsApp, so it is the natural production chat channel:

- needs a Meta Business account, a verified business, and a WhatsApp Business phone number;
- messages the business starts (status updates) must use **pre-approved templates**;
- **cost:** WhatsApp bills per message. Since **1 October 2026 service replies are billed per
  message too**, so every status update and every reply to a citizen costs money. Include it in
  the production cost estimate: (complaints per month) × (messages per complaint, about 5–8)
  × (price per message for India).

The `IChatChannel` stub takes the same rendered text as the chat bubble.

## Telegram

A Telegram bot is free and easy to build, but few citizens in rural Botad use Telegram. It is
worth adding only if the office sees demand.

## Officer notifications

Officers currently hear about new work through the live queue (SignalR), and by SMS for
assignments, the 80% warning, L1 (TDO) and L2 (DDO). In the demo those SMS go to the log,
because officer numbers are samples. Officer **push** needs either an officer PWA with push
subscriptions or the government's own messaging app; neither is built.

## Speech and language services

Bhashini (free, government) is the primary speech engine once a key is issued; Azure Speech
F0 (5 audio hours/month) is the secondary. Production volumes may exceed the free tiers.
