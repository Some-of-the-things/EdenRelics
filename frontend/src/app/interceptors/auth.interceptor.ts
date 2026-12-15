import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject, PLATFORM_ID } from '@angular/core';
import { isPlatformBrowser } from '@angular/common';
import { catchError, switchMap, throwError } from 'rxjs';
import { environment } from '../../environments/environment';
import { AuthService } from '../services/auth.service';

/**
 * Sends the stored token with API calls and, when one is refused as signed out (401), renews
 * the token once and retries the call.
 *
 * Renewal goes through AuthService.refreshSession, which shares one renewal between every call
 * refused at the same time and gives up after a timeout. The old module-level `isRefreshing`
 * flag did neither: a second call refused mid-renewal failed outright, and a renewal that never
 * answered left the flag set, so no later 401 was ever retried again.
 */
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const platformId = inject(PLATFORM_ID);

  if (!isPlatformBrowser(platformId)) return next(req);
  if (!req.url.startsWith(environment.apiUrl)) return next(req);

  const token = localStorage.getItem('eden_token');
  if (!token) return next(req);

  const authedReq = req.clone({ setHeaders: { Authorization: `Bearer ${token}` } });

  // Don't intercept the refresh call itself
  if (req.url.includes('/auth/refresh')) return next(authedReq);

  const auth = inject(AuthService);

  return next(authedReq).pipe(
    catchError((err: unknown) => {
      if (!(err instanceof HttpErrorResponse) || err.status !== 401) {
        return throwError(() => err);
      }
      return auth.refreshSession().pipe(
        // The retry goes straight to `next`, so a second 401 is returned, not renewed again.
        switchMap((res) => next(req.clone({ setHeaders: { Authorization: `Bearer ${res.token}` } }))),
        catchError((refreshErr: unknown) => {
          // Only a refused renewal ends the session; a timeout or network error leaves it for
          // the next attempt. Either way the caller sees the original 401, which reads as
          // "your session has expired".
          if (refreshErr instanceof HttpErrorResponse && refreshErr.status === 401) {
            auth.logout();
          }
          return throwError(() => err);
        }),
      );
    })
  );
};
