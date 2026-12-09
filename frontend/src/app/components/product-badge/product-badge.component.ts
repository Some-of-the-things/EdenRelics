import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { availabilityBadge, AvailabilityProduct, productAvailability } from '../../utils/product-availability';

/**
 * The state badge on a product card's image: Sold, Reserved, Early access or "N% off". Every
 * product grid uses this, so a piece is labelled the same everywhere. Place it inside the card's
 * image container, which must be position: relative.
 */
@Component({
  selector: 'app-product-badge',
  template: `
    @if (label(); as text) {
      <span class="product-badge" [class]="'product-badge product-badge--' + kind()">{{ text }}</span>
    }
  `,
  styles: `
    :host {
      position: absolute;
      top: 0.75rem;
      left: 0.75rem;
      z-index: 1;
      pointer-events: none;
    }
    .product-badge {
      display: inline-block;
      color: #fff;
      font-size: 0.7rem;
      font-weight: 600;
      letter-spacing: 0.5px;
      text-transform: uppercase;
      padding: 0.3rem 0.6rem;
    }
    .product-badge--sold { background: var(--text-muted); }
    .product-badge--reserved { background: #5e5248; }
    .product-badge--early-access { background: #2e1a0e; }
    .product-badge--sale { background: #c44569; }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ProductBadgeComponent {
  readonly product = input.required<AvailabilityProduct>();
  readonly kind = computed(() => productAvailability(this.product()));
  readonly label = computed(() => availabilityBadge(this.product()));
}
