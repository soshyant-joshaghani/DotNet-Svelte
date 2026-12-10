import { apiBaseUrl } from '$lib/config/backend';
import { readApi } from '$lib/modules/base/utils/api';
import { authFetch } from '$lib/modules/base/utils/auth-fetch';

export type ManagedUser = {
	id: string;
	email: string;
	full_name: string | null;
	is_active: boolean;
	is_superuser: boolean;
};

function parseUser(data: Record<string, unknown>): ManagedUser {
	return {
		id: String(data.id),
		email: String(data.email),
		full_name: (data.full_name as string | null) ?? null,
		is_active: Boolean(data.is_active ?? true),
		is_superuser: Boolean(data.is_superuser ?? false)
	};
}

export async function listUsers(token: string): Promise<ManagedUser[]> {
	const res = await authFetch(token, `${apiBaseUrl()}/base/users/admin`);
	const list = await readApi<{ data: Record<string, unknown>[] }>(res, 'Failed to load users');
	return list.data.map(parseUser);
}

export async function createUser(
	token: string,
	data: {
		email: string;
		password: string;
		full_name?: string | null;
		is_active?: boolean;
		is_superuser?: boolean;
	}
): Promise<ManagedUser> {
	const res = await authFetch(token, `${apiBaseUrl()}/base/users/admin`, {
		method: 'POST',
		headers: { 'Content-Type': 'application/json' },
		body: JSON.stringify(data)
	});
	return parseUser(await readApi<Record<string, unknown>>(res, 'Failed to create user'));
}

export async function updateUser(
	token: string,
	userId: string,
	data: {
		email?: string;
		password?: string;
		full_name?: string | null;
		is_active?: boolean;
		is_superuser?: boolean;
	}
): Promise<ManagedUser> {
	const res = await authFetch(token, `${apiBaseUrl()}/base/users/${userId}/admin`, {
		method: 'PATCH',
		headers: { 'Content-Type': 'application/json' },
		body: JSON.stringify(data)
	});
	return parseUser(await readApi<Record<string, unknown>>(res, 'Failed to update user'));
}

export async function deleteUser(token: string, userId: string): Promise<void> {
	const res = await authFetch(token, `${apiBaseUrl()}/base/users/${userId}/admin`, {
		method: 'DELETE'
	});
	await readApi(res, 'Failed to delete user');
}
