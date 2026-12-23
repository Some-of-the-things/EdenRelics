import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { environment } from '../../../environments/environment';
import { CategoryService } from '../../services/category.service';
import { SeoService } from '../../services/seo.service';
import { ProductStore } from '../../store/product.store';
import { DesignerPageComponent } from './designer-page.component';

const LAURA_ASHLEY = 'how-to-identify-and-date-vintage-laura-ashley-dresses';

describe('DesignerPageComponent further reading', () => {
  let http: HttpTestingController;
  const products = signal<unknown[]>([]);
  let jsonLd: string;

  function create(slug: string): ComponentFixture<DesignerPageComponent> {
    const params = convertToParamMap({ slug });
    TestBed.configureTestingModule({
      imports: [DesignerPageComponent],
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: ActivatedRoute, useValue: { paramMap: of(params), snapshot: { paramMap: params } } },
        { provide: ProductStore, useValue: { liveProducts: products } },
        { provide: SeoService, useValue: { updateTags: () => undefined, setJsonLd: (v: object) => (jsonLd = JSON.stringify(v)) } },
        {
          provide: CategoryService,
          useValue: {
            load: () => undefined,
            loaded: signal(true),
            find: () => ({ id: slug, slug, name: slug, contentKey: slug, intro: '', body: '', tagline: '' }),
            productsIn: (_: unknown, all: unknown[]) => all,
          },
        },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(DesignerPageComponent);
    fixture.detectChanges();
    return fixture;
  }

  function blogLinks(fixture: ComponentFixture<DesignerPageComponent>): (string | null)[] {
    fixture.detectChanges();
    const links = (fixture.nativeElement as HTMLElement).querySelectorAll('a[href^="/blog/"]');
    return Array.from(links).map((a) => a.getAttribute('href'));
  }

  beforeEach(() => products.set([]));
  afterEach(() => http.verify());

  it('leaves out a draft post, and the empty section with it', () => {
    const fixture = create('laura-ashley');
    http.expectOne(`${environment.apiUrl}/api/blog`).flush([{ slug: 'something-else' }]);

    expect(blogLinks(fixture)).toEqual([]);
    expect((fixture.nativeElement as HTMLElement).textContent).not.toContain('Further reading');
  });

  it('links a post once it is published', () => {
    const fixture = create('laura-ashley');
    http.expectOne(`${environment.apiUrl}/api/blog`).flush([{ slug: LAURA_ASHLEY }]);

    expect(blogLinks(fixture)).toEqual([`/blog/${LAURA_ASHLEY}`]);
  });

  it('shows no links when the post list cannot be loaded', () => {
    const fixture = create('laura-ashley');
    http.expectOne(`${environment.apiUrl}/api/blog`).flush('', { status: 500, statusText: 'Error' });

    expect(blogLinks(fixture)).toEqual([]);
  });

  it('puts pieces that load after the page into the structured data', () => {
    const fixture = create('laura-ashley');
    http.expectOne(`${environment.apiUrl}/api/blog`).flush([]);
    expect(jsonLd).toContain('"numberOfItems":0');

    products.set([{ id: '1', slug: 'late-dress', name: 'Late dress', imageUrl: '' }]);
    fixture.detectChanges();

    expect(jsonLd).toContain('/product/late-dress');
  });
});
