import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { Subscription } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { PERMISSIONS } from '../../../core/auth/permissions';
import { extractErrorMessage } from '../../../core/models/problem-details';
import { BannerComponent } from '../../../shared/ui/banner/banner.component';
import { SkeletonComponent } from '../../../shared/ui/skeleton/skeleton.component';
import { CancelOrderComponent } from '../cancel-order/cancel-order.component';
import { CANCELLATION_REASON_LABELS, ORDER_STATE_LABELS, OrderDetails, canBeCanceled } from '../data/orders.models';
import { OrdersService } from '../data/orders.service';
import { OrderItemsComponent } from '../order-items/order-items.component';

@Component({
  selector: 'app-order-detail',
  imports: [DatePipe, RouterLink, BannerComponent, SkeletonComponent, CancelOrderComponent, OrderItemsComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <a routerLink="/console/orders" class="text-sm text-text-muted hover:text-text">&larr; Orders</a>

    @if (loadError(); as msg) {
      <div class="mt-4"><app-banner kind="error" [message]="msg" /></div>
    }
    @if (cancelError(); as msg) {
      <div class="mt-4"><app-banner kind="error" [message]="msg" /></div>
    }

    @if (order(); as o) {
      <h1 class="mt-4 text-lg font-semibold text-text">Order <span class="font-mono">{{ o.number }}</span></h1>
      <p class="mt-1 text-sm text-text" data-testid="state">
        {{ stateLabels[o.state] }}
        @if (o.cancellationReason; as reason) {
          <span class="text-text-muted">· {{ reasonLabels[reason] }}</span>
        }
      </p>

      <dl class="app-card mt-4 grid grid-cols-1 gap-x-6 gap-y-4 p-5 sm:grid-cols-2">
        <div>
          <dt class="text-xs font-medium uppercase tracking-wide text-text-faint">Recipient</dt>
          <dd class="mt-1 text-sm text-text">
            {{ o.recipient }}
            @if (canViewCustomer()) {
              <a [routerLink]="['/console/customers', o.customerId]" class="ml-2 font-medium text-accent hover:text-accent-hover">View customer</a>
            }
          </dd>
        </div>
        <div>
          <dt class="text-xs font-medium uppercase tracking-wide text-text-faint">Shipping address</dt>
          <dd class="mt-1 text-sm text-text">
            {{ o.shippingAddress.street }}, {{ o.shippingAddress.city }}, {{ o.shippingAddress.state }} {{ o.shippingAddress.zip }}
          </dd>
        </div>
        @for (step of steps(); track step.label) {
          <div>
            <dt class="text-xs font-medium uppercase tracking-wide text-text-faint">{{ step.label }}</dt>
            <dd class="mt-1 text-sm text-text">{{ step.time | date: 'medium' }}</dd>
          </div>
        }
      </dl>

      <app-order-items class="mt-4 block" [order]="o" />

      @if (canCancel()) {
        <app-cancel-order class="mt-4 block" [canceling]="canceling()" (confirmed)="cancel()" />
      }
    } @else if (!loadError()) {
      <div class="mt-4"><app-skeleton height="16rem" /></div>
    }
  `,
})
export class OrderDetailComponent {
  private readonly ordersService = inject(OrdersService);
  private readonly auth = inject(AuthService);
  private readonly destroyRef = inject(DestroyRef);
  private loading?: Subscription;

  readonly id = input.required<string>();

  protected readonly stateLabels = ORDER_STATE_LABELS;
  protected readonly reasonLabels = CANCELLATION_REASON_LABELS;
  protected readonly order = signal<OrderDetails | null>(null);
  protected readonly loadError = signal<string | null>(null);
  protected readonly cancelError = signal<string | null>(null);
  protected readonly canceling = signal(false);

  protected readonly canViewCustomer = computed(() => this.auth.hasPermission(PERMISSIONS.customer.view));
  protected readonly canCancel = computed(() => {
    const order = this.order();

    return order !== null && canBeCanceled(order.state) && this.auth.hasPermission(PERMISSIONS.order.cancel);
  });

  protected readonly steps = computed(() => {
    const order = this.order();

    return [
      { label: 'Placed', time: order?.placedAt },
      { label: 'Stock reserved', time: order?.stockReservedAt },
      { label: 'Pay until', time: order?.state === 'AwaitingPayment' ? order.paymentDeadline : null },
      { label: 'Paid', time: order?.paidAt },
      { label: 'Shipped', time: order?.shippedAt },
      { label: 'Canceled', time: order?.canceledAt },
    ].filter((step) => step.time);
  });

  constructor() {
    effect(() => {
      this.id();
      untracked(() => {
        this.order.set(null);
        this.cancelError.set(null);
        this.load();
      });
    });
  }

  protected cancel(): void {
    this.cancelError.set(null);
    this.canceling.set(true);
    this.ordersService
      .cancel(this.id())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => this.afterCancel(null),
        error: (error) => this.afterCancel(extractErrorMessage(error)),
      });
  }

  private afterCancel(error: string | null): void {
    this.cancelError.set(error);
    this.canceling.set(false);
    this.load();
  }

  private load(): void {
    this.loading?.unsubscribe();
    this.loadError.set(null);
    this.loading = this.ordersService
      .get(this.id())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (order) => this.order.set(order),
        error: (error) => this.loadError.set(extractErrorMessage(error)),
      });
  }
}
