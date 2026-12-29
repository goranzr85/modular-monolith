import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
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
import { Router, RouterLink } from '@angular/router';
import { Subscription } from 'rxjs';
import { CartService } from '../../../core/cart/cart.service';
import { extractErrorMessage } from '../../../core/models/problem-details';
import { NotificationService } from '../../../core/services/notification.service';
import { BannerComponent } from '../../../shared/ui/banner/banner.component';
import { ButtonComponent } from '../../../shared/ui/button/button.component';
import { SkeletonComponent } from '../../../shared/ui/skeleton/skeleton.component';
import { CancelOrderComponent } from '../../orders/cancel-order/cancel-order.component';
import {
  CancellationReason,
  ORDER_STATE_LABELS,
  OrderDetails,
  canBeCanceled,
} from '../../orders/data/orders.models';
import { OrderItemsComponent } from '../../orders/order-items/order-items.component';
import { MyOrdersService } from '../data/my-orders.service';
import { OrderPaymentComponent } from '../order-payment/order-payment.component';

const SECOND = 1_000;
const FAST_POLLING_TIME = 30 * SECOND;
const FAST_POLLING = 2 * SECOND;
const SLOW_POLLING = 10 * SECOND;
const LONG_RESERVATION = 15 * SECOND;

const REASONS: Record<CancellationReason, string> = {
  OutOfStock: 'Some items were not available in the quantity you ordered, so nothing was reserved.',
  PaymentExpired: 'The order was not paid in time.',
  CanceledByCustomer: 'You canceled this order.',
  CanceledByOperator: 'The shop canceled this order.',
};

@Component({
  selector: 'app-storefront-order-page',
  imports: [
    DatePipe,
    RouterLink,
    BannerComponent,
    ButtonComponent,
    SkeletonComponent,
    CancelOrderComponent,
    OrderItemsComponent,
    OrderPaymentComponent,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <a routerLink="/orders" class="text-sm text-text-muted hover:text-text">&larr; My orders</a>

    @if (loadError(); as msg) {
      <div class="mt-4"><app-banner kind="error" [message]="msg" /></div>
    }
    @if (cancelError(); as msg) {
      <div class="mt-4"><app-banner kind="error" [message]="msg" /></div>
    }

    @if (order(); as o) {
      <h1 class="mt-2 text-xl font-semibold text-text">
        Order <span class="font-mono">{{ o.number }}</span>
      </h1>
      <p class="mt-1 text-sm text-text-muted">Placed {{ o.placedAt | date: 'medium' }}</p>

      <section class="app-card mt-4 p-5">
        <h2 class="font-medium text-text" data-testid="state">{{ labels[o.state] }}</h2>
        <p class="mt-1 text-sm text-text" role="status">{{ explanation() }}</p>
        @if (o.state === 'AwaitingPayment') {
          @if (timeLeft(); as left) {
            <p class="mt-1 text-sm text-text">
              Time left to pay: <b class="tabular-nums" data-testid="time-left">{{ left }}</b>
            </p>
          }
        }
        @if (hasPayment()) {
          <app-order-payment [order]="o" [isTimeUp]="timeLeft() === null" (changed)="reload()" />
        }
      </section>

      <app-order-items class="mt-4 block" [order]="o" />

      <section class="mt-4 text-sm text-text">
        <h2 class="font-medium">Shipping address</h2>
        <p class="mt-1">{{ o.recipient }}</p>
        <p>
          {{ o.shippingAddress.street }}, {{ o.shippingAddress.city }},
          {{ o.shippingAddress.state }} {{ o.shippingAddress.zip }}
        </p>
      </section>

      @if (canCancel()) {
        <app-cancel-order
          class="mt-6 block"
          [canceling]="canceling()"
          [refunded]="o.state === 'Paid'"
          (confirmed)="cancel()"
        />
      }
      @if (o.state === 'Canceled') {
        <div class="mt-6">
          <button app-button type="button" (click)="orderAgain(o)">Order again</button>
        </div>
      }
    } @else if (!loadError()) {
      <div class="mt-4"><app-skeleton height="16rem" /></div>
    }
  `,
})
export class OrderPageComponent {
  private readonly orders = inject(MyOrdersService);
  private readonly cart = inject(CartService);
  private readonly notifications = inject(NotificationService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  readonly id = input.required<string>();

  protected readonly labels = ORDER_STATE_LABELS;
  protected readonly order = signal<OrderDetails | null>(null);
  protected readonly loadError = signal<string | null>(null);
  protected readonly cancelError = signal<string | null>(null);
  protected readonly canceling = signal(false);
  private readonly now = signal(Date.now());

  private loading?: Subscription;
  private openedAt = 0;
  private loadedAt = 0;
  private isRefused = false;

  protected readonly canCancel = computed(() => {
    const order = this.order();

    return order !== null && canBeCanceled(order.state);
  });

  protected readonly hasPayment = computed(() => {
    const order = this.order();

    return (
      order !== null &&
      order.stockReservedAt !== null &&
      (order.state === 'AwaitingPayment' || order.state === 'Canceled')
    );
  });

  private readonly millisecondsLeft = computed(
    () => Date.parse(this.order()?.paymentDeadline ?? '') - this.now(),
  );

  protected readonly timeLeft = computed(() => {
    const seconds = Math.ceil(this.millisecondsLeft() / SECOND);

    return seconds > 0
      ? `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, '0')}`
      : null;
  });

  protected readonly explanation = computed(() => {
    const order = this.order();

    switch (order?.state) {
      case 'Placed':
        return this.now() - Date.parse(order.placedAt) > LONG_RESERVATION
          ? 'Reserving your items is taking longer than usual. You can leave this page, the order is saved.'
          : 'Reserving your items…';
      case 'AwaitingPayment':
        return this.millisecondsLeft() > 0
          ? 'Your items are reserved.'
          : 'The time to pay is up. Waiting for the shop to close the order…';
      case 'Paid':
        return 'Your order is paid and waits for its shipment.';
      case 'Shipped':
        return 'Your order is on its way.';
      case 'Canceled':
        return order.cancellationReason ? REASONS[order.cancellationReason] : '';
      default:
        return '';
    }
  });

  constructor() {
    effect(() => {
      this.id();
      untracked(() => this.open());
    });

    const timer = setInterval(() => this.tick(), SECOND);
    this.destroyRef.onDestroy(() => clearInterval(timer));
  }

  protected cancel(): void {
    this.loading?.unsubscribe();
    this.cancelError.set(null);
    this.canceling.set(true);
    this.orders
      .cancel(this.id())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => this.afterCancel(null),
        error: (error) => this.afterCancel(extractErrorMessage(error)),
      });
  }

  protected reload(): void {
    this.openedAt = Date.now();
    this.load();
  }

  protected orderAgain(order: OrderDetails): void {
    if (!this.cart.putBack(order.items)) {
      this.notifications.error('Your cart is full, so some items were left out.');
    }

    void this.router.navigate(['/cart']);
  }

  private open(): void {
    this.order.set(null);
    this.loadError.set(null);
    this.cancelError.set(null);
    this.openedAt = Date.now();
    this.isRefused = false;
    this.load();
  }

  private afterCancel(error: string | null): void {
    this.cancelError.set(error);
    this.canceling.set(false);
    this.load();
  }

  private tick(): void {
    this.now.set(Date.now());

    const order = this.order();
    const canChange = !this.isRefused && (order === null || canBeCanceled(order.state));
    const isBusy = this.canceling() || this.loading?.closed === false;
    const pause = Date.now() - this.openedAt < FAST_POLLING_TIME ? FAST_POLLING : SLOW_POLLING;

    if (canChange && !isBusy && !document.hidden && Date.now() - this.loadedAt >= pause) {
      this.load();
    }
  }

  private load(): void {
    const isRepeated = this.order() !== null || this.loadError() !== null;

    this.loading?.unsubscribe();
    this.loadedAt = Date.now();
    this.loading = this.orders
      .get(this.id(), isRepeated)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (order) => {
          this.loadError.set(null);
          this.order.set(order);
        },
        error: (error) => {
          this.isRefused =
            error instanceof HttpErrorResponse && [401, 403, 404].includes(error.status);
          this.loadError.set(extractErrorMessage(error));
        },
      });
  }
}
