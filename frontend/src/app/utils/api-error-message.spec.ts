import { HttpErrorResponse } from '@angular/common/http';
import { apiErrorMessage, SESSION_EXPIRED_MESSAGE } from './api-error-message';

describe('apiErrorMessage', () => {
  const fail = (status: number, error: unknown) => new HttpErrorResponse({ status, error });

  it('says the session expired on a 401, whatever the body says', () => {
    expect(apiErrorMessage(fail(401, null), 'Failed.')).toBe(SESSION_EXPIRED_MESSAGE);
    expect(apiErrorMessage(fail(401, { message: 'Token too old' }), 'Failed.')).toBe(SESSION_EXPIRED_MESSAGE);
  });

  it('shows the server reason sent as { error }', () => {
    // How ProductsController reports problems; this used to fall through to the fallback.
    expect(apiErrorMessage(fail(400, { error: 'The public release must be in the future.' }), 'Failed.'))
      .toBe('The public release must be in the future.');
  });

  it('shows the server reason sent as { message }', () => {
    expect(apiErrorMessage(fail(400, { message: 'SKU in use.' }), 'Failed.')).toBe('SKU in use.');
  });

  it('shows the title of a model-binding failure', () => {
    expect(apiErrorMessage(fail(400, { title: 'One or more validation errors occurred.' }), 'Failed.'))
      .toBe('One or more validation errors occurred.');
  });

  it('shows a plain-text body but not an HTML error page', () => {
    expect(apiErrorMessage(fail(400, 'Bad thing'), 'Failed.')).toBe('Bad thing');
    expect(apiErrorMessage(fail(502, '<html><body>Bad gateway</body></html>'), 'Failed.')).toBe('Failed.');
  });

  it('falls back when there is nothing readable', () => {
    expect(apiErrorMessage(fail(500, null), 'Failed.')).toBe('Failed.');
    expect(apiErrorMessage(fail(500, { error: '' }), 'Failed.')).toBe('Failed.');
    expect(apiErrorMessage(new Error('boom'), 'Failed.')).toBe('Failed.');
    expect(apiErrorMessage(null, 'Failed.')).toBe('Failed.');
  });
});
