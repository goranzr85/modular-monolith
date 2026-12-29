import { provideHttpClient } from '@angular/common/http';
import {
  HttpTestingController,
  TestRequest,
  provideHttpClientTesting,
} from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { StripeService } from '../../payments/data/stripe.service';
import { CardPaymentComponent } from './card-payment.component';

describe('CardPaymentComponent', () => {
  let http: HttpTestingController;
  let fixture: ComponentFixture<CardPaymentComponent>;
  let status: string;
  let destroyed: number;
  let mounted: number;
  let confirmed: number;
  let refused: string[];
  let confirmPayment: ReturnType<typeof vi.fn>;
  let load: ReturnType<typeof vi.fn>;

  const text = (): string => fixture.nativeElement.textContent;
  const button = (): HTMLButtonElement | null => fixture.nativeElement.querySelector('button');

  async function settle(): Promise<void> {
    await new Promise((resolve) => setTimeout(resolve));
    await fixture.whenStable();
  }

  async function open(): Promise<void> {
    fixture = TestBed.createComponent(CardPaymentComponent);
    fixture.componentRef.setInput('orderId', 'o-1');
    fixture.componentRef.setInput('amount', 10);
    fixture.componentRef.setInput('publishableKey', 'pk_test');
    fixture.componentInstance.confirmed.subscribe(() => confirmed++);
    fixture.componentInstance.refused.subscribe((message) => refused.push(message));
    TestBed.tick();
    await settle();
  }

  function secret(): TestRequest {
    return http.expectOne(
      (request) =>
        request.method === 'POST' && request.url.endsWith('/my/payments/o-1/client-secret'),
    );
  }

  async function openForm(): Promise<void> {
    await open();
    secret().flush({ clientSecret: 'pi_1_secret' });
    await settle();
  }

  async function pay(): Promise<void> {
    button()!.click();
    await settle();
  }

  beforeEach(() => {
    status = 'requires_payment_method';
    destroyed = 0;
    mounted = 0;
    confirmed = 0;
    refused = [];
    confirmPayment = vi.fn();

    const element = {
      on: (event: string, handler: () => void) => {
        if (event === 'ready') {
          handler();
        }
      },
      mount: () => mounted++,
      destroy: () => destroyed++,
    };
    const stripe = {
      retrievePaymentIntent: async () => ({ paymentIntent: { status } }),
      elements: () => ({ create: () => element, getElement: () => element }),
      confirmPayment,
    };
    load = vi.fn(async () => stripe);

    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: StripeService, useValue: { load } },
      ],
    });
    http = TestBed.inject(HttpTestingController);
  });

  it('shows the card form and confirms the payment', async () => {
    await openForm();
    expect(load).toHaveBeenCalledWith('pk_test');
    expect(mounted).toBe(1);
    expect(button()!.textContent).toContain('Pay $10.00');

    confirmPayment.mockResolvedValue({ paymentIntent: { status: 'succeeded' } });
    await pay();

    expect(confirmPayment.mock.calls[0][0].redirect).toBe('if_required');
    expect(confirmed).toBe(1);
  });

  it.each(['succeeded', 'processing'])(
    'does not show the form after a reload when the payment is %s',
    async (current) => {
      status = current;
      await openForm();

      expect(confirmed).toBe(1);
      expect(mounted).toBe(0);
      expect(button()).toBeNull();
    },
  );

  it('shows why the card was declined and lets the shopper try again', async () => {
    await openForm();
    confirmPayment.mockResolvedValueOnce({
      error: { type: 'card_error', message: 'Your card has insufficient funds.' },
    });
    await pay();
    expect(text()).toContain('Your card has insufficient funds.');
    expect(confirmed).toBe(0);

    confirmPayment.mockResolvedValueOnce({ paymentIntent: { status: 'succeeded' } });
    await pay();

    expect(text()).not.toContain('insufficient funds');
    expect(confirmed).toBe(1);
  });

  it('treats an error about a payment that was already made as paid', async () => {
    await openForm();
    confirmPayment.mockResolvedValue({
      error: { type: 'invalid_request_error', payment_intent: { status: 'succeeded' } },
    });
    await pay();

    expect(confirmed).toBe(1);
  });

  it('does not show technical errors of Stripe', async () => {
    await openForm();
    confirmPayment.mockResolvedValue({ error: { type: 'api_error', message: 'Internal details' } });
    await pay();

    expect(text()).toContain('The payment did not go through.');
    expect(text()).not.toContain('Internal details');
  });

  it('reports why the shop refused the payment', async () => {
    await open();
    secret().flush({ detail: 'This order is canceled.' }, { status: 409, statusText: 'Conflict' });
    await settle();

    expect(refused).toEqual(['This order is canceled.']);
    expect(mounted).toBe(0);
  });

  it('says so when Stripe.js cannot be loaded', async () => {
    load.mockRejectedValue(new Error('Failed to load Stripe.js'));
    await openForm();

    expect(text()).toContain('The card form could not be loaded.');
    expect(button()).toBeNull();
  });

  it('removes the card form when it is left', async () => {
    await openForm();
    fixture.destroy();

    expect(destroyed).toBe(1);
  });
});
