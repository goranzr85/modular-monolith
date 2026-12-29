import { CurrencyPipe } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  input,
  numberAttribute,
  signal,
} from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { EMPTY, catchError, map, of, startWith, switchMap, tap } from 'rxjs';
import { extractErrorMessage } from '../../../core/models/problem-details';
import { BannerComponent } from '../../../shared/ui/banner/banner.component';
import { PaginationComponent } from '../../../shared/ui/pagination/pagination.component';
import { CatalogService } from '../../catalog/data/catalog.service';
import { AvailabilityService, StockLabels } from '../data/availability.service';
import { StockLabelComponent } from '../stock-label/stock-label.component';

const DEFAULT_PAGE_SIZE = 20;

@Component({
  selector: 'app-storefront-product-list',
  imports: [CurrencyPipe, RouterLink, BannerComponent, PaginationComponent, StockLabelComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="flex flex-wrap items-center justify-between gap-3">
      <h1 class="text-xl font-semibold text-text">Products</h1>
      <form role="search" class="flex gap-2" (submit)="find($event, box.value)">
        <input
          #box
          type="search"
          class="app-input w-64"
          aria-label="Search products"
          placeholder="Search by name or SKU"
          [value]="search() ?? ''"
        />
        <button type="submit" class="app-input w-auto">Search</button>
      </form>
    </div>

    @if (errorMessage(); as msg) {
      <div class="mt-4"><app-banner kind="error" [message]="msg" /></div>
    }

    @if (products(); as result) {
      @if (result.items.length === 0) {
        <p class="mt-6 text-sm text-text-muted">No products found.</p>
      }

      <ul class="mt-4 grid grid-cols-2 gap-4 md:grid-cols-4" data-testid="products">
        @for (product of result.items; track product.sku) {
          <li class="app-card overflow-hidden">
            <a [routerLink]="['/products', product.sku]" class="block hover:bg-bg">
              @if (product.imageUrl) {
                <img
                  [src]="catalog.imageSource(product.imageUrl)"
                  [alt]="product.name"
                  class="aspect-square w-full object-cover"
                />
              } @else {
                <div class="aspect-square w-full bg-skeleton-base"></div>
              }
              <div class="p-3">
                <h2 class="text-sm font-medium text-text">{{ product.name }}</h2>
                <p class="mt-1 text-sm text-text">{{ product.price | currency: 'USD' }}</p>
                <app-stock-label [label]="labels().get(product.sku)" />
              </div>
            </a>
          </li>
        }
      </ul>

      <app-pagination
        [totalItems]="result.totalCount"
        [pageIndex]="pageNumber() - 1"
        [pageSize]="size()"
        [pageSizeOptions]="[10, 20, 50, 100]"
        (pageChange)="show({ page: $event + 1 })"
        (pageSizeChange)="show({ pageSize: $event, page: 1 })"
      />
    }
  `,
})
export class ProductListComponent {
  readonly page = input<string>();
  readonly pageSize = input<string>();
  readonly search = input<string>();

  protected readonly catalog = inject(CatalogService);
  private readonly availability = inject(AvailabilityService);
  private readonly router = inject(Router);

  protected readonly errorMessage = signal<string | null>(null);
  protected readonly pageNumber = computed(() => numberAttribute(this.page(), 1));
  protected readonly size = computed(() => numberAttribute(this.pageSize(), DEFAULT_PAGE_SIZE));

  private readonly query = computed(() => ({
    page: this.pageNumber(),
    pageSize: this.size(),
    search: this.search() ?? '',
  }));

  protected readonly products = toSignal(
    toObservable(this.query).pipe(
      tap(() => this.errorMessage.set(null)),
      switchMap((q) =>
        this.catalog.list(q.page, q.pageSize, q.search).pipe(
          catchError((error) => {
            this.errorMessage.set(extractErrorMessage(error));
            return EMPTY;
          }),
        ),
      ),
    ),
  );

  protected readonly labels = toSignal(
    toObservable(computed(() => this.products()?.items.map((p) => p.sku) ?? [])).pipe(
      switchMap((skus) => this.availability.labels(skus).pipe(startWith<StockLabels>(new Map()))),
    ),
    { initialValue: new Map() as StockLabels },
  );

  protected find(event: Event, text: string): void {
    event.preventDefault();
    this.show({ search: text.trim() || null, page: null });
  }

  protected show(queryParams: Record<string, string | number | null>): void {
    void this.router.navigate(['/'], { queryParams, queryParamsHandling: 'merge' });
  }
}
