import { CurrencyPipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  input,
  output,
  signal,
  untracked,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Subscription } from 'rxjs';
import { extractErrorMessage } from '../../../core/models/problem-details';
import { BannerComponent } from '../../../shared/ui/banner/banner.component';
import { ButtonComponent } from '../../../shared/ui/button/button.component';
import { OrderDetails } from '../../orders/data/orders.models';
import { PaymentDetails, isRefundOpen } from '../../payments/data/payments.models';
import { PaymentsService } from '../../payments/data/payments.service';
import { CardPaymentComponent } from '../card-payment/card-payment.component';

const SECOND = 1_000;
const FAST_POLLING_TIME = 30 * SECOND;
const FAST_POLLING = 2 * SECOND;
const SLOW_POLLING = 10 * SECOND;

@Component({
  selector: 'app-order-payment',
  imports: [CurrencyPipe, BannerComponent, ButtonComponent, CardPaymentComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (error(); as msg) {
      <div class="mt-3"><app-banner kind="error" [message]="msg" /></div>
    }

    @if (message(); as msg) {
      <p class="mt-3 text-sm text-text" role="status" data-testid="payment">{{ msg }}</p>
    }

    @if (canPay() && publishableKey(); as key) {
      <app-card-payment
        [orderId]="order().id"
        [amount]="order().total"
        [publishableKey]="key"
        (confirmed)="confirm()"
        (refused)="afterPay($event)"
      />
    } @else if (canPay()) {
      <div class="mt-3 flex flex-wrap items-center gap-3">
        <button app-button type="button" [loading]="paying()" (click)="pay(true)">Pay</button>
        <button
          app-button
          type="button"
          variant="secondary"
          [disabled]="paying()"
          (click)="pay(false)"
        >
          Decline
        </button>
        <span class="text-sm text-text-muted"
          >{{ order().total | currency }}. Test payment, no card is charged.</span
        >
      </div>
    }
  `,
})
export class OrderPaymentComponent {
  private readonly payments = inject(PaymentsService);
  private readonly destroyRef = inject(DestroyRef);

  readonly order = input.required<OrderDetails>();
  readonly isTimeUp = input(false);
  readonly changed = output<void>();

  protected readonly payment = signal<PaymentDetails | null>(null);
  protected readonly paying = signal(false);
  protected readonly error = signal<string | null>(null);
  private readonly isMissing = signal(false);
  private readonly isConfirmed = signal(false);

  private readonly key = computed(() => `${this.order().id} ${this.order().state}`);
  private loading?: Subscription;
  private openedAt = 0;
  private loadedAt = 0;

  protected readonly canPay = computed(
    () =>
      this.order().state === 'AwaitingPayment' &&
      this.payment()?.status === 'AwaitingPayment' &&
      !this.isConfirmed() &&
      !this.isTimeUp(),
  );

  protected readonly publishableKey = computed(() => this.payment()?.stripePublishableKey);

  protected readonly message = computed(() => {
    const payment = this.payment();

    if (this.order().state === 'AwaitingPayment') {
      if (payment?.status === 'Paid' || this.isConfirmed()) {
        return 'Confirming your payment…';
      }

      return this.isMissing() && !this.isTimeUp() ? 'Preparing the payment…' : null;
    }

    if (this.order().state !== 'Canceled') {
      return null;
    }

    switch (payment?.refundStatus) {
      case 'Pending':
        return 'Your refund is on its way. You get the full amount back.';
      case 'Completed':
        return 'The full amount was refunded.';
      case 'Failed':
        return 'Your refund did not go through. The shop will contact you to return the money.';
      default:
        return payment?.status === 'Paid'
          ? 'Your refund is being prepared. You get the full amount back.'
          : null;
    }
  });

  constructor() {
    effect(() => {
      this.key();
      untracked(() => {
        this.error.set(null);
        this.isConfirmed.set(false);
        this.openedAt = Date.now();
        this.load();
      });
    });

    const timer = setInterval(() => this.tick(), SECOND);
    this.destroyRef.onDestroy(() => clearInterval(timer));
  }

  protected pay(succeeded: boolean): void {
    this.loading?.unsubscribe();
    this.error.set(null);
    this.paying.set(true);
    this.payments
      .payWithFakeGateway(this.order().id, succeeded)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () =>
          this.afterPay(
            succeeded ? null : 'Your card was declined. You can try again until the time is up.',
          ),
        error: (error) => this.afterPay(extractErrorMessage(error)),
      });
  }

  protected confirm(): void {
    this.isConfirmed.set(true);
    this.changed.emit();
  }

  protected afterPay(error: string | null): void {
    this.error.set(error);
    this.paying.set(false);

    if (error === null) {
      this.payment.update((payment) => payment && { ...payment, status: 'Paid' });
    }

    this.load();
    this.changed.emit();
  }

  private tick(): void {
    const isOpen = this.isMissing() || isRefundOpen(this.payment(), this.order().state);
    const isBusy = this.paying() || this.loading?.closed === false;
    const pause = Date.now() - this.openedAt < FAST_POLLING_TIME ? FAST_POLLING : SLOW_POLLING;

    if (isOpen && !isBusy && !document.hidden && Date.now() - this.loadedAt >= pause) {
      this.load();
    }
  }

  private load(): void {
    this.loading?.unsubscribe();
    this.loadedAt = Date.now();
    this.loading = this.payments
      .getMine(this.order().id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (payment) => {
          this.isMissing.set(false);
          this.payment.set(payment);
        },
        error: (error) => {
          const isRefused = error instanceof HttpErrorResponse && [401, 403].includes(error.status);
          this.isMissing.set(!isRefused && this.payment() === null);
        },
      });
  }
}
