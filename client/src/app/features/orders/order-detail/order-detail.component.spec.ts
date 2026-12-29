import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AuthService } from '../../../core/auth/auth.service';
import { OrderDetails } from '../data/orders.models';
import { OrderDetailComponent } from './order-detail.component';

const ORDER: OrderDetails = {
  id: 'o-1',
  number: 'o-1',
  customerId: 'c-1',
  state: 'AwaitingPayment',
  cancellationReason: null,
  missingSkus: [],
  items: [{ sku: 'A', name: 'Product A', price: 5, quantity: 2 }],
  recipient: 'Ana Doe',
  shippingAddress: { street: '1 First St', city: 'Springfield', state: 'IL', zip: '62704' },
  total: 10,
  placedAt: '2026-12-24T10:00:00Z',
  paymentDeadline: '2026-12-24T10:30:00Z',
  stockReservedAt: '2026-12-24T10:00:01Z',
  paidAt: null,
  shippedAt: null,
  canceledAt: null,
};

describe('OrderDetailComponent', () => {
  let http: HttpTestingController;
  let fixture: ComponentFixture<OrderDetailComponent>;
  const permissions = signal<string[]>([]);
  const text = (): string => fixture.nativeElement.textContent;

  async function answer(order: OrderDetails): Promise<void> {
    http
      .expectOne((request) => request.method === 'GET' && request.url.endsWith('/api/orders/o-1'))
      .flush(order);
    await fixture.whenStable();
  }

  async function click(label: string): Promise<void> {
    const buttons: HTMLButtonElement[] = [...fixture.nativeElement.querySelectorAll('button')];
    buttons.find((button) => button.textContent!.trim() === label)!.click();
    await fixture.whenStable();
  }

  beforeEach(async () => {
    permissions.set(['order:view', 'order:cancel', 'customer:view']);
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        {
          provide: AuthService,
          useValue: { hasPermission: (permission: string) => permissions().includes(permission) },
        },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(OrderDetailComponent);
    fixture.componentRef.setInput('id', 'o-1');
    fixture.detectChanges();
  });

  it('shows the order and links to the customer', async () => {
    await answer(ORDER);

    expect(text()).toContain('1 First St, Springfield, IL 62704');
    expect(text()).toContain('Product A');
    expect(text()).toContain('Stock reserved');
    expect(fixture.nativeElement.querySelector('a[href="/console/customers/c-1"]')).not.toBeNull();
  });

  it('cancels after a confirmation and shows the reason', async () => {
    await answer(ORDER);
    await click('Cancel order');
    await click('Yes, cancel it');
    http
      .expectOne(
        (request) => request.method === 'POST' && request.url.endsWith('/api/orders/o-1/cancel'),
      )
      .flush(null);
    await answer({
      ...ORDER,
      state: 'Canceled',
      cancellationReason: 'CanceledByOperator',
      canceledAt: '2026-12-24T10:05:00Z',
    });

    expect(text()).toContain('Canceled by an operator');
    expect(text()).not.toContain('Cancel order');
  });

  it('shows the current state after a conflict', async () => {
    await answer(ORDER);
    await click('Cancel order');
    await click('Yes, cancel it');
    http
      .expectOne((request) => request.method === 'POST')
      .flush({ detail: 'It is canceled.' }, { status: 409, statusText: 'Conflict' });
    await answer({ ...ORDER, state: 'Canceled', cancellationReason: 'PaymentExpired' });

    expect(text()).toContain('It is canceled.');
    expect(text()).toContain('Not paid in time');
  });

  it('offers no cancellation without the permission', async () => {
    permissions.set(['order:view']);
    await answer(ORDER);

    expect(text()).not.toContain('Cancel order');
  });
});
