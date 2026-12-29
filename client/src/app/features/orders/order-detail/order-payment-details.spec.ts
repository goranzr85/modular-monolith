import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AuthService } from '../../../core/auth/auth.service';
import { PaymentDetails } from '../../payments/data/payments.models';
import { OrderDetails } from '../data/orders.models';
import { OrderDetailComponent } from './order-detail.component';

const ORDER: OrderDetails = {
  id: 'o-1',
  number: 'o-1',
  customerId: 'c-1',
  state: 'Paid',
  cancellationReason: null,
  missingSkus: [],
  items: [{ sku: 'A', name: 'Product A', price: 5, quantity: 2 }],
  recipient: 'Ana Doe',
  shippingAddress: { street: '1 First St', city: 'Springfield', state: 'IL', zip: '62704' },
  total: 10,
  placedAt: '2026-12-24T10:00:00Z',
  paymentDeadline: '2026-12-24T10:30:00Z',
  stockReservedAt: '2026-12-24T10:00:01Z',
  paidAt: '2026-12-24T10:05:00Z',
  shippedAt: null,
  canceledAt: null,
};

const PAYMENT: PaymentDetails = {
  id: 'p-1',
  orderId: 'o-1',
  amount: 10,
  status: 'Paid',
  paidAt: '2026-12-24T10:05:00Z',
  refundStatus: null,
  refundCompletedAt: null,
  refundFailedAt: null,
};

describe('OrderDetailComponent with payments', () => {
  let http: HttpTestingController;
  let fixture: ComponentFixture<OrderDetailComponent>;
  const text = (): string => fixture.nativeElement.textContent;

  async function answerOrder(order: OrderDetails): Promise<void> {
    http
      .expectOne((request) => request.method === 'GET' && request.url.endsWith('/api/orders/o-1'))
      .flush(order);
    await fixture.whenStable();
  }

  const payment = () =>
    http.expectOne(
      (request) => request.method === 'GET' && request.url.endsWith('/api/payments/o-1'),
    );

  async function click(label: string): Promise<void> {
    const buttons: HTMLButtonElement[] = [...fixture.nativeElement.querySelectorAll('button')];
    buttons.find((button) => button.textContent!.trim() === label)!.click();
    await fixture.whenStable();
  }

  beforeEach(() => {
    const permissions = ['order:view', 'order:cancel', 'payment:view'];
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        {
          provide: AuthService,
          useValue: { hasPermission: (permission: string) => permissions.includes(permission) },
        },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(OrderDetailComponent);
    fixture.componentRef.setInput('id', 'o-1');
    fixture.detectChanges();
  });

  afterEach(() => fixture.destroy());

  it('cancels and refunds a paid order', async () => {
    await answerOrder(ORDER);
    payment().flush(PAYMENT);
    await click('Cancel and refund');
    await click('Yes, cancel and refund');
    http
      .expectOne(
        (request) => request.method === 'POST' && request.url.endsWith('/api/orders/o-1/cancel'),
      )
      .flush(null);
    await answerOrder({ ...ORDER, state: 'Canceled', cancellationReason: 'CanceledByOperator' });
    payment().flush({
      ...PAYMENT,
      refundStatus: 'Completed',
      refundCompletedAt: '2026-12-24T10:10:00Z',
    });
    await fixture.whenStable();

    expect(fixture.nativeElement.querySelector('[data-testid=refund]').textContent).toContain(
      'Completed',
    );
  });

  it('shows a refund that failed', async () => {
    await answerOrder({ ...ORDER, state: 'Canceled', cancellationReason: 'CanceledByCustomer' });
    payment().flush({ ...PAYMENT, refundStatus: 'Failed', refundFailedAt: '2026-12-24T10:10:00Z' });
    await fixture.whenStable();

    expect(fixture.nativeElement.querySelector('[data-testid=refund]').textContent).toContain(
      'Failed, settle it by hand',
    );
  });

  it('shows the order when its payment cannot be loaded', async () => {
    await answerOrder(ORDER);
    payment().flush({ detail: 'It was not found.' }, { status: 404, statusText: 'Not Found' });
    await fixture.whenStable();

    expect(text()).toContain('Product A');
    expect(text()).not.toContain('It was not found.');
  });
});
