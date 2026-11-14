#!/usr/bin/env bash
# Creates infra/.env on the server from infra/.env.example and fills every secret that is
# still empty: DB_PASSWORD, JWT_SECRET, ENCRYPTION_KEY, DEMO_OFFICER_PASSWORD and the VAPID
# key pair for Web Push. Never overwrites a value that is already set, so it is safe to re-run.
# The Linux twin of infra/gen-secrets.ps1 + infra/gen-vapid.ps1 - docs/deploy.md, step 5.
#
#   bash infra/linux/gen-secrets.sh
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
ENV_FILE="$ROOT/infra/.env"

if [[ ! -f "$ENV_FILE" ]]; then
  cp "$ROOT/infra/.env.example" "$ENV_FILE"
  echo "Created infra/.env from .env.example"
fi
chmod 600 "$ENV_FILE"   # secrets: readable by the owner only

current() { grep -E "^[[:space:]]*$1[[:space:]]*=" "$ENV_FILE" | tail -n1 | cut -d= -f2- | tr -d '[:space:]' || true; }

set_if_empty() {
  local name="$1" value="$2"
  if [[ -n "$(current "$name")" ]]; then
    echo "  $name: already set - kept"
    return
  fi
  if grep -qE "^[[:space:]]*$name[[:space:]]*=" "$ENV_FILE"; then
    # The value may contain / and +, so use | as the sed separator.
    sed -i -E "s|^[[:space:]]*$name[[:space:]]*=.*|$name=$value|" "$ENV_FILE"
  else
    echo "$name=$value" >> "$ENV_FILE"
  fi
  echo "  $name: generated"
}

b64() { openssl rand -base64 "$1" | tr -d '\n'; }
plain() { tr -dc 'A-Za-z0-9' < /dev/urandom | head -c "$1"; }

echo "Filling empty secrets in infra/.env:"
set_if_empty DB_PASSWORD "$(plain 24)"
set_if_empty JWT_SECRET "$(b64 48)"
set_if_empty ENCRYPTION_KEY "$(b64 32)"
# On a public server the sample officers must NOT keep the published demo1234 - anyone could
# sign in as the DDO and press Reset in the middle of the demo.
set_if_empty DEMO_OFFICER_PASSWORD "$(plain 12)"

if [[ -z "$(current VAPID_PUBLIC_KEY)" ]]; then
  # A P-256 key pair (RFC 8292), made with Node's own crypto. Public key = 0x04 || X || Y.
  read -r VAPID_PUB VAPID_PRIV < <(node -e '
    const { generateKeyPairSync } = require("crypto");
    const { privateKey, publicKey } = generateKeyPairSync("ec", { namedCurve: "prime256v1" });
    const pub = publicKey.export({ format: "jwk" }), priv = privateKey.export({ format: "jwk" });
    const raw = Buffer.concat([Buffer.from([4]), Buffer.from(pub.x, "base64url"), Buffer.from(pub.y, "base64url")]);
    console.log(raw.toString("base64url"), priv.d);
  ')
  set_if_empty VAPID_PUBLIC_KEY "$VAPID_PUB"
  set_if_empty VAPID_PRIVATE_KEY "$VAPID_PRIV"
else
  echo "  VAPID keys: already set - kept"
fi

echo
echo "Now edit infra/.env by hand for the server:"
echo "  PUBLIC_BASE_URL=https://<your DNS name>"
echo "  DEMO_MODE=true while demoing (sample data only), false otherwise"
echo "  and any LLM / speech keys you have."
echo "The sample officers' password is now DEMO_OFFICER_PASSWORD - share it with the team only."
