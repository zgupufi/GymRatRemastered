#!/usr/bin/env bash
set -euo pipefail

: "${BACKUP_RESTORE_URL:?BACKUP_RESTORE_URL is empty. Set it to the address of an empty target database.}"
: "${BACKUP_PASSPHRASE:?BACKUP_PASSPHRASE is empty. Set it to the passphrase that protects the backup.}"

file="${1:?Usage: restore.sh <backup.dump.gpg>}"
major="${POSTGRES_MAJOR:-18}"
network="${BACKUP_DOCKER_NETWORK:-bridge}"

gpg --batch --pinentry-mode loopback --passphrase-fd 3 --decrypt "$file" 3<<<"$BACKUP_PASSPHRASE" \
  | docker run --rm --interactive --network "$network" --env BACKUP_RESTORE_URL "postgres:${major}-alpine" \
    sh -c 'pg_restore --no-owner --no-privileges --exit-on-error --dbname "$BACKUP_RESTORE_URL"'

echo "Restored $file"
