import { apiBaseUrl } from '$lib/config/backend';
import { readApi } from '$lib/modules/base/utils/api';
import { authFetch } from '$lib/modules/base/utils/auth-fetch';
import type { UserCreate, UserPublic, UserUpdate, UsersPublic } from '$lib/api/schema';

/** The backend's `UserPublic`, generated into `$lib/api/schema` by `api types`. */
export type ManagedUser = UserPublic;

/** Tolerates a backend that leaves a field out (Fast, Hono and Elysia do); .NET sends all of them. */
function parseUser(data: Partial<UserPublic>): ManagedUser {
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
	const list = await readApi<UsersPublic>(res, 'Failed to load users');
	return list.data.map(parseUser);
}

export async function createUser(
	token: string,
	data: UserCreate
): Promise<ManagedUser> {
	const res = await authFetch(token, `${apiBaseUrl()}/base/users/admin`, {
		method: 'POST',
		headers: { 'Content-Type': 'application/json' },
		body: JSON.stringify(data)
	});
	return parseUser(await readApi<UserPublic>(res, 'Failed to create user'));
}

export async function updateUser(
	token: string,
	userId: string,
	data: UserUpdate
): Promise<ManagedUser> {
	const res = await authFetch(token, `${apiBaseUrl()}/base/users/${userId}/admin`, {
		method: 'PATCH',
		headers: { 'Content-Type': 'application/json' },
		body: JSON.stringify(data)
	});
	return parseUser(await readApi<UserPublic>(res, 'Failed to update user'));
}

export async function deleteUser(token: string, userId: string): Promise<void> {
	const res = await authFetch(token, `${apiBaseUrl()}/base/users/${userId}/admin`, {
		method: 'DELETE'
	});
	await readApi(res, 'Failed to delete user');
}
