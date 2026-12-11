# Database

PostgreSQL 18. The schema is the one Fast's Alembic creates (`"user"` and `note`), plus one column on `"user"`: `security_stamp`, which ends a user's sessions when the password changes or the account is deactivated. Migration `0001` adds it to a table Fast already built (`ADD COLUMN IF NOT EXISTS`), so one database still works under any FoxG backend.

SQL files live in `backend/migrations`. The API applies them in name order when it starts, each in its own transaction, and records the name and a checksum in `schema_migrations`. Every statement is `IF NOT EXISTS`, so the API can start against a database Fast already built.

A file that has run is not edited: the database would never get the change, so outside `ENVIRONMENT=local` the API refuses to start (locally it warns). Add a new file instead. Before a project's first deploy, edit freely and reset the local database.

| What the start finds | What happens |
|----------------------|--------------|
| Files and database agree | the new files are applied |
| A file changed after it ran, outside `ENVIRONMENT=local` | the API refuses to start |
| A file changed after it ran, `ENVIRONMENT=local` | a warning naming the files; reset the database |
| A file changed (or is gone), `DB_RESET_ON_MIGRATION_CHANGE` set to this database's name | every table is dropped and the whole set is applied from scratch |

### Resetting on a disposable host

A dev machine or a throwaway staging host edits migrations in place, and a volume wipe by hand after every pull is easy to forget. `DB_RESET_ON_MIGRATION_CHANGE` is the opt-in for exactly that host. **Its value must be the name of the database** (`POSTGRES_DB`): a variable copied to another host by mistake names the wrong database, and the start stops with an error instead of wiping anything. It is only consulted once drift has been found, so a deploy that changes no migration keeps its data. It is not gated on `ENVIRONMENT`, so the database name is the whole guard: **never set it where the data matters**. Redis is not touched; cached values expire on their own.

`tests/backend/DotnetSvelte.Tests/MigrationTests.cs` covers the decision (what counts as drift, when the variable authorises a wipe) and, against a real Postgres when `TEST_POSTGRES_URL` is set, that an edited file stops a production start and that the variable wipes and reapplies it.

Adminer: http://adminer.localhost, server `db`, port 5432, credentials from `.env`. From the host or an IDE use `localhost:5432`.

After a Postgres volume change: `dev purge infra`, then `dev run infra`.

Production backups and restoring: [deployment.md](deployment.md#backups).
