import { ApiError } from '$lib/modules/base/utils/api-error';
import type { ResponseCode } from '$lib/api/schema';

type Envelope = {
	code: ResponseCode;
	data: unknown;
	meta: { message?: string; request_id?: string };
};

/**
 * Returns the payload of a backend's answer, or throws an `ApiError`.
 *
 * Rust and .NET wrap it in `{code, data, meta}`. Fast, Hono, Elysia and Go send the payload bare
 * and describe a failure as `{detail}`.
 */
export async function readApi<T = void>(res: Response, fallback: string): Promise<T> {
	if (res.status === 204) return undefined as T;

	const body: unknown = await res.json().catch(() => undefined);
	const envelope = isEnvelope(body) ? body : undefined;

	if (!res.ok || body === undefined) {
		const message = envelope ? envelope.meta.message : detailMessage(body);
		throw new ApiError(message ?? fallback, res.status, envelope?.code, envelope?.meta.request_id);
	}
	return (envelope ? envelope.data : body) as T;
}

function isEnvelope(body: unknown): body is Envelope {
	if (typeof body !== 'object' || body === null || !('data' in body)) return false;
	const { code, meta } = body as Partial<Envelope>;
	return typeof code === 'string' && typeof meta === 'object' && meta !== null;
}

/** `detail` is a string, or FastAPI's list of `{msg}` objects for a validation failure. */
function detailMessage(body: unknown): string | undefined {
	const detail = (body as { detail?: unknown } | null | undefined)?.detail;
	if (typeof detail === 'string') return detail;
	if (Array.isArray(detail)) return detail.map((item) => String(item?.msg ?? item)).join(', ');
	return undefined;
}
