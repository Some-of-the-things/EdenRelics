import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { environment } from '../../../environments/environment';
import { RegisterPageComponent } from '../register/register-page.component';
import { AuthService } from '../../services/auth.service';
import { SocialLoginComponent } from '../../components/social-login/social-login.component';
import { AdminLoginComponent } from './admin-login.component';

@Component({ selector: 'app-social-login', template: '' })
class SocialLoginStubComponent {}

@Component({ template: 'account page' })
class AccountStubComponent {}

const EVENT = { provider: 'google', idToken: 'google-token' };
const SESSION = {
  token: 'jwt',
  user: { id: '1', email: 'a@b.c', firstName: 'A', lastName: 'B', role: 'Customer', emailVerified: true },
};

describe('Social sign-in with two-factor on', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([
          { path: 'login', component: AdminLoginComponent },
          { path: 'register', component: RegisterPageComponent },
          { path: 'account', component: AccountStubComponent },
        ]),
      ],
    });
    for (const page of [AdminLoginComponent, RegisterPageComponent]) {
      TestBed.overrideComponent(page, {
        remove: { imports: [SocialLoginComponent] },
        add: { imports: [SocialLoginStubComponent] },
      });
    }
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    http.verify();
    localStorage.clear();
  });

  const answer = (body: object) => http.expectOne(`${environment.apiUrl}/api/auth/external-login`).flush(body);

  it('asks for the code on the sign-in page and stores no session', async () => {
    const harness = await RouterTestingHarness.create();
    const page = await harness.navigateByUrl('/login', AdminLoginComponent);

    page.onSocialLogin(EVENT);
    answer({ mfaRequired: true, mfaToken: 'challenge' });
    await harness.fixture.whenStable();
    harness.detectChanges();

    expect(harness.routeNativeElement?.textContent).toContain('Two-Factor Authentication');
    expect(localStorage.getItem('eden_token')).toBeNull();
    expect(TestBed.inject(AuthService).isAuthenticated()).toBe(false);
  });

  it('hands over from the register page to the code step, which completes the sign-in', async () => {
    const harness = await RouterTestingHarness.create();
    const register = await harness.navigateByUrl('/register', RegisterPageComponent);

    register.onSocialLogin(EVENT);
    answer({ mfaRequired: true, mfaToken: 'challenge' });
    await harness.fixture.whenStable();
    harness.detectChanges();

    expect(TestBed.inject(Router).url).toBe('/login');
    expect(harness.routeNativeElement?.textContent).toContain('Two-Factor Authentication');

    const login = harness.routeDebugElement?.componentInstance as AdminLoginComponent;
    login.mfaCode = '123456';
    login.submit();
    const verify = http.expectOne(`${environment.apiUrl}/api/auth/mfa-verify`);
    expect(verify.request.body).toEqual({ mfaToken: 'challenge', code: '123456' });
    verify.flush(SESSION);
    expect(localStorage.getItem('eden_token')).toBe('jwt');
  });

  it('signs straight in when two-factor is off', async () => {
    const harness = await RouterTestingHarness.create();
    const page = await harness.navigateByUrl('/login', AdminLoginComponent);

    page.onSocialLogin(EVENT);
    answer(SESSION);
    await harness.fixture.whenStable();

    expect(localStorage.getItem('eden_token')).toBe('jwt');
    expect(TestBed.inject(Router).url).toBe('/account');
  });
});
