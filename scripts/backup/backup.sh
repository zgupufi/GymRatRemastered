#!/usr/bin/env bash
set -euo pipefail

: "${BACKUP_DUMP_URL:?BACKUP_DUMP_URL is empty. Set it to the database connection address.}"
: "${BACKUP_PASSPHRASE:?BACKUP_PASSPHRASE is empty. Set it to the passphrase that protects the backup.}"

major="${POSTGRES_MAJOR:-18}"
network="${BACKUP_DOCKER_NETWORK:-bridge}"
out="${1:-gymrat-$(date -u +%Y%m%dT%H%M%SZ).dump.gpg}"
image="postgres:${major}-alpine"

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

docker run --rm --network "$network" --env BACKUP_DUMP_URL "$image" \
  sh -c 'pg_dump --format=custom --no-owner --no-privileges "$BACKUP_DUMP_URL"' > "$work/gymrat.dump"
test -s "$work/gymrat.dump"

gpg --batch --yes --pinentry-mode loopback --passphrase-fd 3 \
  --symmetric --cipher-algo AES256 --output "$out" "$work/gymrat.dump" 3<<<"$BACKUP_PASSPHRASE"

gpg --batch --pinentry-mode loopback --passphrase-fd 3 --decrypt "$out" 3<<<"$BACKUP_PASSPHRASE" \
  | docker run --rm --interactive "$image" pg_restore --list > /dev/null

echo "Backup written to $out"
