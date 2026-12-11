# Testing

`test backend` runs `dotnet test backend` from the kit root.

xUnit tests live in `tests/backend/`. `backend/*.sln` includes that project, so `dotnet test backend` runs them.

The tests inject in-memory repositories, cache, job queue and rate limiter, so they need neither Postgres nor Redis. They cover auth (the security stamp, the token's claims and key, the login rate limit and the client address behind a proxy), the superuser routes, notes isolation and caching, readiness, the error factories, the job protocol and its log scope, and the local-only private routes. The suite lowers the BCrypt cost to 4 (`PasswordHasher.UseTestCost`, reachable only from the test assembly), which is most of why it runs in about a minute.

Two groups need a real server and are **skipped, not failed**, without one:

- `MigrationGuardTests` runs the migration runner against a scratch database when `TEST_POSTGRES_URL` is set, for example `TEST_POSTGRES_URL="Host=localhost;Port=5432;Username=postgres;Password=...;Database=postgres" dotnet test backend`. It creates and drops its own databases.
- The contract test (`tests/contract/contract_test.py`) runs against a live stack: `__ctrl__\dotnet-svelte-ctrl.bat test contract`.

CI (`.gitlab-ci.yml`) builds with `-warnaserror`, runs these tests and the frontend check, and audits the NuGet and npm dependencies. `dotnet build backend -warnaserror` must stay clean: warnings are errors in every project.
