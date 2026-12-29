import { provideHttpClient } from '@angular/common/http';
import {
  HttpTestingController,
  TestRequest,
  provideHttpClientTesting,
} from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { OrderDetails } from '../../orders/data/orders.models';
import { PaymentDetails } from '../../payments/data/payments.models';
import { OrderPaymentComponent } from './order-payment.component';

const NOW = new Date('2026-12-24T10:00:00Z');

const ORDER: OrderDetails = {
  id: 'o-1',
  number: 'o-1',
  customerId: 'customer',
  state: 'AwaitingPayment',
  cancellationReason: null,
  missingSkus: [],
  items: [{ sku: 'A', name: 'Product A', price: 5, quantity: 2 }],
  recipient: 'Ana Doe',
  shippingAddress: { street: '1 First St', city: 'Springfield', state: 'IL', zip: '62704' },
  total: 10,
  placedAt: NOW.toISOString(),
  paymentDeadline: '2026-12-24T10:30:00Z',
  stockReservedAt: NOW.toISOString(),
  paidAt: null,
  shippedAt: null,
  canceledAt: null,
};

const PAYMENT: PaymentDetails = {
  id: 'p-1',
  orderId: 'o-1',
  amount: 10,
  status: 'AwaitingPayment',
  paidAt: null,
  refundStatus: null,
  refundCompletedAt: null,
  refundFailedAt: null,
};

describe('OrderPaymentComponent', () => {
  let http: HttpTestingController;
  let fixture: ComponentFixture<OrderPaymentComponent>;
  let changes: number;

  const text = (): string => fixture.nativeElement.textContent;
  const buttons = (): HTMLButtonElement[] => [...fixture.nativeElement.querySelectorAll('button')];
  const isRead = (request: { method: string; url: string }) =>
    request.method === 'GET' && request.url.endsWith('/my/payments/o-1');

  function open(order: OrderDetails): void {
    fixture.componentRef.setInput('order', order);
    TestBed.tick();
  }

  function answer(payment: PaymentDetails): void {
    http.expectOne(isRead).flush(payment);
    TestBed.tick();
  }

  function answerMissing(): void {
    http
      .expectOne(isRead)
      .flush({ detail: 'It was not found.' }, { status: 404, statusText: 'Not Found' });
    TestBed.tick();
  }

  function pass(seconds: number): void {
    vi.advanceTimersByTime(seconds * 1000);
    TestBed.tick();
  }

  function click(label: string): void {
    buttons()
      .find((button) => button.textContent!.trim() === label)!
      .click();
    TestBed.tick();
  }

  function post(path: string): TestRequest {
    return http.expectOne(
      (request) => request.method === 'POST' && request.url.endsWith(`/my/payments/o-1/${path}`),
    );
  }

  function report(succeeded: boolean): void {
    post('client-secret').flush({ clientSecret: 'secret' });
    const result = post('fake-result');
    expect(result.request.body).toEqual({ succeeded });
    result.flush(null, { status: 204, statusText: 'No Content' });
    TestBed.tick();
  }

  beforeEach(() => {
    vi.useFakeTimers({ now: NOW, toFake: ['setInterval', 'clearInterval', 'Date'] });
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(OrderPaymentComponent);
    changes = 0;
    fixture.componentInstance.changed.subscribe(() => changes++);
  });

  afterEach(() => {
    fixture.destroy();
    vi.useRealTimers();
  });

  it('waits until the payment is prepared, then offers to pay', () => {
    open(ORDER);
    answerMissing();
    expect(text()).toContain('Preparing the payment…');
    expect(buttons()).toHaveLength(0);

    pass(2);
    answer(PAYMENT);

    expect(text()).not.toContain('Preparing');
    expect(buttons().map((button) => button.textContent!.trim())).toEqual(['Pay', 'Decline']);
    pass(30);
    http.expectNone(isRead);
  });

  it('confirms a payment without offering to pay again', () => {
    open(ORDER);
    answer(PAYMENT);
    click('Pay');
    report(true);

    expect(text()).toContain('Confirming your payment…');
    expect(buttons()).toHaveLength(0);
    expect(changes).toBe(1);
  });

  it('does not offer to pay again after a reload while the payment is being confirmed', () => {
    open(ORDER);
    answer({ ...PAYMENT, status: 'Paid', paidAt: NOW.toISOString() });

    expect(text()).toContain('Confirming your payment…');
    expect(buttons()).toHaveLength(0);
  });

  it('lets the customer try again after a declined card', () => {
    open(ORDER);
    answer(PAYMENT);
    click('Decline');
    report(false);
    answer(PAYMENT);
    expect(text()).toContain('Your card was declined.');

    click('Pay');
    expect(text()).not.toContain('Your card was declined.');
    report(true);

    expect(text()).toContain('Confirming your payment…');
  });

  it('shows why a payment was refused and asks for the order again', () => {
    open(ORDER);
    answer(PAYMENT);
    click('Pay');
    post('client-secret').flush(
      { detail: 'This order is canceled.' },
      { status: 409, statusText: 'Conflict' },
    );
    TestBed.tick();
    answer({ ...PAYMENT, status: 'Canceled' });

    expect(text()).toContain('This order is canceled.');
    expect(buttons()).toHaveLength(0);
    expect(changes).toBe(1);
  });

  it('does not offer to pay once the time is up', () => {
    fixture.componentRef.setInput('isTimeUp', true);
    open(ORDER);
    answer(PAYMENT);

    expect(buttons()).toHaveLength(0);
  });

  it('follows the refund of a canceled order until it is completed', () => {
    open({ ...ORDER, state: 'Canceled' });
    answer({ ...PAYMENT, status: 'Paid' });
    expect(text()).toContain('Your refund is being prepared.');

    pass(2);
    answer({ ...PAYMENT, status: 'Paid', refundStatus: 'Pending' });
    expect(text()).toContain('Your refund is on its way.');

    pass(2);
    answer({ ...PAYMENT, status: 'Paid', refundStatus: 'Completed' });
    expect(text()).toContain('The full amount was refunded.');
    pass(30);
    http.expectNone(isRead);
  });

  it('says nothing about money for an order that was never paid', () => {
    open({ ...ORDER, state: 'Canceled' });
    answer({ ...PAYMENT, status: 'Canceled' });

    expect(text().trim()).toBe('');
    pass(30);
    http.expectNone(isRead);
  });
});
