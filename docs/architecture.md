# Architecture

DotNet-Svelte follows the FoxG folder contract. The Svelte site lives in `frontend/`. It is a copy of Fast-Svelte's UI.

```text
dotnet-svelte/
├── frontend/
├── backend/                 `backend/src/modules/{apps,base,system}`, `backend/src/core`, and `backend/worker`
├── tests/
├── traefik/
├── docs/
├── __plans__/
└── __ctrl__/                Python CLI
```

Request flow: Router (minimal API group) → Service → Repository (interface, EF Core) → PostgreSQL. The API is `backend/src`. The worker is `backend/worker` and reuses the API's `core`.

Routes speak the [wire contract](../../../../CONTRACT.md): `/api/v1`, `snake_case` JSON, [`{code, data, meta}` responses](frontend/api-contract.md), form login, JWT HS256. Data is PostgreSQL with the Fast schema. Redis is the cache and the job queue. Both degrade softly: a missing Redis never fails a request.

## Security notes

- **Sessions.** The JWT is HS256, signed with an HKDF subkey of `SECRET_KEY` (`core/security/SecretKeys.cs`), and carries `sub`, `aud`, `stm` and `exp`. `stm` is the user's `security_stamp`; the auth middleware refuses a token whose stamp no longer matches, so a password change or a deactivation ends every session. Tokens of another FoxG backend are not accepted (different key, no stamp): this is a deliberate departure from CONTRACT.md's "signed with SECRET_KEY", and each backend verifies only what it issued.
- **Login.** The password check runs a dummy BCrypt hash for an unknown email, so timing does not reveal which accounts exist. Wrong passwords are counted in Redis per email and per client address (`core/ratelimit`, one atomic Lua script, fail open when Redis is down) and past the limit login answers 429.
- **Client address.** `UseTrustedForwarding` reads `X-Forwarded-For` from the right, `TRUSTED_PROXY_HOPS` entries deep, and everything after it reads `HttpContext.ClientIp()`.
- **Readiness.** `/utils/health-check` is liveness (`true`); `/utils/ready` checks Postgres (critical), Redis and the worker heartbeat.
- **Cache.** `RedisCache` logs the first failure and the recovery once each; an unreadable cached value is a miss.
