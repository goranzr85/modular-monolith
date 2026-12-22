// PROTOTYPE, throwaway. Small parts shared by the variants. Layout is deliberately not shared.
import { Component, input } from '@angular/core';
import { CurrencyPipe } from '@angular/common';
import { Product, shop } from './shop';

@Component({
  selector: 'p-image',
  template: `<svg viewBox="0 0 120 90" class="block h-full w-full" preserveAspectRatio="xMidYMid slice" role="img" [attr.aria-label]="p().name">
    <rect width="120" height="90" [attr.fill]="'hsl(' + p().hue + ' 32% 86%)'" />
    <circle cx="60" cy="50" r="24" [attr.fill]="'hsl(' + p().hue + ' 38% 58%)'" />
    <rect x="30" y="72" width="60" height="4" [attr.fill]="'hsl(' + p().hue + ' 30% 72%)'" /></svg>`,
})
export class ProductImage { p = input.required<Product>(); }

@Component({
  selector: 'p-stock',
  template: `<span class="text-xs font-medium" [class.text-success]="p().stock === 'In stock'"
    [class.text-warning]="p().stock === 'Only a few left'" [class.text-text-faint]="p().stock === 'Out of stock'">{{ p().stock }}</span>`,
})
export class StockLabel { p = input.required<Product>(); }

@Component({
  selector: 'p-stepper',
  template: `<span class="inline-flex items-center rounded-md border border-border-strong text-sm">
    <button class="px-2.5 py-1" [attr.aria-label]="'One less ' + sku()" (click)="s.set(sku(), s.quantity(sku()) - 1)">−</button>
    <span class="w-6 text-center tabular-nums">{{ s.quantity(sku()) }}</span>
    <button class="px-2.5 py-1" [attr.aria-label]="'One more ' + sku()" (click)="s.add(sku())">+</button></span>`,
})
export class Stepper { sku = input.required<string>(); s = shop; }

@Component({
  selector: 'p-address',
  template: `<div class="grid grid-cols-2 gap-3">
    @for (f of fields; track f.key) {
      <label class="text-sm" [class.col-span-2]="f.wide"><span class="app-label">{{ f.label }}</span>
        <input class="app-input" [value]="s.address[f.key]" /></label>
    }</div>`,
})
export class AddressForm {
  s = shop;
  fields = [
    { key: 'recipient', label: 'Full name', wide: true }, { key: 'street', label: 'Street', wide: true },
    { key: 'city', label: 'City', wide: true }, { key: 'state', label: 'State', wide: false }, { key: 'zip', label: 'ZIP code', wide: false },
  ] as const;
}

/** What the shopper sees for every state, including the waits between states. */
@Component({
  selector: 'p-status',
  imports: [CurrencyPipe],
  template: `
    @if (s.order(); as o) {
      <div aria-live="polite">
        @switch (o.state) {
          @case ('Placed') {
            <h2 class="text-lg font-semibold">Reserving your items</h2>
            <p class="mt-1 text-sm text-text-muted">
              @if (o.slow) { This is taking longer than usual. You can close this page: the order is under My orders. }
              @else { This takes a few seconds. You haven't been charged. }</p>
            <div class="mt-4 h-1 w-full overflow-hidden rounded bg-skeleton-base"><div class="h-full w-1/3 animate-pulse bg-accent"></div></div>
          }
          @case ('AwaitingPayment') {
            @if (o.confirming) {
              <h2 class="text-lg font-semibold">Confirming your payment</h2>
              <p class="mt-1 text-sm text-text-muted">Your card was accepted. Don't pay again, this page updates by itself.</p>
              <div class="mt-4 h-1 w-full overflow-hidden rounded bg-skeleton-base"><div class="h-full w-2/3 animate-pulse bg-accent"></div></div>
            } @else {
              <h2 class="text-lg font-semibold">Pay {{ o.total | currency }}</h2>
              <p class="mt-1 text-sm text-text-muted">Your items are held for <b class="tabular-nums text-text">{{ s.left() }}</b>.</p>
              @if (o.declined) { <p class="mt-3 rounded-md bg-danger-soft px-3 py-2 text-sm text-danger">Your card was declined. Try again or use another card.</p> }
              <div class="mt-4 rounded-md border border-dashed border-border-strong p-4 text-sm text-text-muted">Card form (Stripe), or these buttons with the fake gateway</div>
              <div class="mt-3 flex flex-wrap gap-2">
                <button class="rounded-md bg-accent px-4 py-2 text-sm font-medium text-accent-contrast" (click)="s.pay(true)">Pay</button>
                <button class="rounded-md border border-border-strong px-4 py-2 text-sm font-medium" (click)="s.pay(false)">Decline</button>
                <button class="px-3 py-2 text-sm text-text-muted" (click)="s.cancel('Canceled by customer')">Cancel order</button></div>
            }
          }
          @case ('Paid') {
            <h2 class="text-lg font-semibold">Paid. We're preparing your order</h2>
            <p class="mt-1 text-sm text-text-muted">We'll email you when it ships. You can cancel until then.</p>
            <button class="mt-3 rounded-md border border-border-strong px-4 py-2 text-sm font-medium" (click)="s.cancel('Canceled by customer')">Cancel order</button>
          }
          @case ('Shipped') {
            <h2 class="text-lg font-semibold">Shipped</h2><p class="mt-1 text-sm text-text-muted">Your order is on its way.</p>
          }
          @case ('Canceled') {
            <h2 class="text-lg font-semibold">Order canceled</h2>
            @if (o.missing) {
              <p class="mt-1 text-sm">We don't have enough of: {{ o.missing.join(', ') }}. You weren't charged, and your cart is unchanged.</p>
              <button class="mt-3 rounded-md bg-accent px-4 py-2 text-sm font-medium text-accent-contrast" (click)="s.go('cart')">Change the cart</button>
            } @else {
              <p class="mt-1 text-sm text-text-muted">{{ o.reason }}.
                @if (o.refund === 'Pending') { We're returning {{ o.total | currency }} to your card. }
                @if (o.refund === 'Completed') { {{ o.total | currency }} was returned to your card. }
                @if (!o.refund) { You weren't charged. }</p>
            }
          }
        }
      </div>
    }`,
})
export class OrderStatus { s = shop; }
