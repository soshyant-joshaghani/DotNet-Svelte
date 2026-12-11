import { describe, expect, it } from 'vitest';
import { ApiError } from '$lib/modules/base/utils/api-error';
import { readApi } from '$lib/modules/base/utils/api';
import type { ApiEnvelope, ResponseCode } from '$lib/api/schema';

const meta = { request_id: 'req-1', timestamp: '2026-12-11T00:00:00Z', status: 200 };

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });
}

describe('readApi', () => {
  it('unwraps data from a success envelope', async () => {
    const body: ApiEnvelope<{ id: string }> = { code: 'SUCCESS', data: { id: 'a' }, meta };
    expect(await readApi<{ id: string }>(json(body), 'failed')).toEqual({ id: 'a' });
  });

  it('returns undefined for a 204', async () => {
    expect(await readApi(new Response(null, { status: 204 }), 'failed')).toBeUndefined();
  });

  it('throws an ApiError carrying the code, message and request id of a failure', async () => {
    const code: ResponseCode = 'AUTH_TOO_MANY_ATTEMPTS';
    const res = json({ code, data: null, meta: { ...meta, status: 429, message: 'Too many failed sign-in attempts.' } }, 429);

    const error = await readApi(res, 'fallback').catch((e: unknown) => e);

    expect(error).toBeInstanceOf(ApiError);
    expect(error).toMatchObject({
      status: 429,
      code: 'AUTH_TOO_MANY_ATTEMPTS',
      message: 'Too many failed sign-in attempts.',
      requestId: 'req-1'
    });
  });

  it('still reads the bare {detail} errors of the other backends', async () => {
    const error = await readApi(json({ detail: 'Not Found' }, 404), 'fallback').catch((e: unknown) => e);

    expect(error).toMatchObject({ status: 404, message: 'Not Found', code: undefined });
  });

  it('uses the fallback when there is no body', async () => {
    const error = await readApi(new Response('', { status: 500 }), 'fallback').catch((e: unknown) => e);

    expect(error).toMatchObject({ status: 500, message: 'fallback' });
  });
});
