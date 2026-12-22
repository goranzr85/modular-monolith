// PROTOTYPE for issue #18, throwaway. Three storefront variants on /prototype?variant=A|B|C.
// Question: how does the storefront look and flow, where does the cart live, and what is shown while waiting?
import { Component, HostListener, computed, signal } from '@angular/core';
import { CurrencyPipe, JsonPipe } from '@angular/common';
import { Scenario, shop } from './shop';
import { VariantA } from './variant-a';
import { VariantB } from './variant-b';
import { VariantC } from './variant-c';

const NAMES: Record<string, string> = { A: 'Separate pages', B: 'One screen', C: 'Order sheet' };

@Component({
  selector: 'app-root',
  imports: [VariantA, VariantB, VariantC, CurrencyPipe, JsonPipe],
  template: `
    @if (s.screen() === 'console') {
      <header class="border-b border-border bg-text text-bg"><div class="mx-auto flex h-14 max-w-6xl items-center gap-5 px-4 text-sm">
        <b>Operator console</b><b class="underline">Orders</b><span>Products</span><span>Stock</span><span>Customers</span>
        <button class="ml-auto" (click)="s.go('list')">Go to shop</button></div></header>
      <main class="mx-auto max-w-4xl px-4 py-8"><h1 class="text-xl font-semibold">Orders to ship</h1>
        @if (s.order(); as o) { <div class="mt-4 rounded-lg bg-surface p-5 ring-1 ring-border">
          <div class="flex justify-between"><b>{{ o.id.slice(0, 8).toUpperCase() }}</b><span>{{ o.state }}</span></div>
          <p class="mt-2 text-sm">{{ s.address.recipient }}, {{ s.address.street }}, {{ s.address.city }}, {{ s.address.state }} {{ s.address.zip }}</p>
          @for (l of o.lines; track l.sku) { <p class="text-sm"><code>{{ l.sku }}</code> {{ l.name }} × {{ l.quantity }}</p> }
          <p class="mt-2 text-sm">{{ o.total | currency }}</p>
          @if (o.state === 'Paid') { <button class="mt-3 rounded-md bg-accent px-4 py-2 text-sm font-medium text-accent-contrast" (click)="s.ship()">Confirm shipment</button>
            <button class="ml-2 text-sm text-danger" (click)="s.cancel('Canceled by the shop')">Cancel and refund</button> }</div> }
        @else { <p class="mt-3 text-text-muted">No paid orders are waiting.</p> }</main>
    } @else {
      <header class="border-b border-border bg-surface"><div class="mx-auto flex h-14 max-w-6xl items-center gap-5 px-4 text-sm">
        <button class="text-base font-semibold" (click)="s.go('list')">Modular Shop</button><span class="flex-1"></span>
        @if (s.operator()) { <button class="text-text-muted" (click)="s.go('console')">Console</button> }
        @if (s.signedIn()) { <button class="text-text-muted" (click)="s.go('order')">My orders</button><button class="text-text-muted" (click)="s.signOut()">Sign out</button> }
        @else { <button class="text-text-muted" (click)="s.signIn()">Sign in</button> }
        <button class="font-medium" (click)="s.go('cart')">Cart ({{ s.count() }})</button></div></header>
      @switch (variant()) { @case ('B') { <variant-b /> } @case ('C') { <variant-c /> } @default { <variant-a /> } }
    }
    @if (open()) { <pre class="fixed bottom-14 right-3 z-50 max-h-80 overflow-auto rounded bg-black p-3 text-[11px] text-white">{{ state() | json }}</pre> }
    <div class="fixed bottom-2 left-1/2 z-50 flex -translate-x-1/2 items-center gap-3 whitespace-nowrap rounded-full bg-black px-4 py-2 text-xs text-white shadow-lg">
      <button aria-label="Previous variant" (click)="cycle(-1)">←</button><span>{{ variant() }} ({{ names[variant()] }})</span><button aria-label="Next variant" (click)="cycle(1)">→</button>
      <select class="bg-black" aria-label="Scenario" (change)="s.scenario.set($any($event.target).value)">@for (x of scenarios; track x) { <option>{{ x }}</option> }</select>
      <label><input type="checkbox" [checked]="s.operator()" (change)="s.signIn(); s.operator.set($any($event.target).checked)" /> operator</label>
      <button (click)="open.set(!open())">state</button></div>`,
})
export class StorefrontPrototype {
  s = shop;
  names = NAMES;
  open = signal(false);
  scenarios: Scenario[] = ['normal', 'out-of-stock', 'price-change', 'slow'];
  variant = signal(new URLSearchParams(location.search).get('variant') ?? 'A');
  state = computed(() => ({ screen: shop.screen(), signedIn: shop.signedIn(), cart: shop.cart(), order: shop.order() }));
  constructor() { shop.persist(); }
  cycle(step: number) {
    const keys = Object.keys(NAMES);
    this.variant.set(keys[(keys.indexOf(this.variant()) + step + keys.length) % keys.length]);
    history.replaceState(null, '', `?variant=${this.variant()}`);
  }
  @HostListener('window:keydown', ['$event']) key(e: KeyboardEvent) {
    if (/INPUT|TEXTAREA|SELECT/.test((e.target as HTMLElement).tagName)) return;
    if (e.key === 'ArrowLeft') this.cycle(-1);
    if (e.key === 'ArrowRight') this.cycle(1);
  }
}
