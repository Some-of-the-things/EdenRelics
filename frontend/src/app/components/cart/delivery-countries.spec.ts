import { TestBed } from '@angular/core/testing';
import { signal } from '@angular/core';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { of, Subject, throwError } from 'rxjs';
import { AuthService } from '../../services/auth.service';
import { LocaleService } from '../../services/locale.service';
import { OrderService } from '../../services/order.service';
import { ShippingService } from '../../services/shipping.service';
import { CartComponent } from './cart.component';

describe('Delivery countries at checkout', () => {
  const zones = [
    { zone: 'uk-standard', countries: [{ code: 'GB', name: 'United Kingdom' }] },
    { zone: 'north-america', countries: [{ code: 'US', name: 'United States' }] },
  ];

  function open(visitorCountry: string, savedCountry?: string, zones$: Subject<unknown> | null = null, checkout = () => of({})) {
    TestBed.configureTestingModule({
      imports: [CartComponent],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        { provide: LocaleService, useValue: { locale: signal({ countryCode: visitorCountry }) } },
        { provide: OrderService, useValue: { checkout } },
        {
          provide: ShippingService,
          useValue: {
            getZones: () => zones$ ?? of(zones),
            getRate: (country: string) =>
              country === 'US'
                ? of({ method: 'international', label: 'North America', price: 14.95, deliveryEstimate: '' })
                : throwError(() => new Error('not delivered to')),
          },
        },
        {
          provide: AuthService,
          useValue: {
            isAuthenticated: signal(!!savedCountry),
            getProfile: () => of({ deliveryAddress: { addressLine1: '1 High Street', city: 'Town', postcode: '1', country: savedCountry } }),
          },
        },
      ],
    });
    const cart = TestBed.createComponent(CartComponent).componentInstance;
    cart.ngOnInit();
    return cart;
  }

  it('leaves the country blank for a visitor from somewhere we do not deliver', () => {
    const cart = open('DE');
    expect(cart.shipping.country).toBe('');
    expect(cart.shippingOptions).toEqual([]);
  });

  it('still picks the country for a visitor we do deliver to', () => {
    expect(open('US').shipping.country).toBe('US');
    TestBed.resetTestingModule();
    expect(open('GB').shipping.country).toBe('GB');
  });

  it('clears a saved European address, whichever loads first', () => {
    expect(open('GB', 'DE').shipping.country).toBe('');
    TestBed.resetTestingModule();

    const late = new Subject<unknown>();
    const cart = open('GB', 'DE', late);
    late.next(zones);
    expect(cart.shipping.country).toBe('');
    expect(cart.shippingOptions).toEqual([]);
  });

  it('shows the reason when the server refuses the country', () => {
    const message = "Sorry, we don't currently deliver to that country.";
    const cart = open('GB', undefined, null, () => throwError(() => ({ error: { message } })));
    Object.assign(cart.shipping, { fullName: 'Ann', addressLine1: '1', city: 'Town', postcode: '1' });
    cart.placeOrder();
    expect(cart.error()).toBe(message);
  });
});
