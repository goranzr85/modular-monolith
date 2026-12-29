import { provideHttpClient } from '@angular/common/http';
import {
  HttpTestingController,
  TestRequest,
  provideHttpClientTesting,
} from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { CartService } from '../../../core/cart/cart.service';
import { PendingOrderService } from '../../../core/cart/pending-order.service';
import { OrderDetails } from '../../orders/data/orders.models';
import { OrderPageComponent } from './order-page.component';

const NOW = new Date('2026-12-24T10:00:00Z');

describe('OrderPageComponent', () => {
  let http: HttpTestingController;
  let fixture: ComponentFixture<OrderPageComponent>;
  let cart: CartService;
  let id: string;

  const order = (changes: Partial<OrderDetails>): OrderDetails => ({
    id,
    number: id.slice(0, 8),
    customerId: 'customer',
    state: 'Placed',
    cancellationReason: null,
    missingSkus: [],
    items: [{ sku: 'A', name: 'Product A', price: 5, quantity: 2 }],
    recipient: 'Ana Doe',
    shippingAddress: { street: '1 First St', city: 'Springfield', state: 'IL', zip: '62704' },
    total: 10,
    placedAt: NOW.toISOString(),
    paymentDeadline: null,
    stockReservedAt: null,
    paidAt: null,
    shippedAt: null,
    canceledAt: null,
    ...changes,
  });
  const reserved = (): OrderDetails =>
    order({
      state: 'AwaitingPayment',
      stockReservedAt: NOW.toISOString(),
      paymentDeadline: '2026-12-24T10:30:00Z',
    });

  const isRead = (request: { method: string; url: string }) =>
    request.method === 'GET' && request.url.endsWith(`/my/orders/${id}`);
  const text = (): string => fixture.nativeElement.textContent;

  function answer(details: OrderDetails): void {
    http.expectOne(isRead).flush(details);
    TestBed.tick();
  }

  function pass(seconds: number): void {
    vi.advanceTimersByTime(seconds * 1000);
    TestBed.tick();
  }

  function click(label: string): void {
    const buttons: HTMLButtonElement[] = [...fixture.nativeElement.querySelectorAll('button')];
    buttons.find((button) => button.textContent!.trim() === label)!.click();
    TestBed.tick();
  }

  function cancelRequest(): TestRequest {
    return http.expectOne(
      (request) => request.method === 'POST' && request.url.endsWith(`/my/orders/${id}/cancel`),
    );
  }

  beforeEach(() => {
    vi.useFakeTimers({ now: NOW, toFake: ['setInterval', 'clearInterval', 'Date'] });
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    cart = TestBed.inject(CartService);
    cart.add('A', 5);
    cart.setQuantity('A', 2);
    id = TestBed.inject(PendingOrderService).idToPlace();
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(OrderPageComponent);
    fixture.componentRef.setInput('id', id);
    TestBed.tick();
    fixture.detectChanges();
  });

  afterEach(() => {
    vi.restoreAllMocks();
    fixture.destroy();
    vi.useRealTimers();
  });

  it('waits for the reservation, then empties the cart and shows the time left', () => {
    answer(order({}));
    expect(text()).toContain('Reserving your items…');
    expect(cart.count()).toBe(2);

    pass(2);
    answer(reserved());

    expect(cart.count()).toBe(0);
    expect(fixture.nativeElement.querySelector('[data-testid=time-left]').textContent).toBe(
      '29:58',
    );
  });

  it('says that the reservation takes longer after 15 seconds', () => {
    answer(order({}));
    for (let i = 0; i < 8; i++) {
      pass(2);
      answer(order({}));
    }

    expect(text()).toContain('taking longer than usual');
  });

  it('asks every 10 seconds after half a minute', () => {
    answer(reserved());
    for (let i = 0; i < 14; i++) {
      pass(2);
      answer(reserved());
    }
    pass(2);
    http.expectNone(isRead);

    pass(8);
    answer(reserved());
    pass(9);
    http.expectNone(isRead);
    pass(1);
    answer(reserved());
  });

  it('does not ask in a hidden tab, and asks again once it is shown', () => {
    answer(order({}));
    const hidden = vi.spyOn(document, 'hidden', 'get').mockReturnValue(true);
    pass(20);
    http.expectNone(isRead);

    hidden.mockReturnValue(false);
    pass(1);
    answer(order({}));
  });

  it('shows why an order was canceled, keeps the cart and stops asking', () => {
    answer(
      order({
        state: 'Canceled',
        cancellationReason: 'OutOfStock',
        missingSkus: ['A'],
        canceledAt: NOW.toISOString(),
      }),
    );

    expect(text()).toContain('Some items were not available');
    expect(text()).toContain('Not enough in stock');
    expect(cart.count()).toBe(2);
    pass(60);
    http.expectNone(isRead);
  });

  it('leaves it to the server to end an order whose time is up', () => {
    answer({ ...reserved(), paymentDeadline: NOW.toISOString() });

    expect(text()).toContain('The time to pay is up.');
    expect(text()).not.toContain('Time left to pay');
    pass(2);
    answer(
      order({
        state: 'Canceled',
        cancellationReason: 'PaymentExpired',
        stockReservedAt: NOW.toISOString(),
      }),
    );
    expect(text()).toContain('The order was not paid in time.');
  });

  it('cancels after a confirmation', () => {
    answer(reserved());
    click('Cancel order');
    http.expectNone((request) => request.method === 'POST');

    click('Yes, cancel it');
    cancelRequest().flush(null, { status: 204, statusText: 'No Content' });
    answer(
      order({
        state: 'Canceled',
        cancellationReason: 'CanceledByCustomer',
        stockReservedAt: NOW.toISOString(),
      }),
    );

    expect(text()).toContain('You canceled this order.');
  });

  it('loads the order again when it can no longer be canceled', () => {
    answer(reserved());
    click('Cancel order');
    click('Yes, cancel it');
    cancelRequest().flush({ detail: 'It is shipped.' }, { status: 409, statusText: 'Conflict' });
    answer(order({ state: 'Shipped', stockReservedAt: NOW.toISOString() }));

    expect(text()).toContain('It is shipped.');
    expect(text()).toContain('Your order is on its way.');
    expect(text()).not.toContain('Cancel order');
  });

  it('puts the items of a canceled order back without doubling them', () => {
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    answer(order({ state: 'Canceled', cancellationReason: 'OutOfStock' }));

    click('Order again');

    expect(cart.items()).toEqual([{ sku: 'A', quantity: 2, price: 5 }]);
    expect(navigate).toHaveBeenCalledWith(['/cart']);
  });

  it('stops asking for an order that does not exist', () => {
    http
      .expectOne(isRead)
      .flush({ detail: 'It was not found.' }, { status: 404, statusText: 'Not Found' });
    TestBed.tick();

    expect(text()).toContain('It was not found.');
    pass(30);
    http.expectNone(isRead);
  });
});
