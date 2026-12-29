import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { CartService, MAX_QUANTITY } from '../../../core/cart/cart.service';

@Component({
  selector: 'app-cart-quantity',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <span
      class="inline-flex items-center rounded-md border border-border-strong text-sm text-text"
      role="group"
      [attr.aria-label]="'Quantity of ' + name()"
    >
      <button
        type="button"
        class="px-3 py-1.5 hover:bg-bg"
        aria-label="One less"
        (click)="cart.setQuantity(sku(), cart.quantity(sku()) - 1)"
      >
        −
      </button>
      <span class="w-7 text-center tabular-nums" aria-live="polite">{{
        cart.quantity(sku())
      }}</span>
      <button
        type="button"
        class="px-3 py-1.5 hover:bg-bg disabled:opacity-40"
        aria-label="One more"
        [disabled]="cart.quantity(sku()) >= maxQuantity"
        (click)="cart.setQuantity(sku(), cart.quantity(sku()) + 1)"
      >
        +
      </button>
    </span>
  `,
})
export class CartQuantityComponent {
  readonly sku = input.required<string>();
  readonly name = input.required<string>();

  protected readonly cart = inject(CartService);
  protected readonly maxQuantity = MAX_QUANTITY;
}
