#!/usr/bin/env bash
# Nightly backup of the fariyad database and the uploads folder (voice notes, photos).
# Run by cron as root - docs/deploy.md, step 9:
#   30 2 * * *  /opt/fariyad-setu/infra/linux/backup.sh >> /var/log/fariyad-backup.log 2>&1
#
# Keeps 14 days. The backups are on the VM's own disk, so they protect against mistakes
# (a bad migration, a wrong delete), not against losing the VM - copy them off it now and
# then (scp to the laptop) if the data matters.
set -euo pipefail

DEST=/var/backups/fariyad-setu
KEEP_DAYS=14
STAMP=$(date +%F-%H%M)

mkdir -p "$DEST"
chmod 700 "$DEST"

# Custom format: compressed, and pg_restore can restore one table if needed.
sudo -u postgres pg_dump -Fc fariyad > "$DEST/fariyad-$STAMP.dump"
tar -czf "$DEST/uploads-$STAMP.tar.gz" -C /opt/fariyad-setu uploads 2>/dev/null || true

find "$DEST" -type f -mtime +"$KEEP_DAYS" -delete

echo "$(date -Is) backup ok: $(du -sh "$DEST/fariyad-$STAMP.dump" | cut -f1) database, $(ls "$DEST" | wc -l) files kept"
