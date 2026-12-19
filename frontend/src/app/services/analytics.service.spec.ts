import { COOKIE_CONSENT_KEY, hasAnalyticsConsent, shouldLoadTrackers } from './analytics.service';

describe('analytics consent', () => {
  const chrome = 'Mozilla/5.0 (Windows NT 10.0) AppleWebKit/537.36 Chrome/131.0 Safari/537.36';

  beforeEach(() => localStorage.clear());

  it('loads nothing before the visitor has answered the banner', () => {
    expect(hasAnalyticsConsent(window)).toBe(false);
    expect(shouldLoadTrackers('edenrelics.co.uk', chrome, window)).toBe(false);
  });

  it('loads nothing for "Essential Only"', () => {
    localStorage.setItem(COOKIE_CONSENT_KEY, 'essential');
    expect(shouldLoadTrackers('edenrelics.co.uk', chrome, window)).toBe(false);
  });

  it('loads for "Accept All" on the live site', () => {
    localStorage.setItem(COOKIE_CONSENT_KEY, 'all');
    expect(shouldLoadTrackers('edenrelics.co.uk', chrome, window)).toBe(true);
  });

  it('never loads off the live site or in a headless browser, even with consent', () => {
    localStorage.setItem(COOKIE_CONSENT_KEY, 'all');
    expect(shouldLoadTrackers('staging.edenrelics.co.uk', chrome, window)).toBe(false);
    expect(shouldLoadTrackers('localhost', chrome, window)).toBe(false);
    expect(shouldLoadTrackers('edenrelics.co.uk', 'Mozilla/5.0 HeadlessChrome/131.0', window)).toBe(false);
  });

  it('treats unreadable storage as no consent', () => {
    const broken = { localStorage: { getItem: () => { throw new Error('blocked'); } } } as unknown as Pick<Window, 'localStorage'>;
    expect(hasAnalyticsConsent(broken)).toBe(false);
  });
});
