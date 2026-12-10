import { browser } from '$app/environment';
import { toSameOriginApiUrl } from '$lib/config/api-url';
import { apiBaseUrl } from '$lib/config/backend';
import type { AuthUser } from '$lib/modules/base/stores/auth';
import { readApi } from '$lib/modules/base/utils/api';
import { authFetch } from '$lib/modules/base/utils/auth-fetch';

export async function fetchCurrentUser(token: string): Promise<AuthUser> {
	const res = await authFetch(token, `${apiBaseUrl()}/base/login/me`);
	return readApi(res, 'Failed to fetch user profile');
}

export async function loginWithPassword(email: string, password: string): Promise<string> {
	const formData = new URLSearchParams();
	formData.append('username', email);
	formData.append('password', password);

	const response = await fetch(toSameOriginApiUrl(`${apiBaseUrl()}/base/login/access-token`), {
		method: 'POST',
		headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
		body: formData.toString()
	});

	const token = await readApi<{ access_token: string }>(response, 'Invalid email or password');
	return token.access_token;
}

export async function signupWithPrivateRoute(
	email: string,
	password: string,
	fullName?: string
): Promise<void> {
	if (!browser) return;

	const response = await fetch(toSameOriginApiUrl(`${apiBaseUrl()}/private/users`), {
		method: 'POST',
		headers: { 'Content-Type': 'application/json' },
		body: JSON.stringify({
			email: email.trim(),
			password,
			...(fullName?.trim() ? { full_name: fullName.trim() } : {})
		})
	});
	await readApi(response, 'Sign up failed');
}
