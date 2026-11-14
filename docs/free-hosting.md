# Free hosting without Azure

[deploy.md](deploy.md) puts the app on an Azure for Students VM. If you do not want to use
Azure, these are the free options, checked 2026-11-14. All three keep the same stack (no
Docker, no code change).

| Option | Cost | Account | Card | Address | Always on |
|---|---|---|---|---|---|
| **A. Laptop + Cloudflare quick tunnel** (default) | ₹0 | none | no | random, changes every run | only while the laptop runs |
| B. Laptop + Tailscale Funnel | ₹0 | free Tailscale login | no | fixed `<laptop>.<tailnet>.ts.net` | only while the laptop runs |
| C. Oracle Cloud Always Free VM | ₹0 | Oracle Cloud | **yes**, for identity only | your own, 24/7 | yes |

Free hosts such as Render, Koyeb or Hugging Face Spaces were left out: they need Docker,
sleep when idle, or delete a free database after a while, which would change the stack.

---

## A. Laptop + Cloudflare quick tunnel (what we use)

The laptop is the server and Cloudflare gives it a public **HTTPS** address for free, with no
account. This is enough for the Step 10 checks: the address is HTTPS, the citizen app
installs from it, and push notifications work through it.

```powershell
powershell -ExecutionPolicy Bypass -File .\infra\run-all.ps1 -Prod
powershell -ExecutionPolicy Bypass -File .\infra\tunnel.ps1 -SetPublicUrl
```

`-Prod` is required (the dev build is too slow through a tunnel). `-SetPublicUrl` writes the
address into `PUBLIC_BASE_URL` so SMS links point at it; restart the API after it
(`run-all.ps1 -Only api`). Leave the tunnel window open; Ctrl+C closes it.

Then on the phone (Android Chrome):
1. Open `https://<words>.trycloudflare.com/citizen`.
2. Chrome menu → **Install app** (or **Add to Home screen**).
3. Open the installed app, sign in (demo OTP `123456`) and allow notifications.
4. On the laptop, move one of that citizen's complaints (for example accept it in the
   officer queue): the phone gets a push notification.

Limits:
- **The address changes every run.** An app installed from an old address, and its push
  subscription, stop working; install it again from the new address. On demo day, start
  the tunnel once in the morning and leave it running.
- The laptop must stay on, awake and online.
- Only the web app (port 3000) is exposed; the API, AI service and database stay private.

## B. Laptop + Tailscale Funnel (fixed address)

Same as A, but the address never changes, so the installed app and push keep working
between runs. Needs a free Tailscale account (sign in with Google or GitHub, no card) and
the Tailscale app on the laptop, which adds a network driver.

1. Install: `winget install --id Tailscale.Tailscale`, then sign in from the tray icon.
2. In the Tailscale admin console, turn on **HTTPS certificates** and allow **Funnel** for
   the laptop (the first `funnel` command prints the link to do this).
3. From an **administrator** PowerShell: `tailscale funnel --bg 3000`
4. `tailscale funnel status` shows the `https://….ts.net` address.
5. Test it from the phone **on mobile data**, not the laptop's Wi-Fi: there is a report of
   Funnel looking active on Windows 11 but not reachable from outside, fixed by going back
   to an older Tailscale version.

Stop it with `tailscale funnel --bg 3000 off`. The free Personal plan is for non-commercial
use; check Tailscale's current terms before relying on it.

## C. Oracle Cloud Always Free (24/7 server)

A real always-on Ubuntu server that stays free, as long as you stay inside the Always Free
limits. Most of [deploy.md](deploy.md) applies from its step 2 onward. Before choosing it:

- **A card is required to sign up** (credit card, or a debit card that works like one; not
  prepaid or virtual). Oracle says it is not charged unless you upgrade. Indian users report
  RuPay cards often fail. Ask before using anyone's card.
- **The free Arm (Ampere A1) allowance was reported cut in June 2026** from 4 cores / 24 GB
  to 2 cores / 12 GB. Either is plenty for this app; check Oracle's current page.
- Free Arm capacity in the India regions is often unavailable; you may have to retry.
- Pick the home region carefully: free resources only exist there and it cannot be changed.

Differences from the Azure steps:

| deploy.md step | On Oracle |
|---|---|
| 1. Create VM | Shape `VM.Standard.A1.Flex` (Arm), image Ubuntu 24.04. Do not upgrade the account. |
| Ports 80/443 | Open them in the VCN **security list**, and in the VM's own firewall: Oracle's Ubuntu image uses iptables rules, so use `sudo iptables -I INPUT 6 -p tcp -m multiport --dports 80,443 -m state --state NEW -j ACCEPT` and `sudo netfilter-persistent save` instead of `ufw`. |
| DNS name | Oracle gives no free DNS name. Use a free subdomain (for example DuckDNS) pointing at the VM's public IP, then run certbot for that name. |
| 3. Packages | The same packages exist for Arm64 (`dotnet-sdk-8.0`, NodeSource Node 22, Python). |
| Stopping | Not needed for cost; stopping an Always Free VM is fine but someone else may take the Arm capacity. |

The secrets, systemd, nginx, certbot, backup and update steps are the same as in deploy.md.

---

Sources (checked 2026-11-14): Tailscale Funnel docs (tailscale.com/kb/1223), Tailscale
Personal plan (tailscale.com/kb/1311), Oracle Cloud Free Tier docs
(docs.cloud.oracle.com/Content/FreeTier/freetier.htm), reports on the 2026 A1 change and
RuPay sign-up problems (terminalbytes.com, dev.to), and the Windows Funnel issue on
forums.developer.nvidia.com.
