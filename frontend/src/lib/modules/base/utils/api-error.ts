export class ApiError extends Error {
	readonly status: number;
	/** What to branch on, such as `USER_EMAIL_TAKEN`. A bare backend sends none. */
	readonly code?: string;
	/** Finds the request in the server's logs. */
	readonly requestId?: string;

	constructor(message: string, status: number, code?: string, requestId?: string) {
		super(message);
		this.name = 'ApiError';
		this.status = status;
		this.code = code;
		this.requestId = requestId;
	}
}
