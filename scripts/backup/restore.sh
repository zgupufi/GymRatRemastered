#!/usr/bin/env bash
set -euo pipefail

: "${BACKUP_RESTORE_URL:?BACKUP_RESTORE_URL is empty. Set it to the address of an empty target database.}"
: "${BACKUP_PASSPHRASE:?BACKUP_PASSPHRASE is empty. Set it to the passphrase that protects the backup.}"

file="${1:?Usage: restore.sh <backup.dump.gpg>}"
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/lib.sh"

major="${POSTGRES_MAJOR:-18}"
network="${BACKUP_DOCKER_NETWORK:-bridge}"
image="postgres:${major}-alpine"

if [ "${BACKUP_DUMP_URL:-}" = "$BACKUP_RESTORE_URL" ]; then
  echo "The restore address is the same as the backup address. Refusing." >&2
  exit 1
fi

export_connection "$BACKUP_RESTORE_URL"

tables="$(docker run --rm --network "$network" "${CONNECTION_ENV[@]}" "$image" psql --tuples-only --no-align \
  --command "select count(*) from information_schema.tables where table_schema not in ('pg_catalog', 'information_schema')")"
if [ "$tables" != "0" ]; then
  echo "The target database is not empty ($tables tables). Refusing." >&2
  exit 1
fi

gpg --batch --pinentry-mode loopback --passphrase-fd 3 --decrypt "$file" 3<<<"$BACKUP_PASSPHRASE" \
  | docker run --rm --interactive --network "$network" "${CONNECTION_ENV[@]}" "$image" \
    pg_restore --no-owner --no-privileges --exit-on-error --single-transaction --dbname "$PGDATABASE"

echo "Restored $file"
