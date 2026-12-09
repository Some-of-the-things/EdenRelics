import { missingShippingFields } from './cart.component';

describe('missingShippingFields', () => {
  it('is empty for a complete delivery address', () => {
    expect(missingShippingFields({
      fullName: 'Ann Buyer', addressLine1: '12 High Street', city: 'York', postcode: 'YO1 7HH', country: 'GB',
    })).toEqual([]);
  });

  it('names each missing field in form order, treating blanks as missing', () => {
    expect(missingShippingFields({ fullName: '  ', addressLine1: '', city: 'York', postcode: '', country: 'GB' }))
      .toEqual(['full name', 'address', 'postcode']);
  });

  it('needs a name even when the address is complete', () => {
    expect(missingShippingFields({ addressLine1: '12 High Street', city: 'York', postcode: 'YO1 7HH', country: 'GB' }))
      .toEqual(['full name']);
  });
});
