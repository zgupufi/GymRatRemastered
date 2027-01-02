# Runbook

Operations for the live site. Where a fact is not confirmed, it says so.

## 1. How it is hosted

- **Vercel** serves the web app built from `frontend` at `https://gym-rat-remastered.vercel.app` and forwards `/api/*` and `/health` to the API on Railway (rules in `frontend/vercel.json`, valid only for the production address). Every pull request also gets a preview there; a preview does not talk to the API (`/api` and `/health` answer 404 on it), so it is for looking at pages only.
- **Railway** runs the API (`backend`), the one-time migration job (`db-migrate`, built from `database/Dockerfile`) and PostgreSQL 18. `backend` and `db-migrate` start at the same moment on each push to `main`.
- The API answers `/health` with 503 until the newest database change it needs is applied (`SchemaVersion.NewestChangeset`), so Railway keeps the old version live until the new one is ready. The Railway health check path is `/health` and "Wait for CI" is on for `backend` and `db-migrate` (set 2026-12-26; confirmed by looking at the dashboard).
- Domains users open: `gym-rat-remastered.vercel.app`. Any other address is not confirmed. A new address must be added to both `has` host rules in `frontend/vercel.json`, or `/api` answers 404 there and sign-in fails.

## 2. Settings, by name

Never write a value in a chat, a commit or a pull request.

| Service | Names |
| --- | --- |
| Railway `backend` | `ConnectionStrings__DefaultConnection`, `JwtSettings__Key`, `PasswordSettings__Pepper`, `Cors__AllowedOrigins__0` (the exact origin of the web app), `ForwardedHeaders__TrustedNetworks__0`, `AiCoach__ApiKey`, and the other settings listed in `README.md` under "Required settings outside Development" |
| Railway `db-migrate` | `PGHOST`, `PGPORT`, `PGDATABASE`, `PGUSER`, `PGPASSWORD` |
| Vercel | none for the API. `VITE_API_BASE_URL` must not exist: with it the content policy blocks every API call |
| Private backup repository | secrets `BACKUP_DUMP_URL`, `BACKUP_PASSPHRASE` (see section 5) |

`JwtSettings__Key` and `PasswordSettings__Pepper` are never rotated casually: the first logs everyone out, the second breaks every password.

## 3. The site is down

1. Open the site and `https://gym-rat-remastered.vercel.app/health`.
   - An empty 200 means Vercel, the forwarding, the API and the database answer. If the page is still broken, the cause is in the web app itself: look at the browser console and the latest Vercel deployment.
   - HTML instead means the forwarding is not in effect (a wrong host, or a preview address).
   - 502 or 504 means Vercel cannot reach Railway: look at the `backend` service and at Railway's status page.
   - 503 means the API is up but the database or its schema is not.
2. Vercel > Deployments: is the latest deployment failed? Roll back with Instant Rollback.
3. Railway > `db-migrate`: read its log. A failed migration leaves the old API live and the new one unready.
4. Railway > `backend` > Deployments and logs. A start-up failure usually means a missing or invalid setting. The API in Production refuses to start without a real JWT key, pepper and CORS origin.
5. Railway > the Postgres service: is it running, and is the plan or trial still active?
6. For an unexpected error, take the `traceId` of the 500 response and search for it in the `backend` log. The error entry holds the exception type, the SQL state and constraint for database errors, and the stack trace (never the exception message). The request entry holds the method, route template, status, duration and user ID.

## 4. A migration failed or a release went wrong

- A failed migration leaves the old API live, because the new API answers 503 on `/health` until its change is applied. Railway waits about five minutes for a healthy answer and does not retry (the variable `RAILWAY_HEALTHCHECK_TIMEOUT_SEC` on `backend` raises that for a long database change). To retry: redeploy `db-migrate`, wait until its log ends with success, then redeploy `backend`.
- Read the error in the `db-migrate` log. Fix it with a new changeset, never by editing one that was applied.
- A Liquibase lock left behind by a crashed run shows as "Waiting for changelog lock". Only when no `db-migrate` is running, release it with `UPDATE databasechangeloglock SET locked = false, lockgranted = NULL, lockedby = NULL WHERE id = 1;` in the Postgres query tab, or from a computer with Docker: `docker run --rm -it postgres:18-alpine psql "<DATABASE_PUBLIC_URL>"` (type the address when asked, not into a chat).
- A changeset that writes no `databasechangelog` row (for example one limited by context or labels) leaves `/health` on 503, because the API looks for the row of `SchemaVersion.NewestChangeset`.
- Roll back the API: Railway > `backend` > Deployments > an earlier deployment > Redeploy. Roll back the web app: Vercel > Deployments > Instant Rollback. The database is never rolled back this way; restore it from a backup only if data is damaged (section 5).
- Browser crashes are recorded nowhere. An external tracker is an open product choice (it needs a new dependency on both sides, no personal data, and a release tag per deploy).

## 5. Backups

The nightly backup runs in a separate private repository, because the artifacts of this public repository can be downloaded by anyone who can read it. The workflow and scripts to copy there are in `infra/backup/` and `scripts/backup/`; `infra/backup/README.md` lists the steps. The job runs `pg_dump` in the custom format with the Postgres major version of production (18), encrypts the file with AES-256, checks that it can be decrypted and listed, and keeps it for 30 days as the `gymrat-backup` artifact. A failed run sends an email to the owner of the private repository. The `postgres` job of CI makes a backup of its test database with the same script, restores it into a second database and compares the number of rows in `"Exercises"`, `"Users"` and `databasechangelog`.

Railway's own backups were not available on the trial plan (the Backups tab said creating backups and schedules needs the Pro plan, seen 2026-12-26). Check again after the plan changes. Until then the nightly backup is the only one.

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
2. Start an empty target on port 5433 (the local Compose stack uses 5432) and wait until it is ready: `docker run --rm -d --name restore -p 5433:5432 -e POSTGRES_PASSWORD=test -e POSTGRES_DB=gymrat postgres:18-alpine`, then `until docker exec restore pg_isready -U postgres -d gymrat; do sleep 1; done`.
3. Restore:
   ```bash
   read -rsp 'Passphrase: ' BACKUP_PASSPHRASE; echo; export BACKUP_PASSPHRASE
   BACKUP_DOCKER_NETWORK=host BACKUP_RESTORE_URL='postgresql://postgres:test@localhost:5433/gymrat' bash scripts/backup/restore.sh gymrat-YYYYMMDD.dump.gpg
   unset BACKUP_PASSPHRASE
   ```
4. Check it: `docker exec restore psql -U postgres gymrat -c 'select count(*) from "Users"'`, the same for `"Workouts"`, and `select max(dateexecuted) from databasechangelog`. Counts should match what the app showed on the backup date.
5. Stop the container (`docker stop restore`) and delete the downloaded and decrypted files.

Write the date and result of each drill at the bottom of this file.

## 6. Uptime

Watch the site with a free external uptime service, with two monitors:
- `https://gym-rat-remastered.vercel.app/health`, expecting status 200. One request tests Vercel, the forwarding, the API and the database together.
- `https://gym-rat-remastered.vercel.app/`, expecting status 200 and the text `GymRat`.

Which service is used and who is notified is not confirmed. There is no GitHub job for this: scheduled GitHub runs start only a few times a day.

## 7. Release checklist

Before merging to `main` (a merge goes live within minutes):
- [ ] CI is green and the branch is up to date with `main`.
- [ ] A database change is a new changeset, never an edited one, and `SchemaVersion.NewestChangeset` names the newest changeset (a test fails otherwise).
- [ ] A change that removes or renames a column or table takes two releases: first stop using it, release, then remove it. The old API keeps running for a short time on the new schema, so adding a column is safe and removing one is not.
- [ ] The web app can go live up to about 25 seconds before the API, so a change to what the web app expects from the API must also work against the old API for that time.
- [ ] New settings exist in Railway (names in section 2).
- [ ] A backup from the last 24 hours exists. For a risky migration, make a manual one first.
- [ ] If the table of `database/ci/seed.sql` changes shape, update that file in the same change. The Postgres test count in `.github/workflows/ci.yml` (`13`) is raised by hand when Postgres tests are added.

After the deploy, on the live site:
- [ ] `/health` answers 200 with an empty body.
- [ ] Register or log in, open Home.
- [ ] Open a workout, start it, log a set, finish it.
- [ ] Open the coach and send a message.
- [ ] The Railway logs show no new errors.

If it fails: roll back the API and the web app (section 4). If the migration damaged data, see the worst case below.

### The worst day: the database is lost or damaged (not drilled)

Up to a day of data is lost, because the newest backup is at most a night old.
1. Railway: add a new Postgres service (version 18).
2. From a computer with Docker, restore the newest backup into it: set `BACKUP_PASSPHRASE` and `BACKUP_RESTORE_URL` (the new service's public address) without echoing them, then `bash scripts/backup/restore.sh <backup>.dump.gpg`.
3. Repoint `ConnectionStrings__DefaultConnection` on `backend` and the five `PG...` variables on `db-migrate` at the new service.
4. Redeploy `db-migrate`, wait for it to finish, then redeploy `backend`.
5. Check `/health`, sign in and open a past workout.

## 8. Previews

A preview of a pull request is built by Vercel for looking at pages. `/api` and `/health` answer 404 there, so signing in does not work. Check backend and schema changes locally with `docker compose up --build` in `infra/` and in CI.

## Drill log

| Date | Backup used | Restored into | Result |
| --- | --- | --- | --- |
| | | | |
