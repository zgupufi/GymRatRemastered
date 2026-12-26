#!/usr/bin/env bash
set -euo pipefail

: "${BACKUP_DUMP_URL:?BACKUP_DUMP_URL is empty. Set it to the database connection address.}"
: "${BACKUP_PASSPHRASE:?BACKUP_PASSPHRASE is empty. Set it to the passphrase that protects the backup.}"

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/lib.sh"

major="${POSTGRES_MAJOR:-18}"
network="${BACKUP_DOCKER_NETWORK:-bridge}"
out="${1:-gymrat-$(date -u +%Y%m%dT%H%M%SZ).dump.gpg}"
image="postgres:${major}-alpine"

work="$(mktemp -d)"
trap 'rm -rf "$work" "$out.partial"' EXIT

(
  export_connection "$BACKUP_DUMP_URL"
  docker run --rm --network "$network" "${CONNECTION_ENV[@]}" "$image" \
    pg_dump --format=custom --no-owner --no-privileges > "$work/gymrat.dump"
)
test -s "$work/gymrat.dump"

gpg --batch --yes --pinentry-mode loopback --passphrase-fd 3 \
  --symmetric --cipher-algo AES256 --output "$out.partial" "$work/gymrat.dump" 3<<<"$BACKUP_PASSPHRASE"

contents="$(gpg --batch --pinentry-mode loopback --passphrase-fd 3 --decrypt "$out.partial" 3<<<"$BACKUP_PASSPHRASE" \
  | docker run --rm --interactive "$image" pg_restore --list)"

for name in Exercises databasechangelog; do
  if ! grep -Eq "(TABLE|VIEW) public $name " <<<"$contents"; then
    echo "The backup does not contain $name. It looks like an empty or wrong database." >&2
    exit 1
  fi
done

mv "$out.partial" "$out"
echo "Backup written to $out"
