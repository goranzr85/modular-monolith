import { CurrencyPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, effect, inject, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../../core/auth/auth.service';
import { CartService } from '../../../core/cart/cart.service';
import { BannerComponent } from '../../../shared/ui/banner/banner.component';
import { ButtonComponent } from '../../../shared/ui/button/button.component';
import { SkeletonComponent } from '../../../shared/ui/skeleton/skeleton.component';
import { CatalogService } from '../../catalog/data/catalog.service';
import { CartQuantityComponent } from '../cart-quantity/cart-quantity.component';
import { CartContents } from '../data/cart-contents';
import { MyOrdersService } from '../data/my-orders.service';
import { StockLabelComponent } from '../stock-label/stock-label.component';

@Component({
  selector: 'app-storefront-cart-page',
  imports: [
    CurrencyPipe,
    RouterLink,
    BannerComponent,
    ButtonComponent,
    SkeletonComponent,
    CartQuantityComponent,
    StockLabelComponent,
  ],
  providers: [CartContents],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1 class="text-xl font-semibold text-text">Cart</h1>

    @if (cart.count() === 0) {
      <p class="mt-4 text-sm text-text-muted">Your cart is empty.</p>
      <a
        routerLink="/"
        class="mt-2 inline-block text-sm font-medium text-accent hover:text-accent-hover"
        >Browse products</a
      >
    } @else {
      @if (contents.errorMessage(); as msg) {
        <div class="mt-4"><app-banner kind="error" [message]="msg" /></div>
      }
      @if (contents.hasChangedPrices()) {
        <div class="mt-4">
          <app-banner kind="warning" message="Some prices changed since you added these items." />
        </div>
      }

      @if (contents.rows(); as rows) {
        <ul class="mt-4 divide-y divide-border border-y border-border" data-testid="cart">
          @for (row of rows; track row.sku) {
            <li class="flex flex-wrap items-center gap-4 py-3">
              @if (row.product?.imageUrl; as imageUrl) {
                <img
                  [src]="catalog.imageSource(imageUrl)"
                  alt=""
                  class="size-16 shrink-0 rounded-md object-cover"
                />
              } @else {
                <div class="size-16 shrink-0 rounded-md bg-skeleton-base"></div>
              }

              <div class="min-w-40 flex-1">
                @if (row.product; as product) {
                  <a
                    [routerLink]="['/products', row.sku]"
                    class="text-sm font-medium text-text hover:underline"
                    >{{ product.name }}</a
                  >
                  <p class="text-sm text-text-muted">
                    {{ product.price | currency: 'USD' }}
                    @if (row.oldPrice !== null) {
                      <span class="text-warning">was {{ row.oldPrice | currency: 'USD' }}</span>
                    }
                  </p>
                  <app-stock-label [label]="contents.labels().get(row.sku)" />
                } @else {
                  <p class="text-sm font-medium text-text">{{ row.sku }}</p>
                  <p class="text-sm text-danger">This product is no longer in the shop.</p>
                }
              </div>

              @if (row.product; as product) {
                <app-cart-quantity [sku]="row.sku" [name]="product.name" />
                <span class="w-24 text-right text-sm tabular-nums text-text">{{
                  product.price * row.quantity | currency: 'USD'
                }}</span>
              }
              <button
                type="button"
                class="text-sm text-text-muted hover:text-text"
                [attr.aria-label]="'Remove ' + (row.product?.name ?? row.sku)"
                (click)="cart.remove(row.sku)"
              >
                Remove
              </button>
            </li>
          }
        </ul>

        <div class="mt-4 flex flex-wrap items-center justify-end gap-6">
          <span class="text-sm text-text"
            >Total
            <b class="tabular-nums" data-testid="total">{{
              contents.total() | currency: 'USD'
            }}</b></span
          >
          @if (contents.hasMissingProducts()) {
            <span class="text-sm text-text-muted"
              >Remove what is no longer in the shop to check out.</span
            >
          } @else {
            <a app-button routerLink="/checkout">{{
              auth.isAuthenticated() ? 'Check out' : 'Sign in or register to check out'
            }}</a>
          }
        </div>
      } @else if (!contents.errorMessage()) {
        <div class="mt-4"><app-skeleton height="4rem" /></div>
      }
    }
  `,
})
export class CartPageComponent {
  protected readonly cart = inject(CartService);
  protected readonly auth = inject(AuthService);
  protected readonly catalog = inject(CatalogService);
  protected readonly contents = inject(CartContents);
  private readonly orders = inject(MyOrdersService);

  constructor() {
    effect(() => {
      if (this.auth.isAuthenticated()) {
        untracked(() => this.orders.settlePending().subscribe());
      }
    });
  }
}
