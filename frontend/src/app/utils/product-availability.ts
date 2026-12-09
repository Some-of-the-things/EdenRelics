import { Product } from '../models/product.model';
import { resolveProductStatus } from './product-status';

export type AvailabilityProduct = Pick<
  Product,
  'status' | 'inStock' | 'reservedUntilUtc' | 'earlyAccessUntilUtc' | 'showReduction' | 'discountPercent'
>;

/**
 * What a shopper should be told about a piece, in priority order. The single rule every product
 * card and the product page use, so a piece reads the same everywhere on the site.
 * - sold: gone.
 * - reserved: held for another buyer (their open checkout, or an admin hold); can't be bought.
 * - early-access: subscribers-only for now (only subscribers are sent these pieces).
 * - sale: a reduction that may be advertised.
 */
export type Availability = 'sold' | 'reserved' | 'early-access' | 'sale' | 'available';

export function productAvailability(product: AvailabilityProduct): Availability {
  if (resolveProductStatus(product) === 'sold') {
    return 'sold';
  }
  if (product.reservedUntilUtc) {
    return 'reserved';
  }
  if (product.earlyAccessUntilUtc) {
    return 'early-access';
  }
  if (product.showReduction && product.discountPercent) {
    return 'sale';
  }
  return 'available';
}

/** Whether a shopper can add the piece to their cart. */
export function canBuy(product: AvailabilityProduct): boolean {
  const availability = productAvailability(product);
  return availability !== 'sold' && availability !== 'reserved';
}

/** The badge text for a piece's card, or null when it needs none. */
export function availabilityBadge(product: AvailabilityProduct): string | null {
  switch (productAvailability(product)) {
    case 'sold': return 'Sold';
    case 'reserved': return 'Reserved';
    case 'early-access': return 'Early access';
    case 'sale': return `${product.discountPercent}% off`;
    case 'available': return null;
  }
}
