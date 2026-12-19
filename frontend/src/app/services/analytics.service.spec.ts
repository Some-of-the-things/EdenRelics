import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import {
  AnalyticsService,
  COOKIE_CONSENT_KEY,
  hasAnalyticsConsent,
  PINTEREST_TAG_ID,
  shouldLoadTrackers,
} from './analytics.service';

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

describe('AnalyticsService purchase reporting', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
  });

  it('reports an order once, even if the confirmation page is reloaded', () => {
    const analytics = TestBed.inject(AnalyticsService);
    const purchase = vi.spyOn(analytics, 'purchase');
    const items = [{ id: 'p1', name: 'Prairie dress', price: 40 }];

    analytics.purchaseOnce('order-1', 40, items);
    analytics.purchaseOnce('order-1', 40, items);
    analytics.purchaseOnce('order-2', 25, items);

    expect(purchase).toHaveBeenCalledTimes(2);
    expect(purchase).toHaveBeenCalledWith('order-1', 40, items);
    expect(purchase).toHaveBeenCalledWith('order-2', 25, items);
  });

  it('copes with a damaged record of reported orders', () => {
    localStorage.setItem('eden_reported_orders', '{not json');
    const analytics = TestBed.inject(AnalyticsService);
    const purchase = vi.spyOn(analytics, 'purchase');

    analytics.purchaseOnce('order-3', 30, []);
    expect(purchase).toHaveBeenCalledTimes(1);
  });

  it('loads no Pinterest code while the tag ID is empty', () => {
    expect(PINTEREST_TAG_ID).toBe('');
  });
});
