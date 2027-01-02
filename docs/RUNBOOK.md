# Runbook

Operations for the free deployment (Cloudflare Pages, Render, Neon). Setup is in `docs/DEPLOY_FREE.md`.

## 1. Settings these workflows need

| Name | Where | Used by | Value |
| --- | --- | --- | --- |
| `API_HEALTH_URL` | GitHub Actions variable | uptime | `https://<api-host>/health` |
| `BACKUP_DUMP_URL` | secret in the private backup repository | backup | the public connection address of the database (`DATABASE_PUBLIC_URL` in Railway). Never paste it into a chat or a commit |
| `BACKUP_PASSPHRASE` | secret in the private backup repository | backup | a long random passphrase. Keep a copy in a password manager: without it no backup can be read |

The `uptime` job is skipped while its setting is missing.

## 2. Backups

The nightly backup runs in a separate private repository, because the artifacts of this public repository can be downloaded by anyone who can read it. The workflow and scripts to copy there are in `infra/backup/` and `scripts/backup/`; `infra/backup/README.md` lists the steps. The job runs `pg_dump` in the custom format with the Postgres major version of production (18), encrypts the file with AES-256, checks that it can be decrypted and listed, and keeps it for 30 days as the `gymrat-backup` artifact. A failed run sends an email to the owner of the private repository. The `postgres` job of CI makes a backup of its test database with the same script, restores it into a second database and compares the number of rows in `"Exercises"`.

Railway's own backups need the Pro plan. Until then this nightly backup is the only one.

### Manual backup

Needs Docker and `gpg`; in WSL both work. The commands ask for the address and the passphrase without showing them and without saving them in the shell history. Never paste them into a chat.

```bash
read -rsp 'Database address (DATABASE_PUBLIC_URL from Railway): ' BACKUP_DUMP_URL; echo; export BACKUP_DUMP_URL
read -rsp 'Passphrase for the backup (also save it in your password manager): ' BACKUP_PASSPHRASE; echo; export BACKUP_PASSPHRASE
bash scripts/backup/backup.sh gymrat-manual.dump.gpg
unset BACKUP_DUMP_URL BACKUP_PASSPHRASE
```

The script fails, and leaves no file, when the database cannot be read, when the result cannot be decrypted, or when it holds no `Exercises` or `databasechangelog`. Copy `gymrat-manual.dump.gpg` somewhere outside Railway.

Limits to know:
- Scheduled workflows are disabled by GitHub after 60 days without activity in a public repository only; a private one keeps running. If runs are missing, check the Actions tab.
- A backup protects against a bad migration or a lost project only as long as the passphrase and one copy outside Railway exist.

### Restore drill

Run this once after the first backup and again after any change to the schema tooling. It restores into an empty database; the script refuses a target that has tables or that is the backup source.

1. Download the newest `gymrat-backup` artifact from the Actions tab of the private repository and unzip it (or use the manual file).
2. Start an empty target: `docker run --rm -d --name restore --network host -e POSTGRES_PASSWORD=test -e POSTGRES_DB=gymrat postgres:18-alpine`
3. Restore:
   ```bash
   read -rsp 'Passphrase: ' BACKUP_PASSPHRASE; echo; export BACKUP_PASSPHRASE
   BACKUP_DOCKER_NETWORK=host BACKUP_RESTORE_URL='postgresql://postgres:test@localhost:5432/gymrat' bash scripts/backup/restore.sh gymrat-YYYYMMDD.dump.gpg
   unset BACKUP_PASSPHRASE
   ```
4. Check it: `docker exec restore psql -U postgres gymrat -c 'select count(*) from "Users"'`, the same for `"Workouts"`, and `select max(dateexecuted) from databasechangelog`. Counts should match what the app showed on the backup date.
5. Stop the container (`docker stop restore`) and delete the downloaded and decrypted files.

Write the date and result of each drill at the bottom of this file.

## 3. Uptime

`Uptime check` (`.github/workflows/uptime.yml`) requests `API_HEALTH_URL` every 10 minutes and fails if there is no successful answer within 90 seconds and two retries. A failing run emails the repository owner. It also keeps the free Render service awake. GitHub's scheduler can delay runs by several minutes, so this is a smoke alarm, not an SLA.

`GET /health` and `HEAD /health` return 200 when the API can reach PostgreSQL and 503 when the database check fails. The probe needs no credentials from the caller and has a four-second database timeout. Both the uptime workflow and the Render blueprint in PR #30 use this path. Repeated database failures can cause Render to restart the API.

If the site is down:
1. Open the Render dashboard, look at the latest deploy and the logs.
2. A deploy that failed at startup usually means a missing or invalid setting: the API refuses to start in Production without a real JWT key, pepper and CORS origin.
3. Check Neon for a paused or over-quota project.
4. If a release caused it, redeploy the previous successful deploy from the Render dashboard.

## 4. Error tracking

For an unexpected API error, take the `traceId` from the 500 response and search for it in the Production JSON console logs. The error entry records the exception type. The request entry records the method, route template, status, duration in milliseconds and authenticated user ID when available. If a download fails after it starts, the API closes the stream and records the failure under the same trace ID.

### External tracker (pending)

Not wired up in this change. It needs a new dependency in the frontend and the API (for example the Sentry free tier), which is an open decision in `docs/APP_REVIEW_REPORT.md` section 15. When approved, the requirements are:
- one release tag per deploy (the commit SHA) on both sides, so an error shows the release it came from;
- personal data scrubbing: no request bodies, no tokens, no emails, user id only;
- the API response trace ID attached to API events;
- a forced error in each of the frontend and the API shows up in the tracker with the release tag.

## 5. Release checklist

Before merging to `main` (which deploys the API and frontend):
- [ ] CI is green: backend, frontend.
- [ ] Database changes are a new changeset, never an edited one; the `Migrate database` workflow runs on merge when `database/` changed, so confirm it succeeded before the API deploy needs the new schema.
- [ ] New settings exist in Render (`sync: false` ones are not set by the blueprint) and in the Pages project.
- [ ] No secret in the diff. `JwtSettings__Key` and `PasswordSettings__Pepper` are never rotated casually: the first logs everyone out, the second breaks every password.
- [ ] `Cors__AllowedOrigins__0` is the exact production frontend origin.
- [ ] A backup from the last 24 hours exists (Actions > `Backup database` in the private backup repository). For a risky migration, run it by hand first.

After deploy, smoke test on the live site:
- [ ] `/health` returns HTTP 200.
- [ ] Register or log in, open Home.
- [ ] Open a workout, start it, log a set, finish it.
- [ ] Open the coach and send a message.
- [ ] Render logs show no new errors.

If the smoke test fails: roll the API back in Render, and if the migration was the cause restore from the latest backup into a new database following the drill above, then point `ConnectionStrings__DefaultConnection` at it.

## 6. Staging and previews

The free tiers do not leave room for a second always-on API (750 Render hours per month cover one service). Until that changes:
- Cloudflare Pages already builds a preview for every pull request. A preview talks to the production API only if its origin is allowed by CORS, which is deliberately not the case, so previews are for visual review only.
- Verify backend and schema changes locally with `docker compose up --build` in `infra/` and in CI, then follow the release checklist above.
- A real staging environment (a Neon branch plus a second Render service) becomes possible on a paid Render plan or another host. Revisit when the site has users.

## Drill log

| Date | Backup used | Restored into | Result |
| --- | --- | --- | --- |
| | | | |
