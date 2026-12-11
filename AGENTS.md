# AGENTS.md — AI development contract

Read this file before architectural changes in DotNet-Svelte.

DotNet-Svelte is a product-agnostic foundation: SvelteKit + DotNet (C# + ASP.NET Core + EF Core + Npgsql) + PostgreSQL + Redis. Implement features inside this architecture. Do not reshape it as FastAPI, Hono, Elysia, or Go.

## Start here

| Question | Answer |
|----------|--------|
| What to read first? | This file → [`__plans__/PROGRESS.md`](__plans__/PROGRESS.md) → [docs/architecture.md](docs/architecture.md) → [CONTRACT.md](../../../CONTRACT.md) |
| Where does a feature go? | `backend/src/modules/apps/<name>/` and `frontend/src/lib/modules/apps/<name>/` |
| What is the reference? | `backend/src/modules/apps/sample/` (notes) |
| Where is business logic? | Service |
| Where is database access? | Repository |
| How does the UI call the API? | `fetch` in the feature `api.ts`, base URL from `$lib/config/backend`; shapes come from the generated `$lib/api/schema` and the answer is unwrapped by `readApi` |
| What does an answer look like? | `{code, data, meta}`; the contract is [docs/frontend/api-contract.md](docs/frontend/api-contract.md), the endpoint index [docs/frontend/api-endpoints.md](docs/frontend/api-endpoints.md) |
| Where is the frontend's documentation? | [`docs/frontend/`](docs/frontend/README.md), and nowhere else. Update it **in the same change** as any route, DTO, status or error code (see "Docs stay current") |
| How do migrations work? | SQL files in `backend/migrations`, applied when the API starts. Disposable environments may set `DB_RESET_ON_MIGRATION_CHANGE` ([docs/database.md](docs/database.md)) |
| How are jobs added? | Enqueue from a service after the write succeeds; handle in the worker |
| How to run it? | `__ctrl__\dotnet-svelte-ctrl.bat dev run all` |

## Plan loop

1. Take the first eligible `pending` stage in `__plans__/PROGRESS.md`, or the stage the user named.
2. Mark it `in_progress`.
3. Implement it.
4. Run `__ctrl__\dotnet-svelte-ctrl.bat test all` for the touched surface.
5. Mark `done` only when tests pass.

Do not gitignore `__plans__/`.

## Backend layers

Router (minimal API group) → Service → Repository (interface, EF Core) → PostgreSQL

| Layer | Responsibility |
|-------|----------------|
| Route | HTTP only: parse, call a service, shape the response |
| Service | Rules, authorization, cache, enqueue |
| Repository | Queries and writes only |
| Core | Config, database, cache, jobs, security, errors, docs pages |

Every response is `{code, data, meta}`. An endpoint returns its DTO and fails by throwing `AppException` (`backend/src/core/errors`); never build the envelope by hand or invent a second shape. A business outcome a client branches on gets a code in that module's `*ResponseCodes` class and a `.WithErrors(new ApiErrorDoc(...))` on the route. See [docs/frontend/api-contract.md](docs/frontend/api-contract.md).

Security rules the code relies on: the client address is `HttpContext.ClientIp()` and nothing else (never parse `X-Forwarded-For` yourself); a login-like endpoint that can be guessed at goes through `IRateLimiter` (check first, count the failure); a change that must end a user's sessions calls `user.RotateStamp()`; `PasswordHasher.UseTestCost` is for test setup only.

## Frontend

- Svelte 5 runes. Modules only under `base/` and `apps/`. There is no `components/` folder.
- Tailwind classes on elements. Tokens only in `frontend/src/app.css`.
- Do not hard-code the API origin. Use `apiBaseUrl()` from `$lib/config/backend`.
- The frontend is shared with Fast-Svelte. Do not fork the wire format for this kit.
- Request and response shapes come from `$lib/api/schema` (generated); do not retype a DTO by hand.

## Data

- PostgreSQL is the system of record. The schema is Fast's; new tables go in `backend/migrations/NNNN_name.sql` with `IF NOT EXISTS`. A file that has run on a server is not edited: the API refuses to start.
- Redis cache helpers no-op when Redis is down. Do not cache auth.
- Sample notes is the cache example: list and get write the cache, writes delete the affected keys by name.
- Jobs use the Redis list protocol in the contract, and every task must be safe to run twice. Do not add a second queue library.

## Docs stay current

Update the docs **in the same change** as the code, not afterwards. A task is not done while the docs describe an older state.

**[`docs/frontend/`](docs/frontend/README.md) is the frontend developer's documentation.** A client developer reads only that folder, never a C# file, so **every** change to the API surface updates it in the same commit. Two of its three files are generated, `__ctrl__\dotnet-svelte-ctrl.bat api types` writes them in under a minute and needs no database, so there is no excuse for a stale one.

| When you... | Update |
|-------------|--------|
| add or change a table or column | `backend/migrations` (in place before the first deploy, a new file after) **and** [docs/database.md](docs/database.md) |
| add or change a module, endpoint or rule | [docs/modules.md](docs/modules.md) and the rule's page in `docs/` |
| **add, remove or rename a route** | run `__ctrl__\dotnet-svelte-ctrl.bat api types` and commit [docs/frontend/api-endpoints.md](docs/frontend/api-endpoints.md) and `frontend/src/lib/api/schema.ts` |
| add or change a request or response record | the same: `api types`, then commit both generated files |
| add an error a client should branch on | a constant in that module's `*ResponseCodes` class, `.WithErrors(...)` on the route so it reaches the specification, then `api types` |
| change a status, an audience, a header, or an exception to the envelope | [docs/frontend/api-contract.md](docs/frontend/api-contract.md) by hand, it is the only file in that folder nothing generates (and CONTRACT.md if the change is kit-wide) |
| add a setting or environment variable | `.env.example`, `compose.yml`, and the doc that explains it |
| add a worker job or change retention | [docs/background-jobs.md](docs/background-jobs.md) |
| finish, start or change a stage | [`__plans__/PROGRESS.md`](__plans__/PROGRESS.md) |

## What not to do

- Do not port Python, Hono, or Go shapes into this kit. Follow the contract.
- Do not turn the kit into a product (CMS, shop, AI app).
- Do not put business rules in routes.
- Do not add a dependency without a reason.

## Definition of done

- Module files in the right places
- Migration if tables changed
- Docs updated per the table above
- [`docs/frontend/`](docs/frontend/README.md) matches the API as it now is: `api types` run and both generated files committed when any route or DTO moved
- `dotnet build backend -warnaserror` clean (warnings are errors)
- Auth on anything that is not public
- Tests for behavior that can fail
- `__plans__/PROGRESS.md` updated when a stage was in progress
