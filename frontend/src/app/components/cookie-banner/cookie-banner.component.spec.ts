import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { CookieBannerComponent } from './cookie-banner.component';
import { AnalyticsService, COOKIE_CONSENT_KEY } from '../../services/analytics.service';

describe('CookieBannerComponent', () => {
  let loadTrackers: ReturnType<typeof vi.fn>;

  function create(): CookieBannerComponent {
    TestBed.configureTestingModule({
      imports: [CookieBannerComponent],
      providers: [provideRouter([]), { provide: AnalyticsService, useValue: { loadTrackers } }],
    });
    return TestBed.createComponent(CookieBannerComponent).componentInstance;
  }

  beforeEach(() => {
    localStorage.clear();
    TestBed.resetTestingModule();
    loadTrackers = vi.fn();
  });

  it('shows until the visitor answers', () => {
    expect(create().visible()).toBe(true);
  });

  it('starts analytics straight away on "Accept All"', () => {
    const banner = create();
    banner.acceptAll();
    expect(localStorage.getItem(COOKIE_CONSENT_KEY)).toBe('all');
    expect(loadTrackers).toHaveBeenCalledTimes(1);
    expect(banner.visible()).toBe(false);
  });

  it('does not start analytics on "Essential Only"', () => {
    const banner = create();
    banner.acceptEssential();
    expect(localStorage.getItem(COOKIE_CONSENT_KEY)).toBe('essential');
    expect(loadTrackers).not.toHaveBeenCalled();
  });

  it('stays hidden once answered', () => {
    localStorage.setItem(COOKIE_CONSENT_KEY, 'essential');
    expect(create().visible()).toBe(false);
  });
});
