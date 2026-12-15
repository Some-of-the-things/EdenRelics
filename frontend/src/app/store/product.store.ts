import { computed, inject, PLATFORM_ID } from '@angular/core';
import { isPlatformBrowser } from '@angular/common';
import {
  patchState,
  signalStore,
  withComputed,
  withHooks,
  withMethods,
  withState,
} from '@ngrx/signals';
import { rxMethod } from '@ngrx/signals/rxjs-interop';
import { catchError, EMPTY, pipe, switchMap, tap } from 'rxjs';
import { Product, PRODUCT_SIZES } from '../models/product.model';
import { ProductService } from '../services/product.service';
import { resolveProductStatus } from '../utils/product-status';
import { apiErrorMessage } from '../utils/api-error-message';

/**
 * Sort by when the piece went live, newest first, so a piece that sat as stock
 * still lands at the top of the shop the day it's listed. Falls back to the date
 * added when there's no go-live date; products with neither sort last.
 */
function byNewestFirst(a: Product, b: Product): number {
  return listedAt(b) - listedAt(a);
}

function listedAt(p: Product): number {
  const stamp = p.wentLiveAtUtc ?? p.createdAtUtc;
  return stamp ? Date.parse(stamp) || 0 : 0;
}

interface ProductState {
  products: Product[];
  selectedCategory: Product['category'] | 'all';
  selectedSize: Product['size'] | 'all';
  /** Narrow to pieces showing a reduction — the /shop/sale view. */
  saleOnly: boolean;
  searchQuery: string;
  currentPage: number;
  pageSize: number;
  isLoading: boolean;
  error: string;
}

const initialState: ProductState = {
  products: [],
  selectedCategory: 'all',
  selectedSize: 'all',
  saleOnly: false,
  searchQuery: '',
  currentPage: 1,
  pageSize: 12,
  isLoading: false,
  error: '',
};

export const ProductStore = signalStore(
  { providedIn: 'root' },
  withState(initialState),
  withComputed((store) => ({
    /**
     * Customer-visible products: status === 'live' only. Use this for any
     * public-facing list / count. Admin clients receive the full catalogue
     * from the API, so without this filter sold and draft items would leak
     * into the home page list when an admin is logged in. The raw
     * `products()` signal is still available for admin-context consumers
     * (admin panel, product detail page for direct/favourite access).
     */
    liveProducts: computed(() =>
      store.products()
        .filter((p) => resolveProductStatus(p) === 'live')
        .sort(byNewestFirst),
    ),
    /**
     * Live products plus sold pieces — used only by collection views (the
     * collection page and the homepage strip), which keep sold members visible
     * marked "Sold". Normal browsing uses `liveProducts` and never shows sold.
     * For the public the API returns sold pieces only when they're in a curated
     * collection, so this can't surface an unrelated sold product; collection
     * views additionally narrow to their own slug list, which scopes it for admins.
     */
    liveOrSoldProducts: computed(() =>
      store.products()
        .filter((p) => {
          const status = resolveProductStatus(p);
          return status === 'live' || status === 'sold';
        })
        .sort(byNewestFirst),
    ),
    filteredProducts: computed(() => {
      let products = store.products().filter((p) => resolveProductStatus(p) === 'live');
      const category = store.selectedCategory();
      const size = store.selectedSize();
      const query = store.searchQuery().toLowerCase();

      if (category !== 'all') {
        products = products.filter((p) => p.category === category);
      }
      if (size !== 'all') {
        products = products.filter((p) => p.size === size);
      }
      if (store.saleOnly()) {
        // showReduction, not "has a sale price": the API only sets it once a reduction may
        // lawfully be advertised (28 days at the full price, and not on sale for longer
        // than that). Listing a piece under "On Sale" advertises a reduction just as a
        // struck-through price does, so the two must agree.
        products = products.filter((p) => p.showReduction);
      }
      if (query) {
        products = products.filter(
          (p) =>
            p.name.toLowerCase().includes(query) ||
            p.era.toLowerCase().includes(query) ||
            p.description.toLowerCase().includes(query)
        );
      }
      // Display newest first by go-live date. `products` is always a fresh array
      // (from .filter above), so sorting in place is safe.
      return products.sort(byNewestFirst);
    }),
    categories: computed(() => {
      const cats: Product['category'][] = [
        '50s',
        '60s',
        '70s',
        '80s',
        '90s',
        'y2k',
      ];
      return cats;
    }),
    // Straight from PRODUCT_SIZES. This used to be a hand-written copy that had
    // silently dropped 14/16, so a dress listed at that size in admin could
    // never be found through the shop's size filter.
    sizes: computed<readonly Product['size'][]>(() => PRODUCT_SIZES),
  })),
  withComputed((store) => ({
    totalPages: computed(() =>
      Math.max(1, Math.ceil(store.filteredProducts().length / store.pageSize())),
    ),
    pagedProducts: computed(() => {
      const filtered = store.filteredProducts();
      const size = store.pageSize();
      const total = Math.max(1, Math.ceil(filtered.length / size));
      const page = Math.min(Math.max(1, store.currentPage()), total);
      const start = (page - 1) * size;
      return filtered.slice(start, start + size);
    }),
  })),
  withMethods((store, productService = inject(ProductService)) => ({
    loadProducts: rxMethod<void>(
      pipe(
        tap(() => patchState(store, { isLoading: true, error: '' })),
        switchMap(() =>
          productService.getAll().pipe(
            tap((products) => patchState(store, { products, isLoading: false })),
            // Caught INSIDE the switchMap on purpose: letting the error reach the outer
            // pipe would kill this rxMethod's subscription, so every later
            // loadProducts() call would silently do nothing.
            catchError(() => {
              patchState(store, {
                isLoading: false,
                error: "We couldn't load the collection just now. Please try again.",
              });
              return EMPTY;
            })
          )
        )
      )
    ),
    setCategory(category: Product['category'] | 'all'): void {
      patchState(store, { selectedCategory: category, currentPage: 1 });
    },
    setSize(size: Product['size'] | 'all'): void {
      patchState(store, { selectedSize: size, currentPage: 1 });
    },
    setSaleOnly(saleOnly: boolean): void {
      patchState(store, { saleOnly, currentPage: 1 });
    },
    setSearchQuery(query: string): void {
      patchState(store, { searchQuery: query, currentPage: 1 });
    },
    setPage(page: number): void {
      patchState(store, { currentPage: Math.max(1, Math.floor(page)) });
    },
    addProduct(product: Omit<Product, 'id'>): void {
      patchState(store, { error: '' });
      productService.add(product).subscribe({
        next: (created) => {
          patchState(store, { products: [...store.products(), created] });
        },
        error: (err) => {
          const msg = err.status === 403
            ? 'You do not have permission to add products.'
            : apiErrorMessage(err, 'Failed to add product.');
          patchState(store, { error: msg });
        },
      });
    },
    updateProduct(id: string, changes: Partial<Omit<Product, 'id'>>): void {
      patchState(store, { error: '' });
      productService.update(id, changes).subscribe({
        next: (updated) => {
          patchState(store, {
            products: store.products().map((p) => (p.id === id ? updated : p)),
          });
        },
        error: (err) => {
          const msg = err.status === 403
            ? 'You do not have permission to edit products.'
            : apiErrorMessage(err, 'Failed to update product.');
          patchState(store, { error: msg });
        },
      });
    },
    /**
     * Replaces the given products in place, leaving everything else alone. Used by the admin
     * bulk actions, which update many rows in one request and get them all back.
     */
    mergeProducts(updated: Product[]): void {
      if (updated.length === 0) {
        return;
      }
      const byId = new Map(updated.map((p) => [p.id, p]));
      patchState(store, {
        products: store.products().map((p) => byId.get(p.id) ?? p),
      });
    },
    removeProduct(id: string): void {
      patchState(store, { error: '' });
      productService.remove(id).subscribe({
        next: () => {
          patchState(store, {
            products: store.products().filter((p) => p.id !== id),
          });
        },
        error: (err) => {
          const msg = err.status === 403
            ? 'You do not have permission to delete products.'
            : apiErrorMessage(err, 'Failed to delete product.');
          patchState(store, { error: msg });
        },
      });
    },
  })),
  withHooks({
    onInit(store) {
      store.loadProducts();
    },
  })
);
