FROM liquibase/liquibase:4.32

COPY changelog /liquibase/changelog

# Runs once per deploy and exits. Reads PGHOST, PGPORT, PGDATABASE, PGUSER, PGPASSWORD.
ENTRYPOINT ["/bin/sh", "-c", "exec liquibase --changelog-file=changelog/db.changelog-master.xml --url=jdbc:postgresql://${PGHOST}:${PGPORT}/${PGDATABASE} --username=${PGUSER} --password=${PGPASSWORD} update"]
