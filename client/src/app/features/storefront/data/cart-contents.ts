import { HttpErrorResponse } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { Observable, catchError, forkJoin, map, of, startWith, switchMap, tap, throwError } from 'rxjs';
import { CartService } from '../../../core/cart/cart.service';
import { extractErrorMessage } from '../../../core/models/problem-details';
import { ProductDetails } from '../../catalog/data/catalog.models';
import { CatalogService } from '../../catalog/data/catalog.service';
import { AvailabilityService, StockLabels } from './availability.service';

export interface CartRow {
  sku: string;
  quantity: number;
  /** Null when the catalog no longer has the product. */
  product: ProductDetails | null;
  /** The price seen before, when it differs from today's. */
  oldPrice: number | null;
}

type Products = ReadonlyMap<string, ProductDetails | null>;

/**
 * The cart joined with today's names and prices from the catalog. Provide it
 * in the component that shows the cart, so every visit reads them again.
 */
@Injectable()
export class CartContents {
  private readonly cart = inject(CartService);
  private readonly catalog = inject(CatalogService);
  private readonly availability = inject(AvailabilityService);

  private readonly oldPrices = signal<ReadonlyMap<string, number>>(new Map());
  /** One string, so that a changed quantity does not load the products again. */
  private readonly skus = computed(() => this.cart.items().map((item) => item.sku).sort().join(' '));

  readonly errorMessage = signal<string | null>(null);

  private readonly products = toSignal(
    toObservable(this.skus).pipe(
      tap(() => this.errorMessage.set(null)),
      switchMap((skus) =>
        this.load(skus === '' ? [] : skus.split(' ')).pipe(
          catchError((error) => {
            this.errorMessage.set(extractErrorMessage(error));
            return of(null);
          }),
        ),
      ),
      tap((products) => products && this.comparePrices(products)),
    ),
  );

  readonly labels = toSignal(
    toObservable(this.skus).pipe(
      switchMap((skus) => this.availability.labels(skus === '' ? [] : skus.split(' ')).pipe(startWith<StockLabels>(new Map()))),
    ),
    { initialValue: new Map() as StockLabels },
  );

  /** Null while loading, and when the catalog could not be read. */
  readonly rows = computed<CartRow[] | null>(() => {
    const items = this.cart.items();
    const products = this.products();

    if (!products || items.some((item) => !products.has(item.sku))) {
      return null;
    }

    return items.map(({ sku, quantity }) => ({
      sku,
      quantity,
      product: products.get(sku) ?? null,
      oldPrice: this.oldPrices().get(sku) ?? null,
    }));
  });

  readonly total = computed(() => (this.rows() ?? []).reduce((sum, row) => sum + (row.product?.price ?? 0) * row.quantity, 0));
  readonly hasChangedPrices = computed(() => (this.rows() ?? []).some((row) => row.oldPrice !== null));
  readonly hasMissingProducts = computed(() => (this.rows() ?? []).some((row) => row.product === null));

  private load(skus: string[]): Observable<Products> {
    if (skus.length === 0) {
      return of(new Map());
    }

    return forkJoin(
      skus.map((sku) =>
        this.catalog.get(sku).pipe(
          catchError((error: unknown) =>
            error instanceof HttpErrorResponse && error.status === 404 ? of(null) : throwError(() => error),
          ),
          map((product) => [sku, product] as const),
        ),
      ),
    ).pipe(map((entries) => new Map(entries)));
  }

  private comparePrices(products: Products): void {
    const prices = new Map([...products].flatMap(([sku, product]) => (product ? [[sku, product.price] as const] : [])));
    const changed = this.cart.items().filter((item) => prices.has(item.sku) && prices.get(item.sku) !== item.price);

    if (changed.length > 0) {
      this.oldPrices.update((old) => new Map([...old, ...changed.map((item) => [item.sku, item.price] as const)]));
      this.cart.markPricesSeen(prices);
    }
  }
}
