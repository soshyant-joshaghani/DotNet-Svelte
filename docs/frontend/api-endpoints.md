# API endpoints

Generated from the backend's OpenAPI document by `__ctrl__\dotnet-svelte-ctrl.bat api types`. Do not edit by hand.

18 endpoints, 5 groups. The response column is what lands in `data`; an empty cell is
an answer with no body (204). **Auth** marks the endpoints that need a bearer token — see
[api-contract.md](api-contract.md) section 5.

**Declared errors** are the business codes an endpoint names in its own route registration, for a client that has
to branch. The list is documentation, not a guarantee of completeness: any endpoint can also answer with a
status-derived code (`NOT_FOUND`, `VALIDATION_FAILED`, `FORBIDDEN`, …), and the full catalogue is at the end of
this page. An endpoint with no entry has no outcome worth branching on beyond those.

The machine-readable version of this page is the specification itself, served at `/api/v1/openapi.json` and
written to a file by the same command. The TypeScript for every shape below is `frontend/src/lib/api/schema.ts`.

## Groups

- [\[APPS\] Sample](#apps-sample) — 6 endpoints
- [\[BASE\] Auth](#base-auth) — 2 endpoints
- [\[SUPERADMIN\] Core - User Management](#superadmin-core---user-management) — 5 endpoints
- [\[SYSTEM\] System - Private](#system-system---private) — 3 endpoints
- [\[SYSTEM\] System - Utils](#system-system---utils) — 2 endpoints

## [APPS] Sample

| Method | Path | Operation | Auth | Response (`data`) | Declared errors |
|--------|------|-----------|------|-------------------|-----------------|
| `GET` | `/api/v1/sample` | `sample_root` | — | `MessageResponse` | — |
| `GET` | `/api/v1/sample/notes` | `sample_list_notes` | yes | `NotePublic[]` | — |
| `POST` | `/api/v1/sample/notes` | `sample_create_note` | yes | `NotePublic` | — |
| `DELETE` | `/api/v1/sample/notes/{id}` | `sample_delete_note` | yes | — | — |
| `GET` | `/api/v1/sample/notes/{id}` | `sample_read_note` | yes | `NotePublic` | — |
| `PATCH` | `/api/v1/sample/notes/{id}` | `sample_update_note` | yes | `NotePublic` | — |

## [BASE] Auth

| Method | Path | Operation | Auth | Response (`data`) | Declared errors |
|--------|------|-----------|------|-------------------|-----------------|
| `POST` | `/api/v1/base/login/access-token` | `auth_login_access_token` | — | `Token` *(not enveloped)* | `AUTH_BAD_CREDENTIALS` (400) — Unknown email or wrong password<br>`AUTH_INACTIVE_USER` (400) — The account is deactivated<br>`AUTH_TOO_MANY_ATTEMPTS` (429) — Too many wrong passwords for this email or from this address; wait and retry |
| `GET` | `/api/v1/base/login/me` | `auth_login_me` | yes | `UserPublic` | — |

## [SUPERADMIN] Core - User Management

| Method | Path | Operation | Auth | Response (`data`) | Declared errors |
|--------|------|-----------|------|-------------------|-----------------|
| `GET` | `/api/v1/base/users/admin` | `users_list` | yes | `UsersPublic` | — |
| `POST` | `/api/v1/base/users/admin` | `users_create` | yes | `UserPublic` | `USER_EMAIL_TAKEN` (400) — Another user already has this email |
| `DELETE` | `/api/v1/base/users/{id}/admin` | `users_delete` | yes | `MessageResponse` | — |
| `GET` | `/api/v1/base/users/{id}/admin` | `users_get` | yes | `UserPublic` | — |
| `PATCH` | `/api/v1/base/users/{id}/admin` | `users_update` | yes | `UserPublic` | `USER_EMAIL_TAKEN` (409) — Another user already has this email |

## [SYSTEM] System - Private

| Method | Path | Operation | Auth | Response (`data`) | Declared errors |
|--------|------|-----------|------|-------------------|-----------------|
| `POST` | `/api/v1/private/jobs/ping` | `private_enqueue_ping_job` | — | `JobEnqueued` | — |
| `GET` | `/api/v1/private/ping` | `private_ping` | — | `MessageResponse` | — |
| `POST` | `/api/v1/private/users` | `private_create_user` | — | `UserPublic` | — |

## [SYSTEM] System - Utils

| Method | Path | Operation | Auth | Response (`data`) | Declared errors |
|--------|------|-----------|------|-------------------|-----------------|
| `GET` | `/api/v1/utils/health-check` | `utils_health_check` | — | `boolean` | — |
| `GET` | `/api/v1/utils/ready` | `utils_ready` | — | `ReadyReport` | `SYSTEM_NOT_READY` (503) — The database is unreachable; meta.details lists each check |

## Response codes

Every value `code` can take. The status-derived ones are the fallback for a failure that has no business
code of its own; the module ones name an outcome a client may want to branch on. Neither list is a
message: the human-readable text is `meta.message`.

### Shared

- `BAD_REQUEST`
- `CONFLICT`
- `FORBIDDEN`
- `INTERNAL_SERVER_ERROR`
- `METHOD_NOT_ALLOWED`
- `NOT_FOUND`
- `PAYLOAD_TOO_LARGE`
- `SERVICE_UNAVAILABLE`
- `SUCCESS`
- `TOO_MANY_REQUESTS`
- `UNAUTHORIZED`
- `UNSUPPORTED_MEDIA_TYPE`
- `VALIDATION_FAILED`

### Per module

**Auth**

- `AUTH_BAD_CREDENTIALS`
- `AUTH_INACTIVE_USER`
- `AUTH_TOO_MANY_ATTEMPTS`

**System**

- `SYSTEM_NOT_READY`

**User**

- `USER_EMAIL_TAKEN`

