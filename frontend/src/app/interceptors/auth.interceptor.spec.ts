import { TestBed } from '@angular/core/testing';
import { HttpClient, HttpErrorResponse, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { authInterceptor } from './auth.interceptor';
import { AuthService } from '../services/auth.service';
import { environment } from '../../environments/environment';

describe('authInterceptor', () => {
  const DAY = 24 * 60 * 60 * 1000;
  const user = { id: '1', email: 'a@b.c', firstName: 'A', lastName: 'B', role: 'Admin', emailVerified: true };
  const refreshUrl = `${environment.apiUrl}/api/auth/refresh`;
  const productUrl = `${environment.apiUrl}/api/products/abc`;

  function tokenExpiringAt(when: number, tag = 'x'): string {
    const payload = btoa(JSON.stringify({ sub: '1', exp: Math.floor(when / 1000), tag }));
    return `${btoa(JSON.stringify({ alg: 'HS256' }))}.${payload}.sig`;
  }

  let http: HttpClient;
  let backend: HttpTestingController;
  let auth: AuthService;
  const stale = tokenExpiringAt(Date.now() + 2 * DAY, 'stale');
  const fresh = tokenExpiringAt(Date.now() + 7 * DAY, 'fresh');

  beforeEach(() => {
    localStorage.clear();
    // A token that is not yet due for renewal, so session restore makes no calls of its own.
    localStorage.setItem('eden_token', stale);
    localStorage.setItem('eden_user', JSON.stringify(user));
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(withInterceptors([authInterceptor])), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpClient);
    backend = TestBed.inject(HttpTestingController);
    auth = TestBed.inject(AuthService);
  });

  afterEach(() => backend.verify());

  const refused = () => ({ status: 401, statusText: 'Unauthorized' });

  it('renews once and retries a call refused as signed out', () => {
    let result: unknown;
    http.put(productUrl, { status: 'sold' }).subscribe((r) => (result = r));

    backend.expectOne(productUrl).flush(null, refused());
    backend.expectOne(refreshUrl).flush({ token: fresh, user });
    const retry = backend.expectOne(productUrl);
    expect(retry.request.headers.get('Authorization')).toBe(`Bearer ${fresh}`);
    retry.flush({ ok: true });

    expect(result).toEqual({ ok: true });
    expect(localStorage.getItem('eden_token')).toBe(fresh);
  });

  it('shares one renewal between two calls refused together, and retries both', () => {
    const results: unknown[] = [];
    http.put(productUrl, {}).subscribe((r) => results.push(r));
    http.get(`${environment.apiUrl}/api/orders`).subscribe((r) => results.push(r));

    backend.expectOne(productUrl).flush(null, refused());
    backend.expectOne(`${environment.apiUrl}/api/orders`).flush(null, refused());
    backend.expectOne(refreshUrl).flush({ token: fresh, user });

    backend.expectOne(productUrl).flush('saved');
    backend.expectOne(`${environment.apiUrl}/api/orders`).flush('orders');
    expect(results.sort()).toEqual(['orders', 'saved']);
  });

  it('signs out when the renewal is refused, and reports the original 401', () => {
    let error: HttpErrorResponse | undefined;
    http.put(productUrl, {}).subscribe({ error: (e: HttpErrorResponse) => (error = e) });

    backend.expectOne(productUrl).flush(null, refused());
    backend.expectOne(refreshUrl).flush({ message: 'Token too old to refresh.' }, refused());

    expect(error?.status).toBe(401);
    expect(error?.url).toBe(productUrl);
    expect(auth.isAuthenticated()).toBe(false);
  });

  it('keeps the session when the renewal fails for a non-auth reason, and tries again next time', () => {
    http.put(productUrl, {}).subscribe({ error: () => undefined });
    backend.expectOne(productUrl).flush(null, refused());
    backend.expectOne(refreshUrl).flush(null, { status: 503, statusText: 'Unavailable' });
    expect(auth.isAuthenticated()).toBe(true);

    // The old flag could stay stuck here and skip renewal for good. This call must renew.
    let result: unknown;
    http.put(productUrl, {}).subscribe((r) => (result = r));
    backend.expectOne(productUrl).flush(null, refused());
    backend.expectOne(refreshUrl).flush({ token: fresh, user });
    backend.expectOne(productUrl).flush('saved');
    expect(result).toBe('saved');
  });

  it('does not renew again when the retried call is refused too', () => {
    let error: HttpErrorResponse | undefined;
    http.put(productUrl, {}).subscribe({ error: (e: HttpErrorResponse) => (error = e) });

    backend.expectOne(productUrl).flush(null, refused());
    backend.expectOne(refreshUrl).flush({ token: fresh, user });
    backend.expectOne(productUrl).flush(null, refused());

    expect(error?.status).toBe(401);
    backend.expectNone(refreshUrl);
  });

  it('passes other failures straight through', () => {
    let error: HttpErrorResponse | undefined;
    http.put(productUrl, {}).subscribe({ error: (e: HttpErrorResponse) => (error = e) });
    backend.expectOne(productUrl).flush({ error: 'Bad' }, { status: 400, statusText: 'Bad Request' });
    expect(error?.status).toBe(400);
    backend.expectNone(refreshUrl);
  });
});
