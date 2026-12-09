import { shippingLines } from './order-admin.service';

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
