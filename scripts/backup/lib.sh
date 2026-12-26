export_connection() {
  local url="$1"
  local pattern='^postgres(ql)?://([^:@/]+)(:([^@]*))?@([^:/?]+)(:([0-9]+))?/([^?]*)(\?(.*))?$'
  if [[ ! "$url" =~ $pattern ]]; then
    echo "The database address is not a postgresql:// address with user, password and host." >&2
    return 1
  fi
  PGUSER="$(url_decode "${BASH_REMATCH[2]}")"
  PGPASSWORD="$(url_decode "${BASH_REMATCH[4]}")"
  PGHOST="${BASH_REMATCH[5]}"
  PGPORT="${BASH_REMATCH[7]:-5432}"
  PGDATABASE="$(url_decode "${BASH_REMATCH[8]}")"
  if [[ "${BASH_REMATCH[10]}" =~ sslmode=([a-z-]+) ]]; then
    PGSSLMODE="${BASH_REMATCH[1]}"
  else
    unset PGSSLMODE
  fi
  export PGUSER PGPASSWORD PGHOST PGPORT PGDATABASE
  [ -z "${PGSSLMODE:-}" ] || export PGSSLMODE
}

url_decode() {
  local value="${1//+/ }"
  printf '%b' "${value//%/\\x}"
}

CONNECTION_ENV=(--env PGUSER --env PGPASSWORD --env PGHOST --env PGPORT --env PGDATABASE --env PGSSLMODE)
