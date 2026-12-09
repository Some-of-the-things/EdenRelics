import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { CurrencyPipe } from '@angular/common';
import { Product } from '../../models/product.model';
import { resolveProductStatus } from '../../utils/product-status';
import { shownPrice } from '../../pipes/shown-price.pipe';

export type CardPriceProduct = Pick<Product, 'price' | 'salePrice' | 'status' | 'inStock' | 'showReduction' | 'reservedUntilUtc'>;

/**
 * The full price to strike through next to the sale price, or null when no reduction may be
 * shown: the piece is sold, has no sale price, or the backend says the reduction can't be
 * advertised (UK pricing rules, see ProductsController.GetReduction).
 */
export function wasPrice(product: CardPriceProduct): number | null {
  if (resolveProductStatus(product) === 'sold' || !product.showReduction || product.salePrice == null) {
    return null;
  }
  return product.price;
}

/** True when an unsold piece is held for another buyer (their open checkout, or an admin hold). */
export function isReserved(product: CardPriceProduct): boolean {
  return resolveProductStatus(product) !== 'sold' && !!product.reservedUntilUtc;
}

/** The price line on a product card: the struck-through full price when reduced, then the price. */
@Component({
  selector: 'app-card-price',
  imports: [CurrencyPipe],
  template: `
    @if (was(); as full) {
      <s class="card-price__was"><span class="sr-only">Was </span>{{ full | currency: 'GBP' }}</s>
      <span class="sr-only">, now </span>
    }
    <span [class.card-price__now--sale]="was() !== null">{{ now() | currency: 'GBP' }}</span>
    @if (reserved()) {
      <span class="card-price__reserved">Reserved</span>
    }
  `,
  styles: `
    .card-price__was {
      color: var(--text-muted);
      font-size: 0.85em;
      font-weight: 400;
      margin-right: 0.4em;
    }
    .card-price__reserved {
      display: inline-block;
      margin-left: 0.5em;
      padding: 0.05em 0.45em;
      border: 1px solid currentColor;
      border-radius: 3px;
      font-size: 0.75em;
      font-weight: 600;
      letter-spacing: 0.04em;
      text-transform: uppercase;
    }
    .card-price__now--sale {
      font-weight: 600;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CardPriceComponent {
  readonly product = input.required<CardPriceProduct>();
  readonly was = computed(() => wasPrice(this.product()));
  readonly now = computed(() => shownPrice(this.product()));
  readonly reserved = computed(() => isReserved(this.product()));
}
