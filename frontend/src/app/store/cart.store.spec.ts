import { TestBed } from '@angular/core/testing';
import { CartStore } from './cart.store';
import { Product } from '../models/product.model';
import { AnalyticsService } from '../services/analytics.service';

describe('CartStore', () => {
  let store: InstanceType<typeof CartStore>;

  const mockProduct: Product = {
    id: '1',
    name: 'Test Dress',
    description: 'A test dress',
    price: 100,
    era: '1960s',
    category: '70s',
    size: '8',
    condition: 'excellent',
    imageUrl: 'test.jpg',
    inStock: true,
  };

  const mockProduct2: Product = {
    ...mockProduct,
    id: '2',
    name: 'Test Jacket',
    price: 200,
    category: '90s',
  };

  beforeEach(() => {
    TestBed.configureTestingModule({});
    store = TestBed.inject(CartStore);
  });

  it('should start with an empty cart', () => {
    expect(store.items().length).toBe(0);
    expect(store.isEmpty()).toBe(true);
    expect(store.totalItems()).toBe(0);
    expect(store.totalPrice()).toBe(0);
  });

  it('should add a product to the cart', () => {
    store.addToCart(mockProduct);
    expect(store.items().length).toBe(1);
    expect(store.isEmpty()).toBe(false);
  });

  it('should not add the same product twice', () => {
    store.addToCart(mockProduct);
    store.addToCart(mockProduct);
    expect(store.items().length).toBe(1);
  });

  it('should calculate total items correctly', () => {
    store.addToCart(mockProduct);
    store.addToCart(mockProduct2);
    expect(store.totalItems()).toBe(2);
  });

  it('should calculate total price correctly', () => {
    store.addToCart(mockProduct); // 100
    store.addToCart(mockProduct2); // 200
    expect(store.totalPrice()).toBe(300);
  });

  it('should remove a product from the cart', () => {
    store.addToCart(mockProduct);
    store.addToCart(mockProduct2);
    store.removeFromCart('1');
    expect(store.items().length).toBe(1);
    expect(store.items()[0].product.id).toBe('2');
  });

  it('should clear the cart', () => {
    store.addToCart(mockProduct);
    store.addToCart(mockProduct2);
    store.clearCart();
    expect(store.items().length).toBe(0);
    expect(store.isEmpty()).toBe(true);
  });

  it('should use salePrice for total when available', () => {
    const saleProduct: Product = { ...mockProduct, salePrice: 75 };
    store.addToCart(saleProduct);
    expect(store.totalPrice()).toBe(75);
  });

  it('should use regular price when salePrice is null', () => {
    const noSaleProduct: Product = { ...mockProduct, salePrice: null };
    store.addToCart(noSaleProduct);
    expect(store.totalPrice()).toBe(100);
  });

  it('should mix sale and regular prices in total', () => {
    const saleProduct: Product = { ...mockProduct, salePrice: 60 };
    const regularProduct: Product = { ...mockProduct2, salePrice: undefined };
    store.addToCart(saleProduct); // 60
    store.addToCart(regularProduct); // 200
    expect(store.totalPrice()).toBe(260);
  });

  it('reports a new basket item to analytics once, at the price it is selling for', () => {
    const addToCart = vi.spyOn(TestBed.inject(AnalyticsService), 'addToCart');
    store.addToCart({ ...mockProduct, salePrice: 80 });
    store.addToCart({ ...mockProduct, salePrice: 80 });

    expect(addToCart).toHaveBeenCalledTimes(1);
    expect(addToCart).toHaveBeenCalledWith('1', 'Test Dress', 80);
  });
});
