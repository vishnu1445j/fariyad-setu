#!/usr/bin/env bash
# Builds everything on the server and restarts the services - first install and every update.
# docs/deploy.md, step 6. Run as the fariyad user from /opt/fariyad-setu:
#
#   bash infra/linux/deploy.sh            # build + restart
#   bash infra/linux/deploy.sh --pull     # git pull first
#
# On a 1 GB B1s VM the web build needs the swap file from deploy.md step 2.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
cd "$ROOT"

step() { printf '\n==> %s\n' "$*"; }

if [[ "${1:-}" == "--pull" ]]; then
  step "git pull"
  git pull --ff-only
fi

[[ -f infra/.env ]] || { echo "infra/.env is missing - run: bash infra/linux/gen-secrets.sh"; exit 1; }
mkdir -p uploads

step "API: dotnet publish (Release)"
dotnet publish api/FariyadSetu.Api -c Release -o api/publish --nologo -v quiet

step "AI service: Python packages"
[[ -d ai/.venv ]] || python3 -m venv ai/.venv
ai/.venv/bin/python -m pip install --quiet --upgrade pip
ai/.venv/bin/python -m pip install --quiet -r ai/requirements.txt

step "Web: npm ci + next build (a few minutes on a small VM)"
cd web
npm ci --no-audit --no-fund
NODE_OPTIONS="--max-old-space-size=1536" npm run build
cd "$ROOT"

step "Restarting services"
sudo systemctl restart fariyad-ai fariyad-api fariyad-web
sleep 8
systemctl --no-pager --lines=0 status fariyad-ai fariyad-api fariyad-web | grep -E "●|Active:"

step "Health"
curl -fsS http://127.0.0.1:3000/health | head -c 400 || echo "(not answering yet - check: journalctl -u fariyad-api -n 50)"
echo
