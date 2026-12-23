import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { environment } from '../../../environments/environment';
import { ShopPageComponent } from './shop-page.component';

describe('Shop paging', () => {
  const pieces = Array.from({ length: 30 }, (_, i) => ({
    id: `p${i}`, slug: `piece-${i}`, name: `Piece ${i}`, description: '', era: '1980s', category: '80s',
    size: '12', condition: 'excellent', price: 20, status: 'live', inStock: true, imageUrl: '',
    createdAtUtc: `2026-01-${String(i + 1).padStart(2, '0')}T00:00:00Z`,
  }));

  async function open(url: string): Promise<RouterTestingHarness> {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([
          { path: 'shop', component: ShopPageComponent },
          { path: 'shop/:decade', component: ShopPageComponent },
        ]),
      ],
    });
    Element.prototype.scrollIntoView ??= () => undefined;
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl(url);
    TestBed.inject(HttpTestingController)
      .match((r) => r.url === `${environment.apiUrl}/api/products`)
      .forEach((r) => r.flush(pieces));
    await harness.fixture.whenStable();
    harness.detectChanges();
    return harness;
  }

  const pager = (h: RouterTestingHarness) =>
    Array.from(h.routeNativeElement!.querySelectorAll<HTMLAnchorElement>('.products__pager a'));
  const canonical = () => document.head.querySelector<HTMLLinkElement>('link[rel="canonical"]')?.href;

  it('links every page with a real address', async () => {
    const harness = await open('/shop');
    expect(pager(harness).map((a) => [a.textContent, a.getAttribute('href')])).toEqual([
      ['1', '/shop'], ['2', '/shop?page=2'], ['3', '/shop?page=3'], ['Next →', '/shop?page=2'],
    ]);
  });

  it('gives a later page its own canonical address and title', async () => {
    await open('/shop/1980s?page=2');
    expect(canonical()).toBe('https://edenrelics.co.uk/shop/1980s?page=2');
    expect(document.title).toContain('Page 2');
  });

  it('keeps page 1 at the plain address, and an address past the end on the last page', async () => {
    await open('/shop');
    expect(canonical()).toBe('https://edenrelics.co.uk/shop');
    TestBed.resetTestingModule();
    await open('/shop?page=99');
    expect(canonical()).toBe('https://edenrelics.co.uk/shop?page=3');
  });

  it('changes page on a click without leaving the site, but leaves ctrl-click to the browser', async () => {
    const harness = await open('/shop');
    const next = pager(harness).at(-1)!;

    const ctrl = new MouseEvent('click', { ctrlKey: true, cancelable: true, bubbles: true });
    // Stop jsdom following the link after the component has had its say.
    harness.routeNativeElement!.addEventListener('click', (e) => { if (e.ctrlKey) { expect(e.defaultPrevented).toBe(false); e.preventDefault(); } }, { once: true });
    next.dispatchEvent(ctrl);
    expect(TestBed.inject(Router).url).toBe('/shop');

    next.dispatchEvent(new MouseEvent('click', { cancelable: true, bubbles: true }));
    await harness.fixture.whenStable();
    harness.detectChanges();
    expect(TestBed.inject(Router).url).toBe('/shop?page=2');
    expect(canonical()).toBe('https://edenrelics.co.uk/shop?page=2');
    expect(harness.routeNativeElement!.querySelector('[aria-current="page"]')?.textContent).toBe('2');
  });
});
