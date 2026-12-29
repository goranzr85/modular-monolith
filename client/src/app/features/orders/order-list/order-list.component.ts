import { CurrencyPipe, DatePipe } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  input,
  linkedSignal,
  signal,
} from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { EMPTY, catchError, switchMap, tap } from 'rxjs';
import { extractErrorMessage } from '../../../core/models/problem-details';
import { BannerComponent } from '../../../shared/ui/banner/banner.component';
import { PaginationComponent } from '../../../shared/ui/pagination/pagination.component';
import { ORDER_STATES, ORDER_STATE_LABELS, OrderState } from '../data/orders.models';
import { OrdersService } from '../data/orders.service';

@Component({
  selector: 'app-order-list',
  imports: [CurrencyPipe, DatePipe, RouterLink, BannerComponent, PaginationComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1 class="text-lg font-semibold text-text">Orders</h1>

    @if (errorMessage(); as msg) {
      <div class="mt-4"><app-banner kind="error" [message]="msg" /></div>
    }

    @if (customerId()) {
      <p class="mt-2 text-sm text-text-muted">
        Showing the orders of one customer.
        <a
          [routerLink]="[]"
          [queryParams]="{ customerId: null }"
          queryParamsHandling="merge"
          class="ml-2 font-medium text-accent hover:text-accent-hover"
          >Show all customers</a
        >
      </p>
    }

    <div class="mt-4 flex flex-wrap gap-3">
      <input
        type="search"
        class="app-input max-w-sm"
        aria-label="Search orders"
        placeholder="Search by order number or recipient"
        (input)="find($event)"
      />
      <select class="app-input max-w-48" aria-label="Order state" (change)="filter($event)">
        <option value="" [selected]="!state()">All states</option>
        @for (option of states; track option) {
          <option [value]="option" [selected]="option === state()">{{ labels[option] }}</option>
        }
      </select>
    </div>

    @if (orders(); as result) {
      <div class="app-card mt-4 overflow-x-auto">
        <table class="w-full text-left text-sm">
          <thead class="border-b border-border text-text-muted">
            <tr>
              <th class="px-4 py-3 font-medium">Order</th>
              <th class="px-4 py-3 font-medium">Placed</th>
              <th class="px-4 py-3 font-medium">Recipient</th>
              <th class="px-4 py-3 font-medium">State</th>
              <th class="px-4 py-3 text-right font-medium">Total</th>
            </tr>
          </thead>
          <tbody>
            @for (order of result.items; track order.id) {
              <tr class="border-b border-border last:border-0">
                <td class="px-4 py-3 font-mono">
                  <a
                    [routerLink]="['/console/orders', order.id]"
                    class="font-medium text-accent hover:text-accent-hover"
                    >{{ order.number }}</a
                  >
                </td>
                <td class="px-4 py-3 text-text-muted">{{ order.placedAt | date: 'medium' }}</td>
                <td class="px-4 py-3">{{ order.recipient }}</td>
                <td class="px-4 py-3">{{ labels[order.state] }}</td>
                <td class="px-4 py-3 text-right">{{ order.total | currency }}</td>
              </tr>
            } @empty {
              <tr>
                <td colspan="5" class="px-4 py-3 text-text-muted">No orders found.</td>
              </tr>
            }
          </tbody>
        </table>
      </div>

      <app-pagination
        [totalItems]="result.totalCount"
        [pageIndex]="page() - 1"
        [pageSize]="pageSize()"
        [pageSizeOptions]="[10, 20, 50, 100]"
        (pageChange)="page.set($event + 1)"
        (pageSizeChange)="pageSize.set($event); page.set(1)"
      />
    }
  `,
})
export class OrderListComponent {
  private readonly ordersService = inject(OrdersService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  readonly state = input(null, {
    transform: (value: unknown): OrderState | null =>
      ORDER_STATES.find((state) => state === value) ?? null,
  });
  readonly customerId = input<string>();

  protected readonly states = ORDER_STATES;
  protected readonly labels = ORDER_STATE_LABELS;
  protected readonly page = linkedSignal({
    source: () => ({ state: this.state(), customerId: this.customerId() }),
    computation: () => 1,
  });
  protected readonly pageSize = signal(20);
  protected readonly search = signal('');
  protected readonly errorMessage = signal<string | null>(null);

  protected readonly orders = toSignal(
    toObservable(
      computed(() => ({
        page: this.page(),
        pageSize: this.pageSize(),
        search: this.search(),
        state: this.state(),
        customerId: this.customerId() || null,
      })),
    ).pipe(
      tap(() => this.errorMessage.set(null)),
      switchMap((q) =>
        this.ordersService.list(q.page, q.pageSize, q.search, q.state, q.customerId).pipe(
          catchError((error) => {
            this.errorMessage.set(extractErrorMessage(error));
            return EMPTY;
          }),
        ),
      ),
    ),
  );

  protected find(event: Event): void {
    this.search.set((event.target as HTMLInputElement).value);
    this.page.set(1);
  }

  protected filter(event: Event): void {
    const state = (event.target as HTMLSelectElement).value || null;
    void this.router.navigate([], {
      relativeTo: this.route,
      queryParams: { state },
      queryParamsHandling: 'merge',
    });
  }
}
