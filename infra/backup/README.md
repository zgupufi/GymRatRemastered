# Nightly backup

The backup job lives in a separate private repository, because artifacts of a public repository can be downloaded by anyone who can read it.

1. Create a private GitHub repository, for example `gymrat-backups`.
2. Copy these files there, keeping the paths: `infra/backup/backup.yml` to `.github/workflows/backup.yml`, `scripts/backup/backup.sh`, `scripts/backup/restore.sh` and `scripts/backup/lib.sh` to `scripts/backup/`, and `.gitattributes` to the root (it keeps the scripts on Unix line endings).
3. In that repository add the Actions secrets `BACKUP_DUMP_URL` (the public connection address of the database) and `BACKUP_PASSPHRASE` (a long random text, also kept in a password manager).
4. Run the `Backup database` workflow by hand once. It must be green and show a file under Artifacts.
5. Do the restore drill from `docs/RUNBOOK.md` once.
