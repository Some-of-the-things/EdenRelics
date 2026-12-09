import { AdminOrder, filterOrders, holdDateFromNow, holdEndIso, shippingLines } from './order-admin.service';

describe('shippingLines', () => {
  it('lists the recipient name then the address, skipping blank lines', () => {
    expect(shippingLines({
      shipName: 'Ann Buyer',
      shippingAddress: {
        addressLine1: '12 High Street',
        addressLine2: '  ',
        city: 'York',
        county: null,
        postcode: 'YO1 7HH',
        country: 'GB',
      },
    })).toEqual(['Ann Buyer', '12 High Street', 'York', 'YO1 7HH', 'GB']);
  });

  it('works without a recipient name', () => {
    expect(shippingLines({
      shipName: null,
      shippingAddress: { addressLine1: '12 High Street', addressLine2: null, city: 'York', county: null, postcode: 'YO1 7HH', country: 'GB' },
    })).toEqual(['12 High Street', 'York', 'YO1 7HH', 'GB']);
  });

  it('is empty when the order has no address, even with a name', () => {
    expect(shippingLines({ shipName: 'Ann Buyer', shippingAddress: null })).toEqual([]);
    expect(shippingLines({})).toEqual([]);
  });
});

describe('filterOrders', () => {
  const order = (id: string, status: string): AdminOrder => ({
    id, status, total: 48, createdAtUtc: '2026-12-09T03:32:00Z', customerEmail: 'a@test.com', customerName: null, items: [],
  });
  const orders = [order('1', 'Pending'), order('2', 'Paid'), order('3', 'Shipped')];

  it('leaves unpaid checkouts out of the default sales view', () => {
    expect(filterOrders(orders, 'sales').map((o) => o.id)).toEqual(['2', '3']);
  });

  it('shows everything, unpaid included, when asked', () => {
    expect(filterOrders(orders, 'all').map((o) => o.id)).toEqual(['1', '2', '3']);
  });

  it('filters to a single status', () => {
    expect(filterOrders(orders, 'Pending').map((o) => o.id)).toEqual(['1']);
  });
});

describe('hold dates', () => {
  it('defaults to the date a set number of days ahead, across month ends', () => {
    expect(holdDateFromNow(7, new Date(2026, 11, 9, 14, 0))).toBe('2026-12-16');
    expect(holdDateFromNow(7, new Date(2026, 11, 28, 9, 0))).toBe('2027-01-04');
  });

  it('runs a hold to the end of the picked day', () => {
    const iso = holdEndIso('2026-12-24');
    expect(iso).not.toBeNull();
    const end = new Date(iso!);
    expect([end.getFullYear(), end.getMonth(), end.getDate(), end.getHours(), end.getMinutes()]).toEqual([2026, 11, 24, 23, 59]);
  });

  it('rejects anything that is not a date', () => {
    expect(holdEndIso('')).toBeNull();
    expect(holdEndIso('24/12/2026')).toBeNull();
  });
});
