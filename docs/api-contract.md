# API responses

Every JSON answer under `/api/v1` is `{code, data, meta}`. The wire rules (the codes, the `meta` fields, what stays bare) are in [CONTRACT.md](../../../../CONTRACT.md#response-shape). This page is how to write code that follows them.

## Backend

An endpoint returns its DTO and never builds the envelope:

```csharp
notes.MapGet("/{id}", (Guid id, HttpContext http, NoteService svc) => svc.GetAsync(http.CurrentUser(), id));
```

`EnvelopeFilter` wraps the success, and `ErrorHandlingMiddleware` writes a thrown `AppException` as the failure.

| You want | Write |
|----------|-------|
| A failure whose status says enough | `AppException.NotFound("Note not found")` |
| A failure a client has to tell apart | `AppException.Conflict("…", UserResponseCodes.EmailTaken)`, the constant in the module's `*ResponseCodes` class |
| To name the bad input | `AppException.Invalid("Title cannot be empty", "title")` |
| To add facts | `new AppException(429, "…", details: new Dictionary<string, object?> { ["retry_after"] = 30 })` |
| Another success status | `Results.Json(dto, Json.Options, statusCode: 201)`; it is still wrapped |
| An answer whose body an outside standard fixes | `.ExcludeFromEnvelope()` on the endpoint, and say so in CONTRACT.md |

A new business code is `MODULE_WHAT_HAPPENED`, lives in that module's `*ResponseCodes` class and in the table in CONTRACT.md. Never rename one: clients compare it.

Anything that is not an `AppException` becomes a plain 500 and is logged. Nothing internal belongs in a message.

## Finding a request in the logs

Every answer carries `X-Correlation-Id`, the same value as `meta.request_id`, and every log line of that request has it as `request_id`.

## Client

The Svelte client reads every answer through `$lib/modules/base/utils/api.ts`: it hands back `data`, and turns a failure into an `ApiError` with the message, status, `code` and request id. It also accepts a bare body with `{"detail"}` errors, which keeps the client usable over Fast, Elysia and Hono.
