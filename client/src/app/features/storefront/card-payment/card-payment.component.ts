import { CurrencyPipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  afterNextRender,
  inject,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import type { PaymentIntent, Stripe, StripeElements } from '@stripe/stripe-js';
import { firstValueFrom } from 'rxjs';
import { extractErrorMessage } from '../../../core/models/problem-details';
import { ThemeService } from '../../../core/services/theme.service';
import { BannerComponent } from '../../../shared/ui/banner/banner.component';
import { ButtonComponent } from '../../../shared/ui/button/button.component';
import { PaymentsService } from '../../payments/data/payments.service';
import { StripeService } from '../../payments/data/stripe.service';

const NOT_LOADED = 'The card form could not be loaded. Reload the page to try again.';
const NOT_PAID = 'The payment did not go through. You can try again until the time is up.';

@Component({
  selector: 'app-card-payment',
  imports: [CurrencyPipe, BannerComponent, ButtonComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (error(); as msg) {
      <div class="mt-3"><app-banner kind="error" [message]="msg" /></div>
    }
    @if (loading()) {
      <p class="mt-3 text-sm text-text-muted" role="status">Loading the card form…</p>
    }

    <form class="mt-3" (submit)="pay($event)">
      <div #card></div>
      @if (ready()) {
        <button app-button class="mt-4" type="submit" [loading]="paying()">
          Pay {{ amount() | currency }}
        </button>
      }
    </form>
  `,
})
export class CardPaymentComponent {
  private readonly payments = inject(PaymentsService);
  private readonly stripeService = inject(StripeService);
  private readonly theme = inject(ThemeService);
  private readonly card = viewChild.required<ElementRef<HTMLElement>>('card');

  readonly orderId = input.required<string>();
  readonly amount = input.required<number>();
  readonly publishableKey = input.required<string>();
  readonly confirmed = output<void>();
  readonly refused = output<string>();

  protected readonly loading = signal(true);
  protected readonly ready = signal(false);
  protected readonly paying = signal(false);
  protected readonly error = signal<string | null>(null);

  private stripe?: Stripe;
  private elements?: StripeElements;
  private isDestroyed = false;

  constructor() {
    inject(DestroyRef).onDestroy(() => {
      this.isDestroyed = true;
      this.elements?.getElement('payment')?.destroy();
    });
    afterNextRender(() => void this.start());
  }

  protected async pay(event: Event): Promise<void> {
    event.preventDefault();

    if (!this.stripe || !this.elements || this.paying()) {
      return;
    }

    this.error.set(null);
    this.paying.set(true);

    try {
      const { error, paymentIntent } = await this.stripe.confirmPayment({
        elements: this.elements,
        confirmParams: { return_url: window.location.origin + window.location.pathname },
        redirect: 'if_required',
      });

      if (this.isDestroyed) {
        return;
      }

      if (isTaken(paymentIntent ?? error?.payment_intent)) {
        this.confirmed.emit();
        return;
      }

      const isForTheShopper = error?.type === 'card_error' || error?.type === 'validation_error';
      this.error.set((isForTheShopper && error.message) || NOT_PAID);
    } catch {
      this.error.set(NOT_PAID);
    } finally {
      this.paying.set(false);
    }
  }

  private async start(): Promise<void> {
    try {
      const [stripe, clientSecret] = await Promise.all([
        this.stripeService.load(this.publishableKey()),
        firstValueFrom(this.payments.clientSecret(this.orderId())),
      ]);
      const { paymentIntent } = await stripe.retrievePaymentIntent(clientSecret);

      if (this.isDestroyed) {
        return;
      }

      if (isTaken(paymentIntent)) {
        this.confirmed.emit();
        return;
      }

      this.mount(stripe, clientSecret);
    } catch (error) {
      if (this.isDestroyed) {
        return;
      }

      this.loading.set(false);

      if (error instanceof HttpErrorResponse) {
        this.refused.emit(extractErrorMessage(error));
      } else {
        this.error.set(NOT_LOADED);
      }
    }
  }

  private mount(stripe: Stripe, clientSecret: string): void {
    this.stripe = stripe;
    this.elements = stripe.elements({
      clientSecret,
      appearance: { theme: this.theme.theme() === 'dark' ? 'night' : 'stripe' },
    });

    const card = this.elements.create('payment');
    card.on('ready', () => {
      this.loading.set(false);
      this.ready.set(true);
    });
    card.on('loaderror', () => {
      this.loading.set(false);
      this.error.set(NOT_LOADED);
    });
    card.mount(this.card().nativeElement);
  }
}

function isTaken(paymentIntent: PaymentIntent | undefined): boolean {
  return paymentIntent?.status === 'succeeded' || paymentIntent?.status === 'processing';
}
