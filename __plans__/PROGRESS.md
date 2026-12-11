# Progress

| Stage | Status | Note |
|-------|--------|------|
| Folder contract | done | frontend, backend, tests, traefik, docs, __plans__, __ctrl__ |
| Module groups | done | apps/sample, base/auth, base/users, system |
| Wire contract | done | Follows CONTRACT.md: Fast routes, snake_case, `detail` errors |
| Python CLI | done | dev, test, app, prod, logs, flatten, remote |
| Redis cache and jobs | done | Soft-degrading cache, Redis list worker |
| Backend tests | done | In-memory fakes, no database needed |
| Live compile and run check | done | Tests green; API and worker run against Postgres 18 and Redis 8 |
| Hardening port from game-hub | done | Client IP behind proxies, Redis login rate limit, security stamp and HKDF-signed tokens, constant-time login, readiness and worker heartbeat, uniform `AppException`, `api types` generator and `docs/frontend/`, migration drift reset, request id in job logs, `.editorconfig`, warnings as errors, CI |

Last update: 2026-12-11
