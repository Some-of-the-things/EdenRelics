import { Injectable, inject, PLATFORM_ID } from '@angular/core';
import { DOCUMENT, isPlatformBrowser } from '@angular/common';
import { NavigationEnd, Router } from '@angular/router';
import { filter } from 'rxjs';

declare const gtag: (...args: unknown[]) => void;

/** Where the visitor's cookie-banner answer is kept: 'all' or 'essential'. */
export const COOKIE_CONSENT_KEY = 'eden_cookie_consent';
const GA_ID = 'G-6XVT8D7PBL';
const CLARITY_ID = 'vzdovv3qx8';
/** Only the live site reports; local dev, previews and E2E runs against prod stay out. */
const PRODUCTION_HOST = 'edenrelics.co.uk';
const HEADLESS = /HeadlessChrome|Playwright|Puppeteer|Cypress/i;

type TrackerWindow = Window & {
  dataLayer?: unknown[];
  gtag?: (...args: unknown[]) => void;
  clarity?: ((...args: unknown[]) => void) & { q?: unknown[] };
};

@Injectable({ providedIn: 'root' })
export class AnalyticsService {
  private readonly router = inject(Router);
  private readonly platformId = inject(PLATFORM_ID);
  private readonly document = inject(DOCUMENT);
  private initialized = false;
  private trackersLoaded = false;

  init(): void {
    if (this.initialized || !isPlatformBrowser(this.platformId)) return;
    this.initialized = true;

    // After the page has loaded, as before, so the trackers never compete with the page itself.
    if (this.document.readyState === 'complete') {
      this.loadTrackers();
    } else {
      this.document.defaultView?.addEventListener('load', () => this.loadTrackers(), { once: true });
    }

    this.router.events
      .pipe(filter((e) => e instanceof NavigationEnd))
      .subscribe((e) => {
        this.pageView((e as NavigationEnd).urlAfterRedirects);
      });
  }

  /**
   * Loads Google Analytics and Microsoft Clarity, but only for a visitor who chose "Accept All".
   *
   * Both used to load from index.html for everyone, whatever they picked on the cookie banner
   * (found 2026-12-19). Both set non-essential cookies, so they now wait for consent. Called on
   * start-up for returning visitors who already accepted, and by the banner when someone accepts.
   */
  loadTrackers(): void {
    if (this.trackersLoaded || !isPlatformBrowser(this.platformId)) return;
    const win = this.document.defaultView as TrackerWindow | null;
    if (!win || !shouldLoadTrackers(win.location.hostname, win.navigator.userAgent, win)) return;
    this.trackersLoaded = true;

    win.dataLayer = win.dataLayer ?? [];
    const dataLayer = win.dataLayer;
    // gtag must push the arguments object itself, not an array, or GA ignores the call.
    win.gtag = function gtagShim() {
      // eslint-disable-next-line prefer-rest-params
      dataLayer.push(arguments);
    };
    win.gtag('js', new Date());
    win.gtag('config', GA_ID);
    this.addScript(`https://www.googletagmanager.com/gtag/js?id=${GA_ID}`);

    // Clarity's own stub: queue calls (as arguments objects) until its script arrives.
    if (!win.clarity) {
      const clarity = function clarityShim() {
        // eslint-disable-next-line prefer-rest-params
        (clarity.q = clarity.q ?? []).push(arguments);
      } as ((...args: unknown[]) => void) & { q?: unknown[] };
      win.clarity = clarity;
    }
    this.addScript(`https://www.clarity.ms/tag/${CLARITY_ID}`);
  }

  private addScript(src: string): void {
    const script = this.document.createElement('script');
    script.async = true;
    script.src = src;
    this.document.head.appendChild(script);
  }

  pageView(path: string): void {
    if (typeof gtag === 'undefined') return;
    gtag('event', 'page_view', { page_path: path });
  }

  event(name: string, params: Record<string, unknown> = {}): void {
    if (typeof gtag === 'undefined') return;
    gtag('event', name, params);
  }

  addToCart(productId: string, name: string, price: number): void {
    this.event('add_to_cart', {
      currency: 'GBP',
      value: price,
      items: [{ item_id: productId, item_name: name, price }],
    });
  }

  removeFromCart(productId: string, name: string, price: number): void {
    this.event('remove_from_cart', {
      currency: 'GBP',
      value: price,
      items: [{ item_id: productId, item_name: name, price }],
    });
  }

  viewProduct(productId: string, name: string, price: number): void {
    this.event('view_item', {
      currency: 'GBP',
      value: price,
      items: [{ item_id: productId, item_name: name, price }],
    });
  }

  purchase(orderId: string, total: number, items: { id: string; name: string; price: number }[]): void {
    this.event('purchase', {
      transaction_id: orderId,
      currency: 'GBP',
      value: total,
      items: items.map((i) => ({ item_id: i.id, item_name: i.name, price: i.price })),
    });
  }

  signup(method: string): void {
    this.event('sign_up', { method });
  }

  login(method: string): void {
    this.event('login', { method });
  }
}

/** Trackers run only on the live site, never in a headless test browser, and only with consent. */
export function shouldLoadTrackers(hostname: string, userAgent: string, win: Pick<Window, 'localStorage'>): boolean {
  return hostname === PRODUCTION_HOST && !HEADLESS.test(userAgent) && hasAnalyticsConsent(win);
}

/** True only when the visitor chose "Accept All". No answer yet, or "Essential Only", is a no. */
export function hasAnalyticsConsent(win: Pick<Window, 'localStorage'>): boolean {
  try {
    return win.localStorage.getItem(COOKIE_CONSENT_KEY) === 'all';
  } catch {
    return false;
  }
}
