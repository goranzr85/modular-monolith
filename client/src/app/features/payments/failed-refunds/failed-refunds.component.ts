import { CurrencyPipe, DatePipe, SlicePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { EMPTY, catchError, switchMap, tap } from 'rxjs';
import { extractErrorMessage } from '../../../core/models/problem-details';
import { BannerComponent } from '../../../shared/ui/banner/banner.component';
import { PaginationComponent } from '../../../shared/ui/pagination/pagination.component';
import { PaymentsService } from '../data/payments.service';

@Component({
  selector: 'app-failed-refunds',
  imports: [CurrencyPipe, DatePipe, SlicePipe, RouterLink, BannerComponent, PaginationComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1 class="text-lg font-semibold text-text">Failed refunds</h1>
    <p class="mt-1 text-sm text-text-muted">
      These customers did not get their money back. Settle each refund outside the application.
    </p>

    @if (errorMessage(); as msg) {
      <div class="mt-4"><app-banner kind="error" [message]="msg" /></div>
    }

    @if (refunds(); as result) {
      <div class="app-card mt-4 overflow-x-auto">
        <table class="w-full text-left text-sm">
          <thead class="border-b border-border text-text-muted">
            <tr>
              <th class="px-4 py-3 font-medium">Order</th>
              <th class="px-4 py-3 font-medium">Paid</th>
              <th class="px-4 py-3 font-medium">Refund failed</th>
              <th class="px-4 py-3 text-right font-medium">Amount</th>
            </tr>
          </thead>
          <tbody>
            @for (payment of result.items; track payment.id) {
              <tr class="border-b border-border last:border-0">
                <td class="px-4 py-3 font-mono">
                  <a
                    [routerLink]="['/console/orders', payment.orderId]"
                    class="font-medium text-accent hover:text-accent-hover"
                    >{{ payment.orderId | slice: 0 : 8 }}</a
                  >
                </td>
                <td class="px-4 py-3 text-text-muted">{{ payment.paidAt | date: 'medium' }}</td>
                <td class="px-4 py-3 text-text-muted">
                  {{ payment.refundFailedAt | date: 'medium' }}
                </td>
                <td class="px-4 py-3 text-right">{{ payment.amount | currency }}</td>
              </tr>
            } @empty {
              <tr>
                <td colspan="4" class="px-4 py-3 text-text-muted">No refund has failed.</td>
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
export class FailedRefundsComponent {
  private readonly payments = inject(PaymentsService);

  protected readonly page = signal(1);
  protected readonly pageSize = signal(20);
  protected readonly errorMessage = signal<string | null>(null);

  protected readonly refunds = toSignal(
    toObservable(computed(() => ({ page: this.page(), pageSize: this.pageSize() }))).pipe(
      tap(() => this.errorMessage.set(null)),
      switchMap((q) =>
        this.payments.failedRefunds(q.page, q.pageSize).pipe(
          catchError((error) => {
            this.errorMessage.set(extractErrorMessage(error));
            return EMPTY;
          }),
        ),
      ),
    ),
  );
}
