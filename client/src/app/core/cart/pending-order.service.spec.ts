import { TestBed } from '@angular/core/testing';
import { CartService } from './cart.service';
import { PendingOrderService } from './pending-order.service';

describe('PendingOrderService', () => {
  let cart: CartService;
  let pending: PendingOrderService;

  const outcome = (id: string, state: string, stockReservedAt: string | null) => ({
    id,
    state,
    stockReservedAt,
    items: [{ sku: 'A', quantity: 2 }],
  });

  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({});
    cart = TestBed.inject(CartService);
    pending = TestBed.inject(PendingOrderService);
    cart.add('A', 5);
    cart.setQuantity('A', 3);
    cart.add('B', 2);
  });

  it('keeps one id until the outcome is known, also after a reload', () => {
    const id = pending.idToPlace();
    TestBed.resetTestingModule();
    pending = TestBed.inject(PendingOrderService);
    expect(pending.idToPlace()).toBe(id);

    pending.settle(outcome(id, 'Placed', null));
    expect(pending.idToPlace()).toBe(id);

    pending.settle(outcome(id, 'Canceled', null));
    expect(pending.idToPlace()).not.toBe(id);
  });

  it('takes the ordered quantities out of the cart once', () => {
    const order = outcome(pending.idToPlace(), 'AwaitingPayment', '2026-12-24T10:00:00Z');

    pending.settle(order);
    pending.settle(order);

    expect(cart.items()).toEqual([
      { sku: 'A', quantity: 1, price: 5 },
      { sku: 'B', quantity: 1, price: 2 },
    ]);
  });

  it('leaves the cart alone when nothing was reserved', () => {
    pending.settle(outcome(pending.idToPlace(), 'Canceled', null));

    expect(cart.count()).toBe(4);
    expect(pending.id).toBeNull();
  });

  it('leaves the cart alone for an order placed earlier', () => {
    const id = pending.idToPlace();
    pending.settle(outcome('another', 'AwaitingPayment', '2026-12-24T10:00:00Z'));

    expect(cart.count()).toBe(4);
    expect(pending.id).toBe(id);
  });
});
