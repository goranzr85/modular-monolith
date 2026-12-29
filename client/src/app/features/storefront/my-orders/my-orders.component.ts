import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { EMPTY, catchError, switchMap, tap } from 'rxjs';
import { extractErrorMessage } from '../../../core/models/problem-details';
import { BannerComponent } from '../../../shared/ui/banner/banner.component';
import { PaginationComponent } from '../../../shared/ui/pagination/pagination.component';
import { SkeletonComponent } from '../../../shared/ui/skeleton/skeleton.component';
import { ORDER_STATE_LABELS } from '../../orders/data/orders.models';
import { MyOrdersService } from '../data/my-orders.service';

@Component({
  selector: 'app-storefront-my-orders',
  imports: [
    CurrencyPipe,
    DatePipe,
    RouterLink,
    BannerComponent,
    PaginationComponent,
    SkeletonComponent,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1 class="text-xl font-semibold text-text">My orders</h1>

    @if (errorMessage(); as msg) {
      <div class="mt-4"><app-banner kind="error" [message]="msg" /></div>
    }

    @if (orders(); as result) {
      @if (result.totalCount === 0) {
        <p class="mt-4 text-sm text-text-muted">You have no orders yet.</p>
        <a
          routerLink="/"
          class="mt-2 inline-block text-sm font-medium text-accent hover:text-accent-hover"
          >Browse products</a
        >
      } @else {
        <ul class="mt-4 divide-y divide-border border-y border-border" data-testid="orders">
          @for (order of result.items; track order.id) {
            <li class="flex flex-wrap items-center gap-4 py-3 text-sm">
              <a
                [routerLink]="['/orders', order.id]"
                class="font-mono font-medium text-accent hover:text-accent-hover"
                >{{ order.number }}</a
              >
              <span class="flex-1 text-text-muted">{{ order.placedAt | date: 'medium' }}</span>
              <span class="text-text">{{ labels[order.state] }}</span>
              <span class="w-24 text-right tabular-nums text-text">{{
                order.total | currency: 'USD'
              }}</span>
            </li>
          }
        </ul>

        <app-pagination
          [totalItems]="result.totalCount"
          [pageIndex]="page() - 1"
          [pageSize]="pageSize()"
          [pageSizeOptions]="[10, 20, 50, 100]"
          (pageChange)="page.set($event + 1)"
          (pageSizeChange)="pageSize.set($event); page.set(1)"
        />
      }
    } @else if (!errorMessage()) {
      <div class="mt-4"><app-skeleton height="8rem" /></div>
    }
  `,
})
export class MyOrdersComponent {
  private readonly ordersService = inject(MyOrdersService);

  protected readonly labels = ORDER_STATE_LABELS;
  protected readonly page = signal(1);
  protected readonly pageSize = signal(20);
  protected readonly errorMessage = signal<string | null>(null);

  protected readonly orders = toSignal(
    toObservable(computed(() => ({ page: this.page(), pageSize: this.pageSize() }))).pipe(
      tap(() => this.errorMessage.set(null)),
      switchMap(({ page, pageSize }) =>
        this.ordersService.list(page, pageSize).pipe(
          catchError((error) => {
            this.errorMessage.set(extractErrorMessage(error));
            return EMPTY;
          }),
        ),
      ),
    ),
  );
}
