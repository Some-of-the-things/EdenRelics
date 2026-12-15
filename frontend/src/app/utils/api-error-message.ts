/** Shown when the server refuses a call because the session has run out. */
export const SESSION_EXPIRED_MESSAGE =
  'Your session has expired. Please refresh the page (or sign in again) and try once more.';

/**
 * The message to show for a failed API call. The API reports problems as `{ error }` or
 * `{ message }`, depending on the controller, or as ASP.NET's `{ title }` for a model-binding
 * failure. Reading only `message` hid every `{ error }` behind the generic fallback.
 */
export function apiErrorMessage(err: unknown, fallback: string): string {
  const status = readStatus(err);
  if (status === 401) {
    return SESSION_EXPIRED_MESSAGE;
  }
  const body = err !== null && typeof err === 'object' ? (err as { error?: unknown }).error : undefined;
  if (typeof body === 'string' && body.trim() !== '' && !body.trimStart().startsWith('<')) {
    return body;
  }
  if (body !== null && typeof body === 'object') {
    for (const key of ['error', 'message', 'title'] as const) {
      const value = (body as Record<string, unknown>)[key];
      if (typeof value === 'string' && value.trim() !== '') {
        return value;
      }
    }
  }
  return fallback;
}

function readStatus(err: unknown): number | null {
  if (err === null || typeof err !== 'object') {
    return null;
  }
  const status = (err as { status?: unknown }).status;
  return typeof status === 'number' ? status : null;
}
