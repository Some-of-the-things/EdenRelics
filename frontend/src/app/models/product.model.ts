export type ProductStatus = 'stock' | 'live' | 'sold' | 'write-off';

/**
 * Every size we sell, smallest first — the single source of truth.
 *
 * Slash form for the in-between sizes, matching how the labels read and how
 * every existing product is stored. The order here is the order the shop's size
 * filter renders in, so keep it ascending.
 *
 * This is a list rather than a bare union because the union alone only stops
 * WRONG values, not MISSING ones: the shop filter kept its own hand-written copy
 * and silently omitted 14/16, so a dress listed at that size in admin could
 * never be found through the filter. Derive from this, don't restate it.
 */
export const PRODUCT_SIZES = [
  '4', '4/6', '6', '6/8', '8', '8/10', '10', '10/12', '12', '12/14', '14',
  '14/16', '16', '16/18', '18', '18/20',
] as const;

export type ProductSize = (typeof PRODUCT_SIZES)[number];

export interface Product {
  id: string;
  name: string;
  slug?: string;
  sku?: string;
  description: string;
  price: number;
  salePrice?: number | null;
  showReduction?: boolean;
  discountPercent?: number;
  costPrice?: number;
  stockPurchaseDate?: string | null;
  /** Admin only: when the piece sold. The form sends just the day (yyyy-MM-dd). */
  soldAtUtc?: string | null;
  supplier?: string;
  era: string;
  category: '50s' | '60s' | '70s' | '80s' | '90s' | 'y2k';
  size: ProductSize;
  condition: 'mint' | 'excellent' | 'very good' | 'good' | 'fair';
  material?: string | null;
  imageUrl: string;
  additionalImageUrls?: string[];
  videoUrls?: string[];
  inStock: boolean;
  status?: ProductStatus;
  viewCount?: number;
  createdAtUtc?: string;
  /** When the piece last went live; null for pieces that never have. */
  wentLiveAtUtc?: string | null;
  /** Set while the piece is subscribers-only: when it goes public. */
  earlyAccessUntilUtc?: string | null;
  /** Set while the piece is held for another buyer (their open checkout, or an admin hold). */
  reservedUntilUtc?: string | null;
  /** Admin form only: put the piece into (or out of) early access when saving. */
  earlyAccess?: boolean;
}

/** Result of a bulk sale-price change: what moved, what was left alone, what got emailed. */
export interface BulkSaleResult {
  updated: number;
  skipped: number;
  notified: number;
  products: Product[];
}

export interface CartItem {
  product: Product;
  quantity: number;
}
