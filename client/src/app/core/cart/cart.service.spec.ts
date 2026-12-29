import { TestBed } from '@angular/core/testing';
import { CartService, MAX_ITEMS } from './cart.service';

/** A new service instance over the same storage, as after a reload or in another tab. */
function openCart(): CartService {
  TestBed.resetTestingModule();
  return TestBed.inject(CartService);
}

function fromOtherTab(value: string | null): void {
  if (value === null) {
    localStorage.removeItem('cart');
  } else {
    localStorage.setItem('cart', value);
  }
  window.dispatchEvent(new StorageEvent('storage', { key: 'cart', newValue: value }));
}

describe('CartService', () => {
  beforeEach(() => localStorage.clear());

  it('adds the same product up instead of listing it twice', () => {
    const cart = openCart();
    cart.add('A', 5);
    cart.add('B', 2);
    cart.add('A', 6);

    expect(cart.items()).toEqual([
      { sku: 'A', quantity: 2, price: 6 },
      { sku: 'B', quantity: 1, price: 2 },
    ]);
    expect(cart.count()).toBe(3);
  });

  it('survives a reload', () => {
    openCart().add('A', 5);

    expect(openCart().items()).toEqual([{ sku: 'A', quantity: 1, price: 5 }]);
  });

  it('holds at most 99 of a product and 50 products', () => {
    const cart = openCart();
    cart.add('A', 5);
    cart.setQuantity('A', 500);
    cart.add('A', 5);
    expect(cart.quantity('A')).toBe(99);

    for (let i = 0; i < MAX_ITEMS + 5; i++) {
      cart.add(`P-${i}`, 1);
    }
    expect(cart.items().length).toBe(MAX_ITEMS);
    expect(cart.isFull()).toBe(true);
  });

  it('removes an item when its quantity drops to zero', () => {
    const cart = openCart();
    cart.add('A', 5);
    cart.setQuantity('A', 0);

    expect(cart.items()).toEqual([]);
  });

  it('follows changes made in another tab, and an emptied cart too', () => {
    const cart = openCart();
    cart.add('A', 5);

    fromOtherTab('[{"sku":"B","quantity":4,"price":1}]');
    expect(cart.items()).toEqual([{ sku: 'B', quantity: 4, price: 1 }]);

    fromOtherTab(null);
    expect(cart.count()).toBe(0);
  });

  it('keeps an item another tab added when its event has not arrived yet', () => {
    const cart = openCart();
    cart.add('A', 5);
    localStorage.setItem(
      'cart',
      '[{"sku":"A","quantity":1,"price":5},{"sku":"B","quantity":1,"price":2}]',
    );

    cart.add('A', 5);

    expect(cart.items().map((item) => [item.sku, item.quantity])).toEqual([
      ['A', 2],
      ['B', 1],
    ]);
  });

  it('puts ordered items back up to their quantities, and says when they do not fit', () => {
    const cart = openCart();
    cart.add('A', 6);
    expect(
      cart.putBack([
        { sku: 'A', quantity: 3, price: 5 },
        { sku: 'B', quantity: 2, price: 1 },
      ]),
    ).toBe(true);
    expect(cart.items()).toEqual([
      { sku: 'A', quantity: 3, price: 6 },
      { sku: 'B', quantity: 2, price: 1 },
    ]);

    for (let i = 0; i < MAX_ITEMS; i++) {
      cart.add(`P-${i}`, 1);
    }
    expect(cart.putBack([{ sku: 'C', quantity: 1, price: 1 }])).toBe(false);
    expect(cart.items().length).toBe(MAX_ITEMS);
  });

  it('remembers the prices last seen without touching quantities', () => {
    const cart = openCart();
    cart.add('A', 5);
    cart.setQuantity('A', 3);
    cart.markPricesSeen(new Map([['A', 7]]));

    expect(openCart().items()).toEqual([{ sku: 'A', quantity: 3, price: 7 }]);
  });

  it.each([
    'not json',
    '{"sku":"A"}',
    '[null, {"sku":"A","quantity":0,"price":1}, {"sku":"B","quantity":1.5,"price":1}]',
  ])('ignores storage that holds no valid items: %s', (stored) => {
    localStorage.setItem('cart', stored);

    expect(openCart().items()).toEqual([]);
  });
});
