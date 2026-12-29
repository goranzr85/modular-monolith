import { Injectable, computed, signal } from '@angular/core';

export const MAX_QUANTITY = 99;
export const MAX_ITEMS = 50;
const STORAGE_KEY = 'cart';

/** `price` is the one the shopper last saw, so a later change can be pointed out. */
export interface CartItem {
  sku: string;
  quantity: number;
  price: number;
}

export type OrderedQuantity = Pick<CartItem, 'sku' | 'quantity'>;

/**
 * The cart belongs to the browser, not to an account: it lives in
 * localStorage, sign-in does not touch it, and only signing out empties it
 * (AuthService.logout). Open tabs follow each other through `storage` events.
 */
@Injectable({ providedIn: 'root' })
export class CartService {
  private readonly _items = signal<readonly CartItem[]>(read());

  readonly items = this._items.asReadonly();
  readonly count = computed(() => this._items().reduce((sum, item) => sum + item.quantity, 0));
  readonly isFull = computed(() => this._items().length >= MAX_ITEMS);

  constructor() {
    window.addEventListener('storage', (event) => {
      // A null key means that the whole storage was cleared.
      if (event.key === STORAGE_KEY || event.key === null) {
        this._items.set(read());
      }
    });
  }

  quantity(sku: string): number {
    return this._items().find((item) => item.sku === sku)?.quantity ?? 0;
  }

  add(sku: string, price: number): void {
    this.change((items) => {
      const existing = items.find((item) => item.sku === sku);

      if (existing) {
        return items.map((item) =>
          item === existing ? { sku, price, quantity: clamp(item.quantity + 1) } : item,
        );
      }

      return items.length < MAX_ITEMS ? [...items, { sku, price, quantity: 1 }] : items;
    });
  }

  /** Zero or less removes the item. */
  setQuantity(sku: string, quantity: number): void {
    this.change((items) =>
      quantity < 1
        ? items.filter((item) => item.sku !== sku)
        : items.map((item) => (item.sku === sku ? { ...item, quantity: clamp(quantity) } : item)),
    );
  }

  remove(sku: string): void {
    this.setQuantity(sku, 0);
  }

  markPricesSeen(prices: ReadonlyMap<string, number>): void {
    if (this._items().some((item) => prices.has(item.sku) && prices.get(item.sku) !== item.price)) {
      this.change((items) =>
        items.map((item) => ({ ...item, price: prices.get(item.sku) ?? item.price })),
      );
    }
  }

  take(ordered: readonly OrderedQuantity[]): void {
    const quantities = new Map(ordered.map((item) => [item.sku, item.quantity]));

    this.change((items) =>
      items
        .map((item) => ({ ...item, quantity: item.quantity - (quantities.get(item.sku) ?? 0) }))
        .filter((item) => item.quantity > 0),
    );
  }

  putBack(ordered: readonly CartItem[]): boolean {
    const quantities = new Map(ordered.map((item) => [item.sku, item.quantity]));

    this.change((items) => {
      const present = new Set(items.map((item) => item.sku));

      return [
        ...items.map((item) => ({
          ...item,
          quantity: Math.max(item.quantity, quantities.get(item.sku) ?? 0),
        })),
        ...ordered
          .filter((item) => !present.has(item.sku))
          .map(({ sku, quantity, price }) => ({ sku, quantity, price })),
      ].slice(0, MAX_ITEMS);
    });

    return ordered.every((item) => this.quantity(item.sku) > 0);
  }

  clear(): void {
    this.change(() => []);
  }

  private change(update: (items: readonly CartItem[]) => readonly CartItem[]): void {
    // Starts from the storage, because another tab may have written it a moment ago.
    const items = update(read());

    this._items.set(items);
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify(items));
    } catch (error) {
      console.error('The cart could not be saved', error);
    }
  }
}

function clamp(quantity: number): number {
  return Math.min(Math.floor(quantity), MAX_QUANTITY);
}

/** Whatever is not a valid item is dropped, because anyone can edit the storage. */
function read(): readonly CartItem[] {
  try {
    const stored: unknown = JSON.parse(localStorage.getItem(STORAGE_KEY) ?? '[]');

    return Array.isArray(stored) ? stored.filter(isCartItem).slice(0, MAX_ITEMS) : [];
  } catch {
    return [];
  }
}

function isCartItem(value: unknown): value is CartItem {
  const item = value as CartItem | null;

  return (
    typeof item?.sku === 'string' &&
    typeof item.price === 'number' &&
    Number.isInteger(item.quantity) &&
    item.quantity >= 1 &&
    item.quantity <= MAX_QUANTITY
  );
}
