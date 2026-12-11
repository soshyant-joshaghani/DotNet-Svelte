import { apiBaseUrl } from '$lib/config/backend';
import { readApi } from '$lib/modules/base/utils/api';
import { ApiError } from '$lib/modules/base/utils/api-error';
import { authFetch } from '$lib/modules/base/utils/auth-fetch';
import { authStore } from '$lib/modules/base/stores/auth';
import type { NoteCreate, NotePublic, NoteUpdate } from '$lib/api/schema';

// The shapes are the backend's records, generated into `$lib/api/schema` by `api types`.
export type Note = NotePublic;
export type { NoteCreate, NoteUpdate };

function requireToken(): string {
	const token = authStore.getToken();
	if (!token) throw new ApiError('Not authenticated', 401);
	return token;
}

export async function listNotes(): Promise<Note[]> {
	const res = await authFetch(requireToken(), `${apiBaseUrl()}/sample/notes`);
	return readApi(res, `Failed to load notes (${res.status})`);
}

export async function createNote(data: NoteCreate): Promise<Note> {
	const res = await authFetch(requireToken(), `${apiBaseUrl()}/sample/notes`, {
		method: 'POST',
		headers: { 'Content-Type': 'application/json' },
		body: JSON.stringify(data)
	});
	return readApi(res, `Failed to create note (${res.status})`);
}

export async function updateNote(id: string, data: NoteUpdate): Promise<Note> {
	const res = await authFetch(requireToken(), `${apiBaseUrl()}/sample/notes/${id}`, {
		method: 'PATCH',
		headers: { 'Content-Type': 'application/json' },
		body: JSON.stringify(data)
	});
	return readApi(res, `Failed to update note (${res.status})`);
}

export async function deleteNote(id: string): Promise<void> {
	const res = await authFetch(requireToken(), `${apiBaseUrl()}/sample/notes/${id}`, {
		method: 'DELETE'
	});
	await readApi(res, `Failed to delete note (${res.status})`);
}
