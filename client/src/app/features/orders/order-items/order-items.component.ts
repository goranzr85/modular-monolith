import { CurrencyPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { OrderDetails } from '../data/orders.models';

@Component({
  selector: 'app-order-items',
  imports: [CurrencyPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="app-card overflow-x-auto">
      <table class="w-full text-left text-sm">
        <thead class="border-b border-border text-text-muted">
          <tr>
            <th class="px-4 py-3 font-medium">Product</th>
            <th class="px-4 py-3 text-right font-medium">Price</th>
            <th class="px-4 py-3 text-right font-medium">Quantity</th>
            <th class="px-4 py-3 text-right font-medium">Total</th>
          </tr>
        </thead>
        <tbody>
          @for (item of order().items; track item.sku) {
            <tr class="border-b border-border">
              <td class="px-4 py-3 text-text">
                {{ item.name }}
                <span class="block text-xs text-text-faint">{{ item.sku }}</span>
                @if (order().missingSkus.includes(item.sku)) {
                  <span class="block text-xs text-danger">Not enough in stock</span>
                }
              </td>
              <td class="px-4 py-3 text-right tabular-nums">{{ item.price | currency: 'USD' }}</td>
              <td class="px-4 py-3 text-right tabular-nums">{{ item.quantity }}</td>
              <td class="px-4 py-3 text-right tabular-nums">
                {{ item.price * item.quantity | currency: 'USD' }}
              </td>
            </tr>
          }
        </tbody>
        <tfoot>
          <tr class="font-medium text-text">
            <td colspan="3" class="px-4 py-3">Total</td>
            <td class="px-4 py-3 text-right tabular-nums">{{ order().total | currency: 'USD' }}</td>
          </tr>
        </tfoot>
      </table>
    </div>
  `,
})
export class OrderItemsComponent {
  readonly order = input.required<OrderDetails>();
}
