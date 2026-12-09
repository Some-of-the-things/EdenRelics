import { TestBed } from '@angular/core/testing';
import { CardPriceComponent, CardPriceProduct, isReserved, wasPrice } from './card-price.component';

function render(product: CardPriceProduct): HTMLElement {
  TestBed.configureTestingModule({ imports: [CardPriceComponent] });
  const fixture = TestBed.createComponent(CardPriceComponent);
  fixture.componentRef.setInput('product', product);
  fixture.detectChanges();
  return fixture.nativeElement as HTMLElement;
}

describe('wasPrice', () => {
  it('returns the full price for a live piece whose reduction may be shown', () => {
    expect(wasPrice({ price: 120, salePrice: 96, showReduction: true, inStock: true })).toBe(120);
  });

  it('returns null when the reduction may not be advertised yet', () => {
    expect(wasPrice({ price: 120, salePrice: 96, showReduction: false, inStock: true })).toBeNull();
    expect(wasPrice({ price: 120, salePrice: 96, inStock: true })).toBeNull();
  });

  it('returns null for a sold piece, even if it was reduced', () => {
    expect(wasPrice({ price: 120, salePrice: 96, showReduction: true, inStock: false })).toBeNull();
    expect(wasPrice({ price: 120, salePrice: 96, showReduction: true, status: 'sold', inStock: false })).toBeNull();
  });

  it('returns null with no sale price', () => {
    expect(wasPrice({ price: 120, salePrice: null, showReduction: true, inStock: true })).toBeNull();
  });
});

describe('CardPriceComponent', () => {
  it('strikes through the full price next to the sale price on a reduced live piece', () => {
    const el = render({ price: 120, salePrice: 96, showReduction: true, inStock: true });
    expect(el.querySelector('s.card-price__was')?.textContent).toContain('£120.00');
    expect(el.querySelector('.card-price__now--sale')?.textContent).toContain('£96.00');
  });

  it('shows only the sale price when the reduction may not be advertised', () => {
    const el = render({ price: 120, salePrice: 96, showReduction: false, inStock: true });
    expect(el.querySelector('s')).toBeNull();
    expect(el.textContent).toContain('£96.00');
    expect(el.textContent).not.toContain('£120.00');
  });

  it('shows a sold piece at its full price with no strikethrough', () => {
    const el = render({ price: 120, salePrice: 96, showReduction: true, inStock: false });
    expect(el.querySelector('s')).toBeNull();
    expect(el.textContent).toContain('£120.00');
    expect(el.textContent).not.toContain('£96.00');
  });

  it('shows an unreduced piece at its price', () => {
    const el = render({ price: 45, salePrice: null, inStock: true });
    expect(el.querySelector('s')).toBeNull();
    expect(el.textContent).toContain('£45.00');
  });
});

describe('reserved label', () => {
  const live: CardPriceProduct = { price: 48, salePrice: null, status: 'live', inStock: true, showReduction: false };

  it('shows Reserved on a live piece held for another buyer', () => {
    const held = { ...live, reservedUntilUtc: '2026-12-11T23:59:00Z' };
    expect(isReserved(held)).toBe(true);
    expect(render(held).textContent).toContain('Reserved');
  });

  it('shows nothing extra on an unheld piece', () => {
    expect(isReserved(live)).toBe(false);
    expect(render(live).textContent).not.toContain('Reserved');
  });

  it('never marks a sold piece as reserved', () => {
    expect(isReserved({ ...live, status: 'sold', inStock: false, reservedUntilUtc: '2026-12-11T23:59:00Z' })).toBe(false);
  });
});
