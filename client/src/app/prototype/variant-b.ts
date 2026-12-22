// PROTOTYPE variant B: one screen. The pane on the right turns from cart into checkout, payment and status.
import { Component } from '@angular/core';
import { CurrencyPipe } from '@angular/common';
import { shop } from './shop';
import { AddressForm, OrderStatus, ProductImage, Stepper, StockLabel } from './parts';

@Component({
  selector: 'variant-b',
  imports: [CurrencyPipe, ProductImage, StockLabel, Stepper, AddressForm, OrderStatus],
  template: `
    <div class="flex flex-col md:h-[calc(100vh-57px)] md:flex-row">
      <main class="flex-1 overflow-y-auto px-6 py-6">
        <input class="app-input" type="search" placeholder="Search by name" [value]="s.search()" (input)="s.search.set($any($event.target).value)" />
        <div class="mt-4 grid gap-3 lg:grid-cols-2">
          @for (p of s.found(); track p.sku) {
            <article class="flex gap-4 rounded-lg bg-surface p-3 ring-1 ring-border"><div class="h-24 w-28 shrink-0 overflow-hidden rounded"><p-image [p]="p" /></div>
              <div class="flex flex-1 flex-col"><div class="flex justify-between font-medium"><span>{{ p.name }}</span><span class="tabular-nums">{{ p.price | currency }}</span></div>
                <p class="flex-1 text-sm text-text-muted">{{ p.text }}</p>
                <div class="flex items-center justify-between"><p-stock [p]="p" />
                  @if (s.quantity(p.sku)) { <p-stepper [sku]="p.sku" /> } @else { <button class="text-sm font-medium text-accent disabled:opacity-40" [disabled]="!p.left" (click)="s.add(p.sku)">Add</button> }</div></div></article>
          }</div>
      </main>
      <aside class="w-full overflow-y-auto border-l border-border bg-surface p-6 md:w-96">
        @switch (s.screen()) {
          @case ('checkout') {
            @if (!s.signedIn()) { <p class="font-semibold">Leaves for Keycloak and comes back here</p><button class="mt-3 text-sm font-medium text-accent" (click)="s.signIn()">Sign in or register</button> }
            @else { <h2 class="mb-3 text-lg font-semibold">Where should we send it?</h2><p-address />
              @if (s.priceChanged()) { <p class="mt-3 rounded-md bg-warning-soft px-3 py-2 text-sm text-warning">A price changed. Check the new total.</p> }
              <button class="mt-4 w-full rounded-md bg-accent py-2.5 text-sm font-medium text-accent-contrast" (click)="s.place()">Place order for {{ s.total() | currency }}</button>
              <button class="mt-2 w-full text-sm text-text-muted" (click)="s.go('cart')">Back to cart</button> }
          }
          @case ('order') { <p-status /> <button class="mt-8 text-sm text-accent" (click)="s.go('list')">Start a new cart</button> }
          @default {
            <h2 class="text-lg font-semibold">Cart</h2>
            @for (r of s.rows(); track r.sku) { <div class="mt-3 flex items-center justify-between gap-2 text-sm"><span class="flex-1">{{ r.product.name }}</span><p-stepper [sku]="r.sku" /><span class="w-16 text-right tabular-nums">{{ r.product.price * r.quantity | currency }}</span></div> }
            @empty { <p class="mt-2 text-sm text-text-muted">Add something from the list.</p> }
            @if (s.count()) { <button class="mt-6 w-full rounded-md bg-accent py-2.5 text-sm font-medium text-accent-contrast" (click)="s.go('checkout')">Check out, {{ s.total() | currency }}</button> }
          }
        }
      </aside>
    </div>`,
})
export class VariantB { s = shop; }
