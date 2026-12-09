import { CardPriceComponent } from '../card-price/card-price.component';
import {
  Component,
  computed,
  effect,
  inject,
  input,
  signal,
  PLATFORM_ID,
  RESPONSE_INIT,
  ChangeDetectionStrategy,
} from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { CurrencyPipe, DatePipe, isPlatformBrowser, TitleCasePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { environment } from '../../../environments/environment';
import { ProductStore } from '../../store/product.store';
import { CartStore } from '../../store/cart.store';
import { Product } from '../../models/product.model';
import { SeoService } from '../../services/seo.service';
import { ProductService } from '../../services/product.service';
import { AnalyticsService } from '../../services/analytics.service';
import { AuthService } from '../../services/auth.service';
import { FavouritesService } from '../../services/favourites.service';
import { LocalPricePipe } from '../../pipes/local-price.pipe';
import { imageSrcAt, imageSrcset } from '../../utils/image-variant-loader';
import { ShareButtonsComponent } from '../share-buttons/share-buttons.component';
import { resolveProductStatus } from '../../utils/product-status';
import { CategoryService, SubCategory, subCategoryPath } from '../../services/category.service';
import { FocusTrapDirective } from '../../directives/focus-trap.directive';
import { ImageLightboxComponent } from '../image-lightbox/image-lightbox.component';
import { htmlToText } from '../../utils/html-to-text';
import { ReviewTrustLineComponent } from '../reviews/review-trust-line.component';
import { ReviewCardComponent } from '../reviews/review-card.component';
import { ShopReview } from '../reviews/reviews.data';
import { ReviewsService, toShopReview } from '../../services/reviews.service';
import { ProductBadgeComponent } from '../product-badge/product-badge.component';
import { productAvailability } from '../../utils/product-availability';

const UUID_PATTERN = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/** Plain text for meta and JSON-LD, capped the way structured data wants it. */
function stripHtml(html: string): string {
  return htmlToText(html).slice(0, 300);
}

function schemaCondition(condition: string): string {
  switch (condition.toLowerCase()) {
    case 'mint':
    case 'excellent':
      return 'https://schema.org/NewCondition';
    case 'very good':
    case 'good':
    case 'fair':
    default:
      return 'https://schema.org/UsedCondition';
  }
}

@Component({
  selector: 'app-product-detail',
  imports: [ProductBadgeComponent, CardPriceComponent, 
    RouterLink,
    CurrencyPipe,
    TitleCasePipe,
    LocalPricePipe,
    ShareButtonsComponent,
    FocusTrapDirective,
    ImageLightboxComponent,
    ReviewTrustLineComponent,
    ReviewCardComponent,
    DatePipe,
  ],
  templateUrl: './product-detail.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './product-detail.component.scss',
})
export class ProductDetailComponent {
  readonly id = input.required<string>();
  private readonly productStore = inject(ProductStore);
  private readonly categories = inject(CategoryService);
  readonly cartStore = inject(CartStore);
  private readonly seo = inject(SeoService);
  private readonly productService = inject(ProductService);
  private readonly analytics = inject(AnalyticsService);
  private readonly auth = inject(AuthService);
  private readonly favourites = inject(FavouritesService);
  private readonly router = inject(Router);
  private readonly isBrowser = isPlatformBrowser(inject(PLATFORM_ID));
  // Present only during server render; null in the browser. Lets us return a
  // real 404 status for product URLs that don't resolve to a product (e.g.
  // legacy numeric IDs) instead of a soft-404 (200 + "Product not found").
  private readonly responseInit = inject(RESPONSE_INIT, { optional: true });

  private readonly http = inject(HttpClient);
  private readonly reviewsService = inject(ReviewsService);

  /** Verified reviews of this exact piece, shown once it has sold. */
  readonly pieceReviews = signal<ShopReview[]>([]);
  private reviewsLoadedFor: string | null = null;

  /** When an early-access piece goes public (only set while it's subscribers-only). */
  readonly earlyUntil = computed(() => {
    const until = this.product()?.earlyAccessUntilUtc;
    return until && new Date(until).getTime() > Date.now() ? until : null;
  });

  readonly selectedImage = signal<string | null>(null);
  readonly showSalePrompt = signal(false);
  readonly lightboxOpen = signal(false);
  readonly lightboxIndex = signal(0);
  /** The published care guide for this product's fabric, if one exists. */
  readonly careGuide = signal<{ slug: string; name: string } | null>(null);
  private lastResolvedMaterial: string | null = null;
  private pendingFavouriteId: string | null = null;

  private readonly fetchedProduct = signal<Product | null>(null);

  readonly product = computed(() => {
    const param = this.id();
    const store = this.productStore.products();
    return (
      store.find((p) => p.id === param) ??
      store.find((p) => p.slug === param) ??
      this.fetchedProduct()
    );
  });

  readonly allImages = computed(() => {
    const p = this.product();
    if (!p) return [];
    return [p.imageUrl, ...(p.additionalImageUrls ?? [])];
  });

  /** A sold one-of-one piece can't be bought again — surface a "Sold" state instead of Add to Cart. */
  readonly isSold = computed(() => this.availability() === 'sold');

  /** The piece's state by the site-wide rule (see productAvailability), so this page agrees with every card. */
  readonly availability = computed(() => {
    const p = this.product();
    return p ? productAvailability(p) : 'available';
  });

  /** The designer hub this piece belongs to, if its name matches one — cross-linked for every product, not just sold ones. */
  readonly designer = computed(() => {
    const p = this.product();
    return p ? this.designerFor(p) : undefined;
  });

  /** Style/garment hubs this piece belongs to — cross-linked to feed authority into the hub pages. */
  readonly hubs = computed(() => {
    const p = this.product();
    return p
      ? [...this.categories.subCategoriesFor(p, 'style'), ...this.categories.subCategoriesFor(p, 'dresses')]
      : [];
  });

  readonly hubPath = subCategoryPath;

  /** The first designer page a piece sits in (keywords or hand-picked), if any. */
  private designerFor(p: { id: string; name: string }): SubCategory | undefined {
    return this.categories.subCategoriesFor(p, 'designers')[0];
  }

  /**
   * Buyable pieces to surface on a sold listing, so the page never dead-ends a
   * visitor (or the authority a search engine has parked on it): it always
   * offers a live piece to move to. Ranked by relevance — same designer, then
   * same era — falling back to the newest live stock so the strip is never
   * empty. Only computed for sold pieces; live pieces show Add-to-Cart instead.
   */
  readonly relatedPieces = computed(() => {
    const current = this.product();
    if (!current || !this.isSold()) {
      return [];
    }
    const currentDesigner = this.designer();
    const live = this.productStore.liveProducts().filter((p) => p.id !== current.id);
    // liveProducts() is already newest-first; a stable sort by score keeps that
    // ordering within each score band (ES2019 guarantees Array.sort stability).
    const scored = live.map((p) => {
      let score = 0;
      if (currentDesigner && this.designerFor(p)?.slug === currentDesigner.slug) {
        score += 2;
      }
      if (p.era === current.era) {
        score += 1;
      }
      return { p, score };
    });
    scored.sort((a, b) => b.score - a.score);
    return scored.slice(0, 4).map((s) => s.p);
  });

  readonly currentImage = computed(() => this.selectedImage() ?? this.product()?.imageUrl ?? '');

  readonly srcset = imageSrcset;
  readonly srcAt = imageSrcAt;

  readonly productShareUrl = computed(() => {
    const p = this.product();
    if (!p) return '';
    const segment = p.slug || p.id;
    return `https://edenrelics.co.uk/product/${segment}`;
  });

  readonly productShareDescription = computed(() => {
    const p = this.product();
    return p ? stripHtml(p.description) : '';
  });

  /** Adds a start offset so iOS shows a preview frame, unless the URL already has a fragment. */
  videoSrc(url: string): string {
    return url.includes('#') ? url : `${url}#t=0.1`;
  }

  selectImage(url: string): void {
    this.selectedImage.set(url);
  }

  /** Opens the full-screen viewer on whichever photo is showing in the main slot. */
  openLightbox(): void {
    const start = this.allImages().indexOf(this.currentImage());
    this.lightboxIndex.set(Math.max(0, start));
    this.lightboxOpen.set(true);
  }

  /** Leaves the main slot on the last photo viewed, so closing doesn't jump back. */
  closeLightbox(): void {
    const viewed = this.allImages()[this.lightboxIndex()];
    if (viewed) {
      this.selectedImage.set(viewed);
    }
    this.lightboxOpen.set(false);
  }

  toggleFavourite(productId: string): void {
    if (!this.auth.isAuthenticated()) {
      const p = this.product();
      const segment = p?.slug ?? productId;
      this.router.navigate(['/login'], { queryParams: { returnUrl: `/product/${segment}` } });
      return;
    }
    if (this.favourites.isFavourite(productId)) {
      this.favourites.remove(productId);
    } else {
      this.pendingFavouriteId = productId;
      this.showSalePrompt.set(true);
    }
  }

  confirmSaleNotification(notify: boolean): void {
    if (this.pendingFavouriteId) {
      this.favourites.add(this.pendingFavouriteId, notify);
    }
    this.pendingFavouriteId = null;
    this.showSalePrompt.set(false);
  }

  isFavourite(productId: string): boolean {
    return this.favourites.isFavourite(productId);
  }

  /**
   * Marks the current render as a 404. On the server this mutates the shared
   * RESPONSE_INIT (read when @angular/ssr builds the final Response), so the
   * crawler gets a genuine 404 rather than a 200 soft-404. In the browser
   * responseInit is null, so we only tag the page noindex.
   */
  private markNotFound(): void {
    if (this.responseInit) {
      this.responseInit.status = 404;
    }
    this.seo.updateTags({ title: 'Product not found', noIndex: true });
  }

  constructor() {
    this.categories.load();
    if (this.auth.isAuthenticated()) {
      this.favourites.load();
    }
    // Fetch from API if not in store (e.g., direct navigation or newly created product)
    effect(() => {
      const param = this.id();
      const store = this.productStore.products();
      const inStore = store.find((p) => p.id === param || p.slug === param);
      if (!inStore && !this.fetchedProduct() && param) {
        const fetch$ = UUID_PATTERN.test(param)
          ? this.productService.getById(param)
          : this.productService.getBySlug(param);
        fetch$.subscribe({
          next: (p) => {
            this.fetchedProduct.set(p ?? null);
            if (!p) {
              this.markNotFound();
            }
          },
        });
      }
    });
    // A sold piece shows the review its buyer left, if there is one.
    effect(() => {
      const p = this.product();
      if (!p || !this.isSold() || this.reviewsLoadedFor === p.id) {
        return;
      }
      this.reviewsLoadedFor = p.id;
      this.reviewsService.getForProduct(p.id).subscribe({
        next: (rows) => this.pieceReviews.set(rows.map(toShopReview)),
        error: () => this.pieceReviews.set([]),
      });
    });
    // Resolve the fabric's care guide (if published) so we can cross-link to it.
    effect(() => {
      const material = this.product()?.material?.trim();
      if (!material) {
        this.careGuide.set(null);
        return;
      }
      if (material === this.lastResolvedMaterial) {
        return;
      }
      this.lastResolvedMaterial = material;
      this.http
        .get<{
          slug: string;
          name: string;
        }>(`${environment.apiUrl}/api/care/resolve?material=${encodeURIComponent(material)}`)
        .subscribe({
          next: (g) => this.careGuide.set(g),
          error: () => this.careGuide.set(null),
        });
    });
    // If we landed on a UUID URL but the product has a slug, swap the URL in-place
    effect(() => {
      const param = this.id();
      const product = this.product();
      if (this.isBrowser && product?.slug && param !== product.slug && UUID_PATTERN.test(param)) {
        this.router.navigate(['/product', product.slug], { replaceUrl: true });
      }
    });
    effect(() => {
      const product = this.product();
      if (product) {
        const canonicalPath = product.slug ? `/product/${product.slug}` : `/product/${product.id}`;
        this.seo.updateTags({
          title: product.name,
          description: stripHtml(product.description),
          url: canonicalPath,
          image: product.imageUrl,
          type: 'product',
          // Subscribers-only for now: keep it out of search until it's public.
          ...(this.earlyUntil() ? { noIndex: true } : {}),
        });
        this.analytics.viewProduct(product.id, product.name, product.price);
        if (this.isBrowser) {
          const params = new URLSearchParams(window.location.search);
          this.productService
            .recordView(product.id, {
              referrer: document.referrer || undefined,
              utmSource: params.get('utm_source') || undefined,
              utmMedium: params.get('utm_medium') || undefined,
              utmCampaign: params.get('utm_campaign') || undefined,
              screenResolution: `${window.screen.width}x${window.screen.height}`,
              // Sold pieces (visible via a collection) don't record views — the API
              // returns 404 for them; swallow it rather than surfacing an error.
            })
            .subscribe({ error: () => {} });
        }
        // Sold pieces show their original price on the page, so the structured data matches.
        const sold = resolveProductStatus(product) === 'sold';
        const activePrice =
          !sold && product.showReduction && product.salePrice ? product.salePrice : product.price;
        const productUrl = `https://edenrelics.co.uk${canonicalPath}`;
        const description = stripHtml(product.description);
        const designer = this.designerFor(product);
        const uploadDate = product.createdAtUtc ?? new Date().toISOString();
        const videos = (product.videoUrls ?? []).map((url, idx) => ({
          '@type': 'VideoObject',
          name: `${product.name}${product.videoUrls && product.videoUrls.length > 1 ? ` — Video ${idx + 1}` : ''}`,
          description,
          thumbnailUrl: product.imageUrl,
          uploadDate,
          contentUrl: url,
        }));
        const graph: object[] = [
          {
            '@type': 'BreadcrumbList',
            itemListElement: [
              { '@type': 'ListItem', position: 1, name: 'Home', item: 'https://edenrelics.co.uk' },
              { '@type': 'ListItem', position: 2, name: product.name, item: productUrl },
            ],
          },
          {
            '@type': 'Product',
            name: product.name,
            description,
            // Google Merchant listings require a non-empty image; guard against
            // any falsy/blank URLs slipping into the array.
            image: [product.imageUrl, ...(product.additionalImageUrls ?? [])].filter(Boolean),
            sku: product.id,
            url: productUrl,
            // brand is the garment's maker, and it is omitted when we don't know
            // it. It used to fall back to the shop name, which fired on 57 of 72
            // live products (2026-08-04): Eden Relics is the seller — already
            // stated on the offer — not the manufacturer of a 1970s Van Allan
            // maxi dress, and claiming otherwise attaches 57 unrelated garments
            // to the brand entity. Only the ten curated designers have matchers;
            // the maker is often in the product name but as free text, with no
            // reliable way to tell "Pacific Legend" from "Handmade".
            ...(designer ? { brand: { '@type': 'Brand', name: designer.name } } : {}),
            category: product.era,
            // Apparel attributes Google reads when they are present.
            ...(product.size ? { size: product.size } : {}),
            ...(product.material ? { material: product.material } : {}),
            itemCondition: schemaCondition(product.condition),
            ...(videos.length > 0 ? { video: videos.length === 1 ? videos[0] : videos } : {}),
            offers: {
              '@type': 'Offer',
              url: productUrl,
              price: activePrice,
              priceCurrency: 'GBP',
              availability: product.inStock
                ? 'https://schema.org/InStock'
                : 'https://schema.org/OutOfStock',
              itemCondition: schemaCondition(product.condition),
              seller: { '@type': 'Organization', name: 'Eden Relics' },
              // Free standard UK shipping — matches ShippingZones 'uk-standard'.
              shippingDetails: {
                '@type': 'OfferShippingDetails',
                shippingRate: { '@type': 'MonetaryAmount', value: '0', currency: 'GBP' },
                shippingDestination: { '@type': 'DefinedRegion', addressCountry: 'GB' },
                deliveryTime: {
                  '@type': 'ShippingDeliveryTime',
                  handlingTime: {
                    '@type': 'QuantitativeValue',
                    minValue: 0,
                    maxValue: 2,
                    unitCode: 'DAY',
                  },
                  transitTime: {
                    '@type': 'QuantitativeValue',
                    minValue: 3,
                    maxValue: 5,
                    unitCode: 'DAY',
                  },
                },
              },
              // 14-day cancellation right (Consumer Contracts Regs 2013); the
              // buyer covers return postage for change-of-mind returns.
              hasMerchantReturnPolicy: {
                '@type': 'MerchantReturnPolicy',
                applicableCountry: 'GB',
                returnPolicyCategory: 'https://schema.org/MerchantReturnFiniteReturnWindow',
                merchantReturnDays: 14,
                returnMethod: 'https://schema.org/ReturnByMail',
                returnFees: 'https://schema.org/ReturnShippingFees',
              },
            },
          },
        ];
        this.seo.setJsonLd({
          '@context': 'https://schema.org',
          '@graph': graph,
        });
      }
    });
  }
}
