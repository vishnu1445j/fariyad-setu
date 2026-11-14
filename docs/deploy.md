# Deploying to an Azure VM (optional, Step 10)

This puts Fariyad Setu on a small Ubuntu VM with a public **HTTPS** address, using only free
things: Azure for Students credit, Let's Encrypt certificates, and the DNS name Azure gives
every VM. No Docker. The laptop setup stays the main demo; this is for a URL the jury or the
DDO office can open, and for push notifications that work from anywhere.

```
phone / browser ──HTTPS──▶ nginx :443 ──▶ web (Next.js) :3000 ──▶ API :5080 ──▶ AI :8000
                                                              └──▶ PostgreSQL :5432
```

Only nginx faces the internet. The web app proxies `/api`, `/demo`, `/hubs` and `/health` to
the API itself, so the API, the AI service, Swagger, Hangfire and PostgreSQL listen on
localhost only.

Files used: `infra/linux/*.service`, `infra/linux/gen-secrets.sh`, `infra/linux/deploy.sh`,
`infra/linux/backup.sh`, `infra/nginx/fariyad-setu.conf`.

**Not using Azure?** [free-hosting.md](free-hosting.md) covers free options: the laptop with a
Cloudflare or Tailscale tunnel, or an Oracle Cloud Always Free VM.

---

## Cost: staying inside the $100 student credit

Prices for **Central India**, pay as you go, checked 2026-11-14 on azurespeed.com (taken from
the Azure Retail Prices API). Check the
[Azure pricing calculator](https://azure.microsoft.com/pricing/calculator/) before you start;
prices change.

| Item | Size | Price | Note |
|---|---|---|---|
| VM **B1s** (1 vCPU, 1 GiB) | recommended | ~$0.0112/h ≈ **$8/month** if always on | **Free**: Azure for Students includes 750 B1s hours a month. Check the [Students page](https://azure.microsoft.com/free/students/) for how long |
| VM **B2s** (2 vCPU, 4 GiB) | for build days / demo day | ~$0.0448/h ≈ $33/month if always on | Resize to it for a demo day if B1s feels slow |
| OS disk | Standard SSD 32 GiB | ~$2–3/month | Billed even while the VM is stopped |
| Public IP (Standard, static) | 1 | ~$3.65/month | Billed even while the VM is stopped |
| Outbound data | first 100 GB/month | free | The demo uses a few MB |

**What that means for the $100:**

| Plan | Monthly burn | $100 lasts |
|---|---|---|
| B1s always on (inside the free 750 h) | ~$6 (disk + IP) | over a year |
| B1s always on, free hours not available | ~$14 | ~7 months |
| B2s always on | ~$39 | ~2.5 months |
| B2s only on 10 demo/rehearsal days × 10 h, deallocated otherwise | ~$6 fixed + ~$4.50 | over a year |

Set a **budget alert**: Portal → Cost Management → Budgets → $20/month, email at 50% and 90%.

### Stopping the VM when you are not demoing

- Stop from the **Azure portal** (VM → **Stop**) or with `az vm deallocate`. The status must
  say **Stopped (deallocated)**. Then the VM itself costs nothing (disk and IP still do).
- `sudo shutdown` from inside the VM does **not** deallocate it, and it keeps billing.
- Turn on **Auto-shutdown** (VM → Operations → Auto-shutdown, e.g. 23:00 India Standard
  Time), so a forgotten VM stops by itself.
- Starting again: Portal → **Start** (about 1 minute). The DNS name and the HTTPS certificate
  stay the same; all services start by themselves.

With the Azure CLI installed on the laptop:

```bash
az vm deallocate --resource-group fariyad-setu --name fariyad-setu
```

```bash
az vm start --resource-group fariyad-setu --name fariyad-setu
```

---

## 1. Create the VM (Azure portal, about 10 minutes)

Portal → **Virtual machines** → **Create** → **Azure virtual machine**:

| Field | Value |
|---|---|
| Subscription | Azure for Students |
| Resource group | new: `fariyad-setu` |
| VM name | `fariyad-setu` |
| Region | **(Asia Pacific) Central India** |
| Image | **Ubuntu Server 24.04 LTS - x64 Gen2** |
| Size | **Standard_B1s** (the portal marks it "free services eligible") |
| Authentication | **SSH public key**, username `azureuser`, generate a new key pair, and download the `.pem` |
| Inbound ports | SSH (22), HTTP (80), HTTPS (443) |
| OS disk | Standard SSD, 32 GiB is enough |

Create, then open the VM's **Public IP address** → **Configuration** → **DNS name label**:
`fariyad-setu-tm004932` (any free name) → Save. Your address is now

```
fariyad-setu-tm004932.centralindia.cloudapp.azure.com
```

This guide calls it **YOUR_DNS_NAME**. Then:

- **Networking** → the SSH (22) rule → set **Source** to *My IP address*. SSH should not be
  open to the whole internet.
- **Auto-shutdown** on, as above.

## 2. First login, swap, firewall (about 5 minutes)

From the laptop (PowerShell), with the downloaded key:

```bash
ssh -i $HOME\Downloads\fariyad-setu_key.pem azureuser@YOUR_DNS_NAME
```

On the VM:

```bash
sudo timedatectl set-timezone Asia/Kolkata
```

```bash
sudo apt-get update && sudo apt-get -y upgrade
```

A 1 GiB VM needs **swap** to build the web app and run five processes:

```bash
sudo fallocate -l 4G /swapfile && sudo chmod 600 /swapfile && sudo mkswap /swapfile && sudo swapon /swapfile && echo '/swapfile none swap sw 0 0' | sudo tee -a /etc/fstab
```

Firewall (on top of the Azure rules):

```bash
sudo ufw allow OpenSSH && sudo ufw allow 'Nginx Full' && sudo ufw --force enable
```

Security updates install by themselves (Ubuntu's `unattended-upgrades` is on by default).

## 3. Install the tools (about 5 minutes)

PostgreSQL 16, .NET 8, Python, nginx, Let's Encrypt's certbot, git, and the Gujarati font
the weekly PDF needs:

```bash
sudo apt-get install -y postgresql dotnet-sdk-8.0 python3-venv python3-pip nginx certbot python3-certbot-nginx git fonts-noto-core
```

Node.js 22 (Ubuntu's own Node is older than the laptop's), from NodeSource:

```bash
curl -fsSL https://deb.nodesource.com/setup_22.x | sudo -E bash - && sudo apt-get install -y nodejs
```

Check:

```bash
psql --version; dotnet --version; python3 --version; node --version; nginx -v
```

## 4. A user for the app, and the code

The services run as their own user, not as `azureuser`:

```bash
sudo useradd --create-home --shell /bin/bash fariyad && sudo mkdir -p /opt/fariyad-setu && sudo chown fariyad:fariyad /opt/fariyad-setu
```

Allow that user to restart **only** these three services (`deploy.sh` needs it):

```bash
echo 'fariyad ALL=(root) NOPASSWD: /usr/bin/systemctl restart fariyad-ai fariyad-api fariyad-web' | sudo tee /etc/sudoers.d/fariyad && sudo chmod 440 /etc/sudoers.d/fariyad
```

**The code.** If the repository is on GitHub:

```bash
sudo -iu fariyad git clone https://github.com/<you>/<repo>.git /opt/fariyad-setu
```

(For a private repository, use a deploy key or a fine-grained read-only token.)

Not on GitHub? Copy it from the laptop instead. On the **laptop**, in the repo folder:

```bash
git archive --format=tar.gz -o fariyad-setu.tar.gz HEAD
```

```bash
scp -i $HOME\Downloads\fariyad-setu_key.pem fariyad-setu.tar.gz azureuser@YOUR_DNS_NAME:/tmp/
```

On the **VM**:

```bash
sudo -iu fariyad tar -xzf /tmp/fariyad-setu.tar.gz -C /opt/fariyad-setu
```

`infra/.env`, `uploads/` and the laptop's data never travel: `git archive` only takes
committed files.

## 5. Secrets and the database

As the app user:

```bash
sudo -iu fariyad
```

```bash
cd /opt/fariyad-setu && bash infra/linux/gen-secrets.sh
```

This creates `infra/.env` (mode 600) and fills `DB_PASSWORD`, `JWT_SECRET`,
`ENCRYPTION_KEY`, the VAPID push keys, and a **private `DEMO_OFFICER_PASSWORD`**. On a
public server, the sample officers must not keep `demo1234`, or anyone could sign in as the
DDO and press Reset in the middle of the demo. The sign-in page does not show the sample
officers or any password; real officers create their own account at `/signup`.

**Officer sign-up has no approval step** (decided 2026-11-14): on a public URL, anyone who
finds `/signup` can make themselves a TDO or DDO and see that area's complaints. Keep the URL
to the team during the demo, and see open question 2.8 before real use.

Edit three values (`nano infra/.env`):

```
PUBLIC_BASE_URL=https://YOUR_DNS_NAME
DEMO_MODE=true          # while demoing - sample data only; false otherwise
SMS_PROVIDER=log        # see "What does not work on the VM"
```

Add any LLM or speech keys you have. Then `exit` back to `azureuser` and create the
database role with the password `gen-secrets.sh` wrote. This command reads it from the file,
so it never appears on screen:

```bash
DBPW=$(sudo grep -E '^DB_PASSWORD=' /opt/fariyad-setu/infra/.env | cut -d= -f2-) && sudo -u postgres psql -v ON_ERROR_STOP=1 -c "CREATE ROLE fariyad LOGIN PASSWORD '$DBPW';" -c "CREATE DATABASE fariyad OWNER fariyad;" && unset DBPW
```

PostgreSQL listens on localhost only (Ubuntu's default). Leave it that way. The API creates
its tables and loads `/data` on first start.

## 6. Build and start the services

Install the three systemd units:

```bash
sudo cp /opt/fariyad-setu/infra/linux/fariyad-*.service /etc/systemd/system/ && sudo systemctl daemon-reload && sudo systemctl enable fariyad-ai fariyad-api fariyad-web
```

Build everything (on a B1s the web build takes 5–10 minutes):

```bash
sudo -iu fariyad bash /opt/fariyad-setu/infra/linux/deploy.sh
```

It ends by printing `/health`. `"db":{"state":"live"…}` means the API and the database are up.
If anything is wrong:

```bash
journalctl -u fariyad-api -n 80 --no-pager
```

## 7. nginx and free HTTPS (Let's Encrypt)

```bash
sudo cp /opt/fariyad-setu/infra/nginx/fariyad-setu.conf /etc/nginx/sites-available/fariyad-setu && sudo sed -i 's/YOUR_DNS_NAME/fariyad-setu-tm004932.centralindia.cloudapp.azure.com/' /etc/nginx/sites-available/fariyad-setu
```

(Put your own DNS name in the `sed` command.)

```bash
sudo ln -sf /etc/nginx/sites-available/fariyad-setu /etc/nginx/sites-enabled/ && sudo rm -f /etc/nginx/sites-enabled/default && sudo nginx -t && sudo systemctl reload nginx
```

Then the certificate. Certbot edits the nginx file to add HTTPS and the HTTP → HTTPS redirect,
and installs a timer that renews it before it expires:

```bash
sudo certbot --nginx -d YOUR_DNS_NAME --redirect --agree-tos -m YOUR_EMAIL --no-eff-email
```

Let's Encrypt emails you only about certificate expiry. Test renewal once:

```bash
sudo certbot renew --dry-run
```

Once HTTPS works, add HSTS. In `/etc/nginx/sites-available/fariyad-setu`, inside the
`listen 443` server block certbot created, add
`add_header Strict-Transport-Security "max-age=31536000" always;`, then reload nginx.

## 8. Check the Step 10 "Done when"

1. **HTTPS:** open `https://YOUR_DNS_NAME/system` on the laptop. Padlock, and every part
   listed live or on its fallback.
2. **The PWA installs:** on the phone, open `https://YOUR_DNS_NAME/citizen` in Chrome, then
   ⋮ → **Install app**. It opens full screen from the home screen.
3. **Push works from the VM:** sign in in the installed app (OTP 123456 while
   `DEMO_MODE=true`), tap **🔔 સૂચનાઓ ચાલુ કરો**, and file a complaint. A "registered" push
   arrives. Then, on the laptop, sign in at `https://YOUR_DNS_NAME/login` as the officer
   the complaint was routed to, press **કામ શરૂ કરો**, and a "work started" push arrives.

## 9. Nightly backups

```bash
sudo chmod +x /opt/fariyad-setu/infra/linux/backup.sh && echo '30 2 * * * root /opt/fariyad-setu/infra/linux/backup.sh >> /var/log/fariyad-backup.log 2>&1' | sudo tee /etc/cron.d/fariyad-backup
```

This runs at 02:30 IST and keeps 14 days of database dumps and `uploads/` archives in
`/var/backups/fariyad-setu`. Run it once now to check: `sudo /opt/fariyad-setu/infra/linux/backup.sh`.

These copies are on the VM's own disk. They protect against mistakes, not against losing
the VM. To keep one elsewhere, from the laptop:

```bash
scp -i $HOME\Downloads\fariyad-setu_key.pem "azureuser@YOUR_DNS_NAME:/var/backups/fariyad-setu/*.dump" .
```

Restore (as `azureuser`, with the services stopped):

```bash
sudo systemctl stop fariyad-web fariyad-api && sudo -u postgres pg_restore --clean --if-exists -d fariyad /var/backups/fariyad-setu/fariyad-DATE.dump && sudo systemctl start fariyad-api fariyad-web
```

## 10. Updating

After pushing new commits to GitHub:

```bash
sudo -iu fariyad bash /opt/fariyad-setu/infra/linux/deploy.sh --pull
```

Without GitHub, copy a fresh `git archive` as in step 4, extract it over the folder, and run
`deploy.sh` without `--pull`. Database migrations run by themselves when the API starts.

The GitHub Actions workflow (`.github/workflows/ci.yml`) builds and tests api, ai and web
on every push. Deploy only commits that are green there.

---

## What does not work on the VM

| Feature | Why | What to do |
|---|---|---|
| Real SMS from the Android gateway phone | Its local-server mode is reachable only on the phone's own Wi-Fi, not from Azure | Keep `SMS_PROVIDER=log` on the VM (every SMS shows in the demo panel), and do the real-SMS part of the demo from the laptop. The app also has a cloud mode; that would need a small change to `AndroidGatewaySmsProvider` |
| The microphone over plain HTTP | — | Not a problem here: the VM serves HTTPS |
| Real speech recognition and LLM | No keys yet | Same fallbacks as the laptop, shown on `/system` |

## Security notes

- `DEMO_MODE=true` on a public URL means anyone can sign in to the citizen app with any number
  and the fixed OTP. That is fine **only** with sample data. Never put real complaints on a
  server in demo mode; set `DEMO_MODE=false` first (and set up real SMS for OTP).
- The sample officers' password is private on the VM (`DEMO_OFFICER_PASSWORD`). Share it with
  the team only.
- SSH: key only, restricted to your IP. The app's ports other than 80 and 443 are not open in
  Azure or `ufw`, and every service binds to localhost anyway.
- `infra/.env` is readable by the `fariyad` user only (mode 600). Never copy it into the repo.

## Troubleshooting

| Symptom | Check |
|---|---|
| 502 Bad Gateway | `systemctl status fariyad-web`. Usually the web build failed or is still running |
| `/system` shows the API down | `journalctl -u fariyad-api -n 80`. Usually a typo in `infra/.env` or the DB role password |
| Everything slow, `free -h` shows swap full | Resize the VM to B2s for the day (Portal → Size; needs a restart) |
| certbot fails | The DNS name must resolve to the VM, and port 80 must be open in Azure and `ufw` |
| Push never arrives | `/system` must show push live (VAPID keys), and the phone must have notifications allowed for the site |
| Weekly PDF fails with "missing glyphs" | `fonts-noto-core` is not installed (step 3) |
