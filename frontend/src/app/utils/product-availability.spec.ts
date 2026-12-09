import { AvailabilityProduct, availabilityBadge, canBuy, productAvailability } from './product-availability';

const live: AvailabilityProduct = { status: 'live', inStock: true };

describe('productAvailability', () => {
  it('ranks sold above everything else', () => {
    const p = { ...live, status: 'sold' as const, inStock: false, reservedUntilUtc: 'x', showReduction: true, discountPercent: 20 };
    expect(productAvailability(p)).toBe('sold');
    expect(availabilityBadge(p)).toBe('Sold');
    expect(canBuy(p)).toBe(false);
  });

  it('ranks reserved above early access and sale, and blocks buying', () => {
    const p = { ...live, reservedUntilUtc: '2026-12-11T23:59:00Z', earlyAccessUntilUtc: 'x', showReduction: true, discountPercent: 20 };
    expect(productAvailability(p)).toBe('reserved');
    expect(availabilityBadge(p)).toBe('Reserved');
    expect(canBuy(p)).toBe(false);
  });

  it('labels early access, then an advertisable reduction, both still buyable', () => {
    const early = { ...live, earlyAccessUntilUtc: 'x', showReduction: true, discountPercent: 20 };
    expect(availabilityBadge(early)).toBe('Early access');
    expect(canBuy(early)).toBe(true);
    const sale = { ...live, showReduction: true, discountPercent: 20 };
    expect(availabilityBadge(sale)).toBe('20% off');
    expect(canBuy(sale)).toBe(true);
  });

  it('gives a plain available piece no badge', () => {
    expect(productAvailability(live)).toBe('available');
    expect(availabilityBadge(live)).toBeNull();
    expect(availabilityBadge({ ...live, showReduction: false, discountPercent: 20 })).toBeNull();
    expect(canBuy(live)).toBe(true);
  });

  it('falls back to inStock when status is missing', () => {
    expect(productAvailability({ inStock: false })).toBe('sold');
    expect(productAvailability({ inStock: true })).toBe('available');
  });
});
