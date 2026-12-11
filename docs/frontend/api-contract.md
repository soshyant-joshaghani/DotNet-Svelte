# API contract

Every JSON answer under `/api/v1` is `{code, data, meta}`. The wire rules shared by every FoxG kit (the codes, the
`meta` fields, what stays bare) are in [CONTRACT.md](../../../../../CONTRACT.md#response-shape); this page is what a
client of **this** backend needs, including the parts that are particular to it. The endpoint list is
[`api-endpoints.md`](api-endpoints.md) and the types are [`schema.ts`](../../frontend/src/lib/api/schema.ts), both
generated.

## 1. One envelope, every answer

```json
{ "code": "SUCCESS", "data": { }, "meta": { "request_id": "...", "timestamp": "...", "status": 200 } }
```

| Field | Success | Failure |
|-------|---------|---------|
| `code` | `SUCCESS` | a business code (`USER_EMAIL_TAKEN`) or one derived from the status (`NOT_FOUND`) |
| `data` | the payload named in `api-endpoints.md` | always `null` |
| `meta.request_id` | the request's id | the same |
| `meta.message` | absent | one English sentence for a log or an operator |
| `meta.field` | absent | the offending input field, when one input is at fault |
| `meta.details` | absent | extra facts for that code (for example the state of each check on a 503) |

`meta.request_id` is the `X-Correlation-Id` response header (exposed to browsers through CORS) and is on every log line
of the request. A job the request queues carries it too, so the worker's log lines for that job show it.

## 2. Response codes

The catalogue is at the end of [`api-endpoints.md`](api-endpoints.md) and is the `ResponseCode` union in `schema.ts`.

- **Status-derived codes** are the fallback for a failure with no code of its own: `BAD_REQUEST` (400),
  `UNAUTHORIZED` (401), `FORBIDDEN` (403), `NOT_FOUND` (404), `METHOD_NOT_ALLOWED` (405), `CONFLICT` (409),
  `PAYLOAD_TOO_LARGE` (413), `UNSUPPORTED_MEDIA_TYPE` (415), `VALIDATION_FAILED` (422), `TOO_MANY_REQUESTS` (429),
  `SERVICE_UNAVAILABLE` (503) and `INTERNAL_SERVER_ERROR` (other 5xx).
- **Business codes** name an outcome a client may branch on, `MODULE_WHAT_HAPPENED`, from that module's
  `*ResponseCodes` class: `AUTH_BAD_CREDENTIALS`, `AUTH_INACTIVE_USER`, `AUTH_TOO_MANY_ATTEMPTS`, `USER_EMAIL_TAKEN`,
  `SYSTEM_NOT_READY`. A code is never renamed: clients compare it.

An endpoint lists the business errors it can answer with in the "Declared errors" column of `api-endpoints.md`. The list
is documentation, not a promise of completeness.

## 3. The exceptions

| Endpoint | Answers | Why |
|----------|---------|-----|
| `POST /base/login/access-token` (success only) | `{"access_token": "...", "token_type": "bearer"}` | RFC 6749 fixes the token response and Swagger's Authorize button reads it. Its failures are enveloped. |

An error is always enveloped, including the failures of the endpoint above, so "parse the envelope when the call
failed" needs no condition. A body the server could not parse is a `422 VALIDATION_FAILED`.

## 4. Statuses

| Status | When |
|--------|------|
| 200 / 201 / 204 | success; 204 has no body |
| 400 | a refused business request (`AUTH_BAD_CREDENTIALS`, `USER_EMAIL_TAKEN`, ...) |
| 401 | no token, a bad or expired token, or a token whose user changed password or was deactivated; sign in again. Carries `WWW-Authenticate: Bearer` |
| 403 | signed in, but not allowed |
| 404 / 405 / 415 | no such route or resource, wrong method, wrong content type |
| 409 | the request clashes with what is stored |
| 422 | the input is invalid; `meta.field` names the field when one is at fault |
| 429 | too many requests; see section 6 |
| 503 | a dependency is down (the queue, or `/utils/ready`); retry later |
| 500 | a bug; the body is `Internal Server Error` and nothing internal, quote `meta.request_id` |

## 5. Authentication

`POST /base/login/access-token` takes an `application/x-www-form-urlencoded` body with `username` (the email) and
`password` and answers a bearer token. Send it as `Authorization: Bearer <token>`.

- The token is a JWT valid for `ACCESS_TOKEN_EXPIRE_MINUTES`. It carries the user's **security stamp**, which changes
  when a superuser sets the user's password or deactivates the account. Every token issued before that is answered
  `401 "Could not validate credentials"` from then on. There is no logout endpoint and no refresh: sign in again.
- A client treats every 401 as "the session is over": drop the token and show the sign-in page.
- Login failures are `400` with `AUTH_BAD_CREDENTIALS` (an unknown email and a wrong password answer the same, and take
  the same time) or `AUTH_INACTIVE_USER`.

## 6. Rate limiting

Sign-in is limited so a password cannot be guessed. Wrong passwords are counted in a 15 minute window, per email and
per client address: 10 for one email, 30 for one address across all emails. Past the limit login answers
`429 AUTH_TOO_MANY_ATTEMPTS` until the window passes, **even for the right password**. A successful sign-in does not
use the budget. If Redis is down the limit is not enforced (it fails open, so an outage never locks users out).

The client address is read from `X-Forwarded-For`, counted from the right as many entries as there are trusted
proxies (`TRUSTED_PROXY_HOPS`, 1 behind Traefik). A caller cannot choose its own address by sending the header.

## 7. Health and readiness

| Endpoint | Answers |
|----------|---------|
| `GET /utils/health-check` | `true` while the process runs (the same on every FoxG kit) |
| `GET /utils/ready` | `{status, checks}` where `status` is `ok`, `degraded` or `down` and `checks` has `database`, `redis` and `worker` (`ok`, `degraded` or `down`) |

`/utils/ready` answers `503 SYSTEM_NOT_READY` (with the checks in `meta.details`) only when PostgreSQL is unreachable.
Redis or the worker missing is `200` with `status: "degraded"`: the API still serves. The worker is alive while its
heartbeat key is fresh. Both are public and say statuses only; the reason of a failing check goes to the server log.

## 8. Conventions

- Ids are UUIDs, times are ISO 8601 UTC, fields are `snake_case`.
- An update (`PATCH`) changes only the properties present in the body; `full_name: null` clears it. A name is
  trimmed, and a blank one is stored as `null`.
- Paginated lists take `skip` and `limit` and answer `{data, count}`.

## 9. Error handling in the client

`$lib/modules/base/utils/api.ts` (`readApi`) hands back `data` on success and throws an `ApiError` on failure, with
the message, the HTTP `status`, the `code` (typed as the generated `ResponseCode`) and the `requestId`. Branch on
`error.code`, show `error.message` only to developers, and show `requestId` somewhere a user can copy it.

```ts
try {
  await createUser(token, body);
} catch (e) {
  if (e instanceof ApiError && e.code === 'USER_EMAIL_TAKEN') showEmailTaken();
  else throw e;
}
```

`readApi` also accepts a bare body with `{"detail"}` errors, which keeps the client usable over the other FoxG
backends.

## 10. Generated types

`frontend/src/lib/api/schema.ts` has one type per request or response record (`NotePublic`, `UserUpdate`, ...), the
`ResponseCode` union, `ApiEnvelope<T>`, and `Endpoints`, a map from operation id to path, method, params, body and
response. Feature `api.ts` files import their shapes from it instead of redeclaring them. Regenerate with
`__ctrl__\dotnet-svelte-ctrl.bat api types` after any change to the API.

## For backend authors

An endpoint returns its DTO and never builds the envelope (`EnvelopeFilter` wraps it); it fails by throwing
`AppException`, which `ErrorHandlingMiddleware` writes as the failure.

| You want | Write |
|----------|-------|
| A failure whose status says enough | `AppException.NotFound("Note not found")` |
| A failure a client has to tell apart | `AppException.Conflict("...", UserResponseCodes.EmailTaken)` with the constant in the module's `*ResponseCodes` class |
| To name the bad input | `AppException.Invalid("Title cannot be empty", field: "title")` |
| To add facts | `AppException.TooManyRequests("...", code, details: new Dictionary<string, object?> { ["retry_after"] = 30 })` |
| To document a business error | `.WithErrors(new ApiErrorDoc(Code, 409, "when it happens"))` on the route |
| Another success status | `Results.Json(dto, Json.Options, statusCode: 201)`; it is still wrapped |
| A body an outside standard fixes | `.ExcludeFromEnvelope("why")` on the route, and add it to section 3 |

Every factory (`BadRequest`, `Forbidden`, `NotFound`, `Conflict`, `Invalid`, `TooManyRequests`, `Unavailable`) takes
`(detail, code?, field?, details?)`. Anything that is not an `AppException` becomes a plain 500 and is logged.
