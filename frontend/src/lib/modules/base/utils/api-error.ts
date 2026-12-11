import type { ResponseCode } from '$lib/api/schema';

export class ApiError extends Error {
	readonly status: number;
	/** What to branch on, such as `USER_EMAIL_TAKEN`. A bare backend sends none. */
	readonly code?: ResponseCode;
	/** Finds the request in the server's logs. */
	readonly requestId?: string;

	constructor(message: string, status: number, code?: ResponseCode, requestId?: string) {
		super(message);
		this.name = 'ApiError';
		this.status = status;
		this.code = code;
		this.requestId = requestId;
	}
}
