import { Injectable, inject } from '@angular/core';
import { CartService, OrderedQuantity } from './cart.service';

const STORAGE_KEY = 'pending-order';

export interface OrderOutcome {
  id: string;
  state: string;
  stockReservedAt: string | null;
  items: readonly OrderedQuantity[];
}

@Injectable({ providedIn: 'root' })
export class PendingOrderService {
  private readonly cart = inject(CartService);

  get id(): string | null {
    return localStorage.getItem(STORAGE_KEY);
  }

  idToPlace(): string {
    const id = this.id ?? crypto.randomUUID();
    localStorage.setItem(STORAGE_KEY, id);

    return id;
  }

  settle(order: OrderOutcome): void {
    if (order.id !== this.id || order.state === 'Placed') {
      return;
    }

    this.clear();

    if (order.stockReservedAt !== null) {
      this.cart.take(order.items);
    }
  }

  clear(): void {
    localStorage.removeItem(STORAGE_KEY);
  }
}
