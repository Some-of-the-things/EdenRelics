#!/bin/bash
set -euo pipefail

# ── Restore a backup to a Fly Postgres database ──
# Usage: ./restore.sh <backup-file.sql.gz.gpg> <database-url>
#
# Encrypted backups (.gpg) ask for the passphrase, which is in the owner's password manager.
# The target database must be EMPTY: the backup creates every table itself.
#
# Example:
#   # List available backups
#   aws s3 ls --endpoint-url $R2_ENDPOINT s3://eden-relics-backups/daily/
#
#   # Download a backup
#   aws s3 cp --endpoint-url $R2_ENDPOINT s3://eden-relics-backups/daily/edenrelics_20261224_030000.sql.gz.gpg .
#
#   # Restore to the database
#   ./restore.sh edenrelics_20261224_030000.sql.gz.gpg "postgres://user:pass@host:5432/dbname"

if [ $# -lt 2 ]; then
    echo "Usage: $0 <backup-file.sql.gz.gpg> <database-url>"
    echo ""
    echo "The target database must be empty. Existing tables are not replaced."
    exit 1
fi

BACKUP_FILE="$1"
DATABASE_URL="$2"

echo "=== Eden Relics Database Restore ==="
echo "Backup: $BACKUP_FILE"
echo ""
echo "The target database must be empty. The restore stops at the first error and changes nothing."
read -p "Type 'yes' to continue: " confirm
if [ "$confirm" != "yes" ]; then
    echo "Aborted."
    exit 1
fi

echo "Restoring..."
read_backup() {
    case "$BACKUP_FILE" in
        *.gpg) gpg --quiet --decrypt "$BACKUP_FILE" ;;
        *) cat "$BACKUP_FILE" ;;
    esac
}
read_backup | gunzip -c | psql "$DATABASE_URL" --quiet --single-transaction -v ON_ERROR_STOP=1 > /dev/null

echo "=== Restore complete ==="
