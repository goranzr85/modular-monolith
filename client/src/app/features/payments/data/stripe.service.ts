import { Injectable } from '@angular/core';
import type { Stripe } from '@stripe/stripe-js';
import { loadStripe } from '@stripe/stripe-js/pure';

@Injectable({ providedIn: 'root' })
export class StripeService {
  private loading?: Promise<Stripe>;

  load(publishableKey: string): Promise<Stripe> {
    this.loading ??= this.start(publishableKey).catch((error: unknown) => {
      this.loading = undefined;
      throw error;
    });

    return this.loading;
  }

  private async start(publishableKey: string): Promise<Stripe> {
    const stripe = await loadStripe(publishableKey);

    if (stripe === null) {
      throw new Error('Stripe.js needs a browser.');
    }

    return stripe;
  }
}
