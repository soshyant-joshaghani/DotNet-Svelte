// Generated from the backend's OpenAPI document by `__ctrl__\dotnet-svelte-ctrl.bat api types`. Do not edit by hand:
// the shapes come from the C# request and response records in backend/src, so a type that compiles here is a type the
// backend actually sends. Re-run that command after changing a record, and commit the result.
//
// The contract these types describe is documented in docs/frontend/api-contract.md; the endpoint index is docs/frontend/api-endpoints.md.

/**
 * Every code the backend can answer with. Branch on `code`, never on the message — and because this union
 * is closed, a code that does not exist is a compile error rather than a branch that never runs.
 */
export type ResponseCode =
  | "AUTH_BAD_CREDENTIALS"
  | "AUTH_INACTIVE_USER"
  | "AUTH_TOO_MANY_ATTEMPTS"
  | "BAD_REQUEST"
  | "CONFLICT"
  | "FORBIDDEN"
  | "INTERNAL_SERVER_ERROR"
  | "METHOD_NOT_ALLOWED"
  | "NOT_FOUND"
  | "PAYLOAD_TOO_LARGE"
  | "SERVICE_UNAVAILABLE"
  | "SUCCESS"
  | "SYSTEM_NOT_READY"
  | "TOO_MANY_REQUESTS"
  | "UNAUTHORIZED"
  | "UNSUPPORTED_MEDIA_TYPE"
  | "USER_EMAIL_TAKEN"
  | "VALIDATION_FAILED";

/**
 * A success. `code` is always `'SUCCESS'`, the payload is in `data`, and `meta` carries the request id,
 * the timestamp and the status. Errors are `ApiErrorEnvelope` instead (docs/frontend/api-contract.md §1).
 */
export type ApiEnvelope<T> = {
  code: 'SUCCESS';
  data: T;
  meta: ResponseMeta;
};

// ──────────────────────────────────────────────────────────────────────────────────────────────────────────────
// Request and response shapes, one per C# record.
// ──────────────────────────────────────────────────────────────────────────────────────────────────────────────

/** A failed answer. `data` is always null; `code` says what happened and `meta.message` says it in words. */
export type ApiErrorEnvelope = {
  /** The error code: a business code such as USER_EMAIL_TAKEN, or one derived from the status. */
  code: ResponseCode;
  data: null;
  meta: ResponseMeta;
};

export type JobEnqueued = {
  job_id: string;
  message: string;
};

/** Documents the urlencoded login form in OpenAPI; the endpoint reads the form itself. */
export type LoginForm = {
  username: string;
  password: string;
};

export type MessageResponse = {
  message: string;
};

export type NoteCreate = {
  title: string;
  content?: string;
};

export type NotePublic = {
  id: string;
  title: string;
  content: string;
  owner_id: string;
  created_at: string;
  updated_at: string;
};

export type NoteUpdate = {
  title?: string | null;
  content?: string | null;
};

export type PrivateUserCreate = {
  email: string;
  password: string;
  full_name?: string | null;
};

/** What `/utils/ready` says: the overall status and one status per dependency (ok, degraded or down). */
export type ReadyReport = {
  status: string;
  checks: Record<string, string>;
};

/** Facts about the answer rather than in it. request_id, timestamp and status are always present. */
export type ResponseMeta = {
  /**
   * The request's id, also in the X-Correlation-Id header and on every log line of the request (and of a job it
   * queued). Quote it in a bug report.
   */
  request_id: string | null;
  timestamp: string;
  status: number;
  /** Errors only: one English sentence, for a log or an operator. Branch on `code`, not on this. */
  message?: string;
  /** Validation errors: the offending input field, in wire spelling. */
  field?: string;
  /** Extra facts for this code, documented with the code. */
  details?: Record<string, unknown>;
};

export type Token = {
  access_token: string;
  token_type?: string;
};

export type UserCreate = {
  email: string;
  password: string;
  is_active?: boolean;
  is_superuser?: boolean;
  full_name?: string | null;
};

export type UserPublic = {
  id: string;
  email: string;
  is_active: boolean;
  is_superuser: boolean;
  full_name: string | null;
};

export type UsersPublic = {
  data: UserPublic[];
  count: number;
};

/** Partial update: only properties present in the request body change (null full_name clears it). */
export type UserUpdate = {
  email?: string | null;
  password?: string | null;
  is_active?: boolean | null;
  is_superuser?: boolean | null;
  full_name?: string | null;
};

// ──────────────────────────────────────────────────────────────────────────────────────────────────────────────
// The same types without the `Public` suffix, for readable imports: `import type { Area } from ...`.
// ──────────────────────────────────────────────────────────────────────────────────────────────────────────────

export type Note = NotePublic;
export type User = UserPublic;
export type Users = UsersPublic;

// ──────────────────────────────────────────────────────────────────────────────────────────────────────────────
// Every endpoint: its path, what it takes and what its `data` holds. `void` means an empty 204.
// ──────────────────────────────────────────────────────────────────────────────────────────────────────────────

export type Endpoints = {
  auth_login_access_token: {
    path: "/api/v1/base/login/access-token";
    method: "POST";
    tag: "[BASE] Auth";
    auth: false;
    body: LoginForm;
    response: Token;
  };
  auth_login_me: {
    path: "/api/v1/base/login/me";
    method: "GET";
    tag: "[BASE] Auth";
    auth: true;
    response: UserPublic;
  };
  private_create_user: {
    path: "/api/v1/private/users";
    method: "POST";
    tag: "[SYSTEM] System - Private";
    auth: false;
    body: PrivateUserCreate;
    response: UserPublic;
  };
  private_enqueue_ping_job: {
    path: "/api/v1/private/jobs/ping";
    method: "POST";
    tag: "[SYSTEM] System - Private";
    auth: false;
    query: {
      message?: string;
    };
    response: JobEnqueued;
  };
  private_ping: {
    path: "/api/v1/private/ping";
    method: "GET";
    tag: "[SYSTEM] System - Private";
    auth: false;
    response: MessageResponse;
  };
  sample_create_note: {
    path: "/api/v1/sample/notes";
    method: "POST";
    tag: "[APPS] Sample";
    auth: true;
    body: NoteCreate;
    response: NotePublic;
  };
  sample_delete_note: {
    path: "/api/v1/sample/notes/{id}";
    method: "DELETE";
    tag: "[APPS] Sample";
    auth: true;
    params: {
      id: string;
    };
    response: void;
  };
  sample_list_notes: {
    path: "/api/v1/sample/notes";
    method: "GET";
    tag: "[APPS] Sample";
    auth: true;
    response: NotePublic[];
  };
  sample_read_note: {
    path: "/api/v1/sample/notes/{id}";
    method: "GET";
    tag: "[APPS] Sample";
    auth: true;
    params: {
      id: string;
    };
    response: NotePublic;
  };
  sample_root: {
    path: "/api/v1/sample";
    method: "GET";
    tag: "[APPS] Sample";
    auth: false;
    response: MessageResponse;
  };
  sample_update_note: {
    path: "/api/v1/sample/notes/{id}";
    method: "PATCH";
    tag: "[APPS] Sample";
    auth: true;
    params: {
      id: string;
    };
    body: NoteUpdate;
    response: NotePublic;
  };
  users_create: {
    path: "/api/v1/base/users/admin";
    method: "POST";
    tag: "[SUPERADMIN] Core - User Management";
    auth: true;
    body: UserCreate;
    response: UserPublic;
  };
  users_delete: {
    path: "/api/v1/base/users/{id}/admin";
    method: "DELETE";
    tag: "[SUPERADMIN] Core - User Management";
    auth: true;
    params: {
      id: string;
    };
    response: MessageResponse;
  };
  users_get: {
    path: "/api/v1/base/users/{id}/admin";
    method: "GET";
    tag: "[SUPERADMIN] Core - User Management";
    auth: true;
    params: {
      id: string;
    };
    response: UserPublic;
  };
  users_list: {
    path: "/api/v1/base/users/admin";
    method: "GET";
    tag: "[SUPERADMIN] Core - User Management";
    auth: true;
    query: {
      skip?: number;
      limit?: number;
    };
    response: UsersPublic;
  };
  users_update: {
    path: "/api/v1/base/users/{id}/admin";
    method: "PATCH";
    tag: "[SUPERADMIN] Core - User Management";
    auth: true;
    params: {
      id: string;
    };
    body: UserUpdate;
    response: UserPublic;
  };
  utils_health_check: {
    path: "/api/v1/utils/health-check";
    method: "GET";
    tag: "[SYSTEM] System - Utils";
    auth: false;
    response: boolean;
  };
  utils_ready: {
    path: "/api/v1/utils/ready";
    method: "GET";
    tag: "[SYSTEM] System - Utils";
    auth: false;
    response: ReadyReport;
  };
};

/** The operation ids of `Endpoints`. */
export type OperationId = keyof Endpoints;

/** What an operation answers with, unwrapped: `EndpointResponse<'list_areas'>` is `AreaPublic[]`. */
export type EndpointResponse<K extends OperationId> = Endpoints[K]['response'];

/** What an operation's request body has to be, for the operations that take one. */
export type EndpointBody<K extends OperationId> = Endpoints[K] extends { body: infer B } ? B : never;
