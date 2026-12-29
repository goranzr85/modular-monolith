import { provideHttpClient } from '@angular/common/http';
import {
  HttpTestingController,
  TestRequest,
  provideHttpClientTesting,
} from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { AuthService } from '../../../core/auth/auth.service';
import { CartService } from '../../../core/cart/cart.service';
import { PendingOrderService } from '../../../core/cart/pending-order.service';
import { CheckoutPageComponent } from './checkout-page.component';

const PROFILE = {
  firstName: 'Ana',
  middleName: null,
  lastName: 'Doe',
  email: 'ana@example.test',
  phone: null,
  shippingAddress: { street: '1 First St', city: 'Springfield', state: 'IL', zip: '62704' },
};

describe('Placing an order', () => {
  let http: HttpTestingController;
  let fixture: ComponentFixture<CheckoutPageComponent>;
  let navigate: ReturnType<typeof vi.spyOn>;

  const text = (): string => fixture.nativeElement.textContent;
  const button = (label: string): HTMLButtonElement => {
    const buttons: HTMLButtonElement[] = [...fixture.nativeElement.querySelectorAll('button')];

    return buttons.find((candidate) => candidate.textContent!.trim() === label)!;
  };

  async function open(profile: typeof PROFILE | null = PROFILE): Promise<void> {
    fixture = TestBed.createComponent(CheckoutPageComponent);
    await fixture.whenStable();
    http
      .expectOne((request) => request.url.endsWith('/my/profile'))
      .flush(profile ?? {}, profile ? {} : { status: 404, statusText: 'Not Found' });
    http
      .match((request) => request.url.endsWith('/availability'))
      .forEach((request) => request.flush([]));
    for (const [sku, price] of [
      ['A', 5],
      ['B', 2],
    ]) {
      http
        .expectOne((request) => request.url.endsWith(`/products/${sku}`))
        .flush({ sku, name: `Product ${sku}`, price, imageUrl: null, description: '', version: 1 });
    }
    await fixture.whenStable();
  }

  async function place(): Promise<TestRequest> {
    button('Place order').click();
    http
      .expectOne((request) => request.method === 'PUT' && request.url.endsWith('/my/profile'))
      .flush(null);
    await fixture.whenStable();

    return http.expectOne(
      (request) => request.method === 'POST' && request.url.endsWith('/my/orders'),
    );
  }

  async function refuse(request: TestRequest, problem: object): Promise<void> {
    request.flush(problem, { status: 409, statusText: 'Conflict' });
    await fixture.whenStable();
  }

  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        {
          provide: AuthService,
          useValue: {
            firstName: signal('Nora'),
            lastName: signal('New'),
            email: signal('nora@example.test'),
          },
        },
      ],
    });
    const cart = TestBed.inject(CartService);
    cart.add('A', 5);
    cart.setQuantity('A', 3);
    cart.add('B', 2);
    http = TestBed.inject(HttpTestingController);
    navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
  });

  it('saves the profile, sends the shown prices and opens the order', async () => {
    await open();

    const request = await place();
    request.flush({ id: request.request.body.orderId });

    expect(request.request.body).toEqual({
      orderId: TestBed.inject(PendingOrderService).id,
      items: [
        { sku: 'A', quantity: 3, price: 5 },
        { sku: 'B', quantity: 1, price: 2 },
      ],
      recipient: 'Ana Doe',
      shippingAddress: PROFILE.shippingAddress,
    });
    expect(navigate).toHaveBeenCalledWith(['/orders', request.request.body.orderId]);
    expect(TestBed.inject(CartService).count()).toBe(4);
  });

  it('sends nothing without an address', async () => {
    await open(null);

    button('Place order').click();
    await fixture.whenStable();

    http.expectNone((request) => request.method !== 'GET');
    expect(text()).toContain('Check your name and address first.');
  });

  it('shows the prices of the answer and sends them with the same id after a new confirmation', async () => {
    await open();
    const first = await place();
    await refuse(first, {
      detail: 'Some prices have changed.',
      prices: [
        { sku: 'A', price: 6 },
        { sku: 'B', price: 2 },
      ],
    });

    expect(text()).toContain('Some prices have changed.');
    expect(text()).toContain('$6.00 each, was $5.00');
    expect(text()).toContain('$20.00');

    const second = await place();
    expect(second.request.body.orderId).toBe(first.request.body.orderId);
    expect(second.request.body.items[0]).toEqual({ sku: 'A', quantity: 3, price: 6 });
  });

  it('points out a product that cannot be ordered and removes it', async () => {
    await open();
    await refuse(await place(), {
      detail: 'These products cannot be ordered: B.',
      unknownSkus: ['B'],
    });
    expect(text()).toContain('cannot be ordered');

    fixture.nativeElement.querySelector('[aria-label="Remove Product B"]').click();

    expect(
      TestBed.inject(CartService)
        .items()
        .map((item) => item.sku),
    ).toEqual(['A']);
  });

  it('takes a new id when the old one cannot be used', async () => {
    await open();
    const first = await place();
    await refuse(first, { detail: 'This order id cannot be used.' });

    const second = await place();
    expect(second.request.body.orderId).not.toBe(first.request.body.orderId);
  });

  it('keeps the id when the answer is lost', async () => {
    await open();
    const first = await place();
    first.error(new ProgressEvent('error'));
    await fixture.whenStable();

    const second = await place();
    expect(second.request.body.orderId).toBe(first.request.body.orderId);
  });

  it('returns to an order that still waits for its stock', async () => {
    const id = TestBed.inject(PendingOrderService).idToPlace();
    await open();

    http
      .expectOne((request) => request.url.endsWith(`/my/orders/${id}`))
      .flush({ id, state: 'Placed', stockReservedAt: null, items: [] });

    expect(navigate).toHaveBeenCalledWith(['/orders', id], { replaceUrl: true });
  });
});
