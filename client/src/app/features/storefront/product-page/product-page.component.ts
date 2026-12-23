import { CurrencyPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { EMPTY, catchError, map, switchMap, tap } from 'rxjs';
import { extractErrorMessage } from '../../../core/models/problem-details';
import { BannerComponent } from '../../../shared/ui/banner/banner.component';
import { CatalogService } from '../../catalog/data/catalog.service';
import { AvailabilityService } from '../data/availability.service';
import { StockLabelComponent } from '../stock-label/stock-label.component';

@Component({
  selector: 'app-storefront-product-page',
  imports: [CurrencyPipe, RouterLink, BannerComponent, StockLabelComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <a routerLink="/" class="text-sm text-text-muted hover:text-text">&larr; Products</a>

    @if (errorMessage(); as msg) {
      <div class="mt-4"><app-banner kind="error" [message]="msg" /></div>
    }

    @if (product(); as p) {
      <article class="mt-4 grid gap-6 md:grid-cols-2">
        @if (p.imageUrl) {
          <img [src]="catalog.imageSource(p.imageUrl)" [alt]="p.name" class="app-card aspect-square w-full object-cover" />
        }
        <div>
          <h1 class="text-xl font-semibold text-text">{{ p.name }}</h1>
          <p class="mt-1 text-xs text-text-faint">{{ p.sku }}</p>
          <p class="mt-3 text-lg text-text">{{ p.price | currency: 'USD' }}</p>
          <app-stock-label [label]="label()" />
          <p class="mt-4 whitespace-pre-line text-sm text-text-muted">{{ p.description }}</p>
        </div>
      </article>
    }
  `,
})
export class ProductPageComponent {
  readonly sku = input.required<string>();

  protected readonly catalog = inject(CatalogService);
  private readonly availability = inject(AvailabilityService);

  protected readonly errorMessage = signal<string | null>(null);

  protected readonly product = toSignal(
    toObservable(this.sku).pipe(
      tap(() => this.errorMessage.set(null)),
      switchMap((sku) =>
        this.catalog.get(sku).pipe(
          catchError((error) => {
            this.errorMessage.set(extractErrorMessage(error));
            return EMPTY;
          }),
        ),
      ),
    ),
  );

  protected readonly label = toSignal(
    toObservable(this.sku).pipe(switchMap((sku) => this.availability.labels([sku]).pipe(map((labels) => labels.get(sku))))),
  );
}
