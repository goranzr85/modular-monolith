import { CurrencyPipe, DatePipe } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  input,
  signal,
  untracked,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { EMPTY, Observable, Subscription, catchError, repeat, takeWhile } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { PERMISSIONS } from '../../../core/auth/permissions';
import { extractErrorMessage } from '../../../core/models/problem-details';
import { BannerComponent } from '../../../shared/ui/banner/banner.component';
import { ButtonComponent } from '../../../shared/ui/button/button.component';
import { SkeletonComponent } from '../../../shared/ui/skeleton/skeleton.component';
import {
  PAYMENT_STATUS_LABELS,
  PaymentDetails,
  REFUND_STATUS_LABELS,
  isRefundOpen,
} from '../../payments/data/payments.models';
import { PaymentsService } from '../../payments/data/payments.service';
import { CancelOrderComponent } from '../cancel-order/cancel-order.component';
import {
  CANCELLATION_REASON_LABELS,
  ORDERS_TO_SHIP,
  ORDER_STATE_LABELS,
  OrderDetails,
  canBeCanceled,
  canBeShipped,
} from '../data/orders.models';
import { OrdersService } from '../data/orders.service';
import { OrderItemsComponent } from '../order-items/order-items.component';

const REFUND_POLLING = 2_000;

@Component({
  selector: 'app-order-detail',
  imports: [
    CurrencyPipe,
    DatePipe,
    RouterLink,
    BannerComponent,
    ButtonComponent,
    SkeletonComponent,
    CancelOrderComponent,
    OrderItemsComponent,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <a
      routerLink="/console/orders"
      [queryParams]="ordersToShip"
      class="text-sm text-text-muted hover:text-text"
      >&larr; Orders</a
    >

    @if (loadError(); as msg) {
      <div class="mt-4"><app-banner kind="error" [message]="msg" /></div>
    }
    @if (actionError(); as msg) {
      <div class="mt-4"><app-banner kind="error" [message]="msg" /></div>
    }

    @if (order(); as o) {
      <h1 class="mt-4 text-lg font-semibold text-text">
        Order <span class="font-mono">{{ o.number }}</span>
      </h1>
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
              <a
                [routerLink]="['/console/customers', o.customerId]"
                class="ml-2 font-medium text-accent hover:text-accent-hover"
                >View customer</a
              >
            }
          </dd>
        </div>
        <div>
          <dt class="text-xs font-medium uppercase tracking-wide text-text-faint">
            Shipping address
          </dt>
          <dd class="mt-1 text-sm text-text">
            {{ o.shippingAddress.street }}, {{ o.shippingAddress.city }},
            {{ o.shippingAddress.state }} {{ o.shippingAddress.zip }}
          </dd>
        </div>
        @for (step of steps(); track step.label) {
          <div>
            <dt class="text-xs font-medium uppercase tracking-wide text-text-faint">
              {{ step.label }}
            </dt>
            <dd class="mt-1 text-sm text-text">{{ step.time | date: 'medium' }}</dd>
          </div>
        }
        @if (payment(); as p) {
          <div>
            <dt class="text-xs font-medium uppercase tracking-wide text-text-faint">Payment</dt>
            <dd class="mt-1 text-sm text-text" data-testid="payment">
              {{ paymentLabels[p.status] }} · {{ p.amount | currency }}
            </dd>
          </div>
          @if (p.refundStatus; as status) {
            <div>
              <dt class="text-xs font-medium uppercase tracking-wide text-text-faint">Refund</dt>
              <dd
                class="mt-1 text-sm"
                [class.text-danger]="status === 'Failed'"
                data-testid="refund"
              >
                {{ refundLabels[status] }}
                @if (refundedAt(); as time) {
                  <span class="text-text-muted">· {{ time | date: 'medium' }}</span>
                }
              </dd>
            </div>
          }
        }
      </dl>

      <app-order-items class="mt-4 block" [order]="o" />

      @if (canShip()) {
        <button
          app-button
          type="button"
          class="mt-4"
          [loading]="shipping()"
          [disabled]="canceling()"
          (click)="ship()"
        >
          Confirm shipment
        </button>
      }
      @if (canCancel()) {
        <app-cancel-order
          class="mt-4 block"
          [canceling]="canceling()"
          [refunded]="o.state === 'Paid'"
          (confirmed)="cancel()"
        />
      }
    } @else if (!loadError()) {
      <div class="mt-4"><app-skeleton height="16rem" /></div>
    }
  `,
})
export class OrderDetailComponent {
  private readonly ordersService = inject(OrdersService);
  private readonly paymentsService = inject(PaymentsService);
  private readonly auth = inject(AuthService);
  private readonly destroyRef = inject(DestroyRef);
  private loading?: Subscription;
  private loadingPayment?: Subscription;

  readonly id = input.required<string>();

  protected readonly stateLabels = ORDER_STATE_LABELS;
  protected readonly reasonLabels = CANCELLATION_REASON_LABELS;
  protected readonly order = signal<OrderDetails | null>(null);
  protected readonly payment = signal<PaymentDetails | null>(null);
  protected readonly paymentLabels = PAYMENT_STATUS_LABELS;
  protected readonly refundLabels = REFUND_STATUS_LABELS;
  protected readonly loadError = signal<string | null>(null);
  protected readonly actionError = signal<string | null>(null);
  protected readonly canceling = signal(false);
  protected readonly shipping = signal(false);
  protected readonly ordersToShip = ORDERS_TO_SHIP;

  protected readonly canViewCustomer = computed(() =>
    this.auth.hasPermission(PERMISSIONS.customer.view),
  );
  protected readonly canShip = computed(() => {
    const order = this.order();

    return (
      order !== null && canBeShipped(order.state) && this.auth.hasPermission(PERMISSIONS.order.ship)
    );
  });
  protected readonly canCancel = computed(() => {
    const order = this.order();

    return (
      order !== null &&
      canBeCanceled(order.state) &&
      this.auth.hasPermission(PERMISSIONS.order.cancel)
    );
  });

  protected readonly refundedAt = computed(() => {
    const payment = this.payment();

    return payment?.refundStatus === 'Failed' ? payment.refundFailedAt : payment?.refundCompletedAt;
  });

  protected readonly steps = computed(() => {
    const order = this.order();

    return [
      { label: 'Placed', time: order?.placedAt },
      { label: 'Stock reserved', time: order?.stockReservedAt },
      {
        label: 'Pay until',
        time: order?.state === 'AwaitingPayment' ? order.paymentDeadline : null,
      },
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
        this.payment.set(null);
        this.actionError.set(null);
        this.load();
      });
    });
  }

  protected ship(): void {
    this.shipping.set(true);
    this.change(this.ordersService.ship(this.id()));
  }

  protected cancel(): void {
    this.canceling.set(true);
    this.change(this.ordersService.cancel(this.id()));
  }

  private change(request: Observable<unknown>): void {
    this.actionError.set(null);
    request.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => this.afterChange(null),
      error: (error) => this.afterChange(extractErrorMessage(error)),
    });
  }

  private afterChange(error: string | null): void {
    this.actionError.set(error);
    this.canceling.set(false);
    this.shipping.set(false);
    this.load();
  }

  private load(): void {
    this.loading?.unsubscribe();
    this.loadingPayment?.unsubscribe();
    this.loadError.set(null);
    this.loading = this.ordersService
      .get(this.id())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (order) => {
          this.order.set(order);
          this.loadPayment(order);
        },
        error: (error) => this.loadError.set(extractErrorMessage(error)),
      });
  }

  private loadPayment(order: OrderDetails): void {
    if (!this.auth.hasPermission(PERMISSIONS.payment.view)) {
      return;
    }

    this.loadingPayment = this.paymentsService
      .get(order.id)
      .pipe(
        repeat({ delay: REFUND_POLLING }),
        takeWhile((payment) => isRefundOpen(payment, order.state), true),
        catchError(() => EMPTY),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((payment) => this.payment.set(payment));
  }
}
