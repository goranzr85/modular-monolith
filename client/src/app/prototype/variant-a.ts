// PROTOTYPE variant A: separate pages. Picture grid, product page, cart page, checkout page, order page.
import { Component } from '@angular/core';
import { CurrencyPipe } from '@angular/common';
import { shop } from './shop';
import { AddressForm, OrderStatus, ProductImage, Stepper, StockLabel } from './parts';

@Component({
  selector: 'variant-a',
  imports: [CurrencyPipe, ProductImage, StockLabel, Stepper, AddressForm, OrderStatus],
  template: `
    <main class="mx-auto max-w-5xl px-4 py-8">
      @switch (s.screen()) {
        @case ('list') {
          <div class="flex flex-wrap items-center justify-between gap-3">
            <h1 class="text-2xl font-semibold">Products</h1>
            <input class="app-input max-w-xs" type="search" placeholder="Search by name" [value]="s.search()" (input)="s.search.set($any($event.target).value)" />
          </div>
          <div class="mt-6 grid grid-cols-2 gap-x-5 gap-y-8 md:grid-cols-4">
            @for (p of s.found(); track p.sku) {
              <a class="group cursor-pointer" tabindex="0" (click)="s.go('product', p.sku)" (keydown.enter)="s.go('product', p.sku)">
                <div class="aspect-[4/3] overflow-hidden rounded-lg"><p-image [p]="p" /></div>
                <div class="mt-2 flex justify-between gap-2 text-sm"><span class="font-medium group-hover:underline">{{ p.name }}</span><span class="tabular-nums">{{ p.price | currency }}</span></div>
                <p-stock [p]="p" /></a>
            } @empty { <p class="col-span-full text-sm text-text-muted">Nothing matches "{{ s.search() }}".</p> }
          </div>
        }
        @case ('product') {
          <button class="text-sm text-text-muted" (click)="s.go('list')">Back to products</button>
          <div class="mt-4 grid gap-8 md:grid-cols-2">
            <div class="aspect-[4/3] overflow-hidden rounded-lg"><p-image [p]="s.product()" /></div>
            <div><h1 class="text-2xl font-semibold">{{ s.product().name }}</h1>
              <p class="mt-1 text-xl tabular-nums">{{ s.product().price | currency }}</p><p-stock [p]="s.product()" />
              <p class="mt-4 text-text-muted">{{ s.product().text }}</p>
              <div class="mt-6">
                @if (s.quantity(s.sku())) { <p-stepper [sku]="s.sku()" /> <button class="ml-3 text-sm font-medium text-accent" (click)="s.go('cart')">View cart</button> }
                @else { <button class="rounded-md bg-accent px-5 py-2.5 text-sm font-medium text-accent-contrast disabled:opacity-40" [disabled]="s.product().left === 0" (click)="s.add(s.sku())">Add to cart</button> }
              </div></div></div>
        }
        @case ('cart') {
          <h1 class="text-2xl font-semibold">Cart</h1>
          @if (s.count() === 0) { <p class="mt-4 text-text-muted">Your cart is empty.</p> }
          @else {
            @if (s.priceChanged()) { <p class="mt-4 rounded-md bg-warning-soft px-3 py-2 text-sm text-warning">Some prices changed since you added these items.</p> }
            <ul class="mt-4 divide-y divide-border border-y border-border">
              @for (r of s.rows(); track r.sku) {
                <li class="flex items-center gap-4 py-3"><div class="h-14 w-20 shrink-0 overflow-hidden rounded"><p-image [p]="r.product" /></div>
                  <div class="flex-1"><div class="font-medium">{{ r.product.name }}</div><p-stock [p]="r.product" /></div>
                  <p-stepper [sku]="r.sku" /><span class="w-20 text-right tabular-nums">{{ r.product.price * r.quantity | currency }}</span></li>
              }</ul>
            <div class="mt-4 flex items-center justify-end gap-6"><span>Total <b class="tabular-nums">{{ s.total() | currency }}</b></span>
              <button class="rounded-md bg-accent px-5 py-2.5 text-sm font-medium text-accent-contrast" (click)="s.go('checkout')">{{ s.signedIn() ? 'Check out' : 'Sign in to check out' }}</button></div>
          }
        }
        @case ('checkout') {
          @if (!s.signedIn()) {
            <div class="mx-auto max-w-sm rounded-lg border border-border bg-surface p-6 text-center"><p class="font-semibold">Keycloak sign-in page</p>
              <p class="mt-1 text-sm text-text-muted">A real redirect. The cart stays in this browser.</p>
              <button class="mt-4 rounded-md bg-accent px-4 py-2 text-sm font-medium text-accent-contrast" (click)="s.signIn()">Sign in or register</button></div>
          } @else {
            <h1 class="text-2xl font-semibold">Checkout</h1>
            <div class="mt-6 grid gap-10 md:grid-cols-[3fr_2fr]">
              <section><h2 class="mb-3 font-medium">Where should we send it?</h2><p-address /></section>
              <section class="h-fit rounded-lg bg-surface p-5 ring-1 ring-border"><h2 class="font-medium">Your order</h2>
                @for (r of s.rows(); track r.sku) { <div class="mt-2 flex justify-between text-sm"><span>{{ r.quantity }} × {{ r.product.name }}</span>
                  <span class="tabular-nums">@if (r.seenPrice !== r.product.price) { <s class="mr-1 text-text-faint">{{ r.seenPrice * r.quantity | currency }}</s> }{{ r.product.price * r.quantity | currency }}</span></div> }
                <div class="mt-3 flex justify-between border-t border-border pt-3 font-semibold"><span>Total</span><span class="tabular-nums">{{ s.total() | currency }}</span></div>
                @if (s.priceChanged()) { <p class="mt-3 rounded-md bg-warning-soft px-3 py-2 text-sm text-warning">A price changed. Check the new total before you place the order.</p> }
                <button class="mt-4 w-full rounded-md bg-accent px-4 py-2.5 text-sm font-medium text-accent-contrast" [disabled]="!s.count()" (click)="s.place()">Place order</button>
                <p class="mt-2 text-xs text-text-muted">You pay on the next page.</p></section></div>
          }
        }
        @case ('order') {
          <div class="grid gap-10 md:grid-cols-[3fr_2fr]"><p-status />
            @if (s.order(); as o) { <section class="h-fit rounded-lg bg-surface p-5 text-sm ring-1 ring-border"><h2 class="font-medium">Order {{ o.id.slice(0, 8).toUpperCase() }}</h2>
              @for (l of o.lines; track l.sku) { <div class="mt-2 flex justify-between"><span>{{ l.quantity }} × {{ l.name }}</span><span class="tabular-nums">{{ l.price * l.quantity | currency }}</span></div> }
              <div class="mt-3 flex justify-between border-t border-border pt-3 font-semibold"><span>Total</span><span class="tabular-nums">{{ o.total | currency }}</span></div></section> }</div>
        }
      }
    </main>`,
})
export class VariantA { s = shop; }
