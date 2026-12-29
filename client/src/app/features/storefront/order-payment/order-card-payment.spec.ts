import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { DebugElement } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { OrderDetails } from '../../orders/data/orders.models';
import { StripeService } from '../../payments/data/stripe.service';
import { CardPaymentComponent } from '../card-payment/card-payment.component';
import { OrderPaymentComponent } from './order-payment.component';

const ORDER = { id: 'o-1', state: 'AwaitingPayment', total: 10 } as OrderDetails;

describe('OrderPaymentComponent with Stripe', () => {
  let http: HttpTestingController;
  let fixture: ComponentFixture<OrderPaymentComponent>;
  let changes: number;

  const text = (): string => fixture.nativeElement.textContent;
  const card = (): DebugElement | null =>
    fixture.debugElement.query(By.directive(CardPaymentComponent));

  function answer(): void {
    http
      .expectOne((request) => request.method === 'GET' && request.url.endsWith('/my/payments/o-1'))
      .flush({
        id: 'p-1',
        orderId: 'o-1',
        amount: 10,
        status: 'AwaitingPayment',
        refundStatus: null,
        stripePublishableKey: 'pk_test',
      });
    TestBed.tick();
  }

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: StripeService, useValue: { load: () => new Promise(() => undefined) } },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(OrderPaymentComponent);
    changes = 0;
    fixture.componentInstance.changed.subscribe(() => changes++);
    fixture.componentRef.setInput('order', ORDER);
    TestBed.tick();
    answer();
  });

  it('shows the card form instead of the buttons of the fake gateway', () => {
    expect(card()).not.toBeNull();
    expect(text()).not.toContain('Decline');
  });

  it('waits for the webhook after the card was confirmed and does not offer to pay again', () => {
    card()!.componentInstance.confirmed.emit();
    TestBed.tick();

    expect(text()).toContain('Confirming your payment…');
    expect(card()).toBeNull();
    expect(changes).toBe(1);
  });

  it('shows why the payment was refused and reads it again', () => {
    card()!.componentInstance.refused.emit('This order is canceled.');
    TestBed.tick();
    answer();

    expect(text()).toContain('This order is canceled.');
    expect(changes).toBe(1);
  });
});
