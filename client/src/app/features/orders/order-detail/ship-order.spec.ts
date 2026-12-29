import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AuthService } from '../../../core/auth/auth.service';
import { OrderDetails } from '../data/orders.models';
import { OrderDetailComponent } from './order-detail.component';

const PAID: OrderDetails = {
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

describe('OrderDetailComponent shipping', () => {
  let http: HttpTestingController;
  let fixture: ComponentFixture<OrderDetailComponent>;
  let permissions: string[];
  const text = (): string => fixture.nativeElement.textContent;
  const shipButton = (): HTMLButtonElement | undefined =>
    [...fixture.nativeElement.querySelectorAll('button')].find(
      (button) => button.textContent.trim() === 'Confirm shipment',
    );
  const shipment = () =>
    http.expectOne(
      (request) => request.method === 'POST' && request.url.endsWith('/api/orders/o-1/ship'),
    );

  async function answer(order: OrderDetails): Promise<void> {
    http
      .expectOne((request) => request.method === 'GET' && request.url.endsWith('/api/orders/o-1'))
      .flush(order);
    await fixture.whenStable();
  }

  beforeEach(() => {
    permissions = ['order:view', 'order:ship', 'order:cancel'];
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

  it('ships a paid order with one click', async () => {
    await answer(PAID);
    shipButton()!.click();
    shipment().flush(null);
    await answer({ ...PAID, state: 'Shipped', shippedAt: '2026-12-24T11:00:00Z' });

    expect(fixture.nativeElement.querySelector('[data-testid=state]').textContent).toContain(
      'Shipped',
    );
    expect(shipButton()).toBeUndefined();
    expect(text()).not.toContain('Cancel and refund');
  });

  it('shows the current state when somebody canceled first', async () => {
    await answer(PAID);
    shipButton()!.click();
    shipment().flush({ detail: 'It is canceled.' }, { status: 409, statusText: 'Conflict' });
    await answer({ ...PAID, state: 'Canceled', cancellationReason: 'CanceledByCustomer' });

    expect(text()).toContain('It is canceled.');
    expect(text()).toContain('Canceled by the customer');
    expect(shipButton()).toBeUndefined();
  });

  it('offers no shipment for an unpaid order', async () => {
    await answer({ ...PAID, state: 'AwaitingPayment', paidAt: null });

    expect(shipButton()).toBeUndefined();
  });

  it('offers no shipment without the permission', async () => {
    permissions = ['order:view', 'order:cancel'];
    await answer(PAID);

    expect(shipButton()).toBeUndefined();
  });
});
