// PROTOTYPE variant C: an order sheet. A dense table with quantities, then one long checkout page with numbered steps.
import { Component } from '@angular/core';
import { CurrencyPipe } from '@angular/common';
import { shop } from './shop';
import { AddressForm, OrderStatus, Stepper, StockLabel } from './parts';

@Component({
  selector: 'variant-c',
  imports: [CurrencyPipe, StockLabel, Stepper, AddressForm, OrderStatus],
  template: `
    <main class="mx-auto max-w-3xl px-4 pb-40 pt-8">
      @if (s.screen() === 'list' || s.screen() === 'product' || s.screen() === 'cart') {
        <input class="app-input" type="search" placeholder="Search by name" [value]="s.search()" (input)="s.search.set($any($event.target).value)" />
        <table class="mt-4 w-full text-sm"><tbody class="divide-y divide-border">
          @for (p of s.found(); track p.sku) {
            <tr><td class="py-3"><div class="font-medium">{{ p.name }}</div><div class="text-text-muted">{{ p.text }}</div></td>
              <td class="px-3"><p-stock [p]="p" /></td><td class="px-3 text-right tabular-nums">{{ p.price | currency }}</td>
              <td class="w-28 text-right">@if (p.left) { <p-stepper [sku]="p.sku" /> }</td></tr>
          }</tbody></table>
        <div class="fixed inset-x-0 bottom-14 border-t border-border bg-surface"><div class="mx-auto flex max-w-3xl items-center justify-between px-4 py-3">
          <span>{{ s.count() }} items, <b class="tabular-nums">{{ s.total() | currency }}</b></span>
          <button class="rounded-md bg-accent px-5 py-2 text-sm font-medium text-accent-contrast disabled:opacity-40" [disabled]="!s.count()" (click)="s.go('checkout')">Check out</button></div></div>
      } @else {
        <ol class="space-y-8 border-l-2 border-border pl-6">
          <li><h2 class="font-semibold">1. Account</h2>@if (s.signedIn()) { <p class="text-sm text-text-muted">Signed in as Ana Petrov</p> } @else { <button class="text-sm font-medium text-accent" (click)="s.signIn()">Sign in or register</button> }</li>
          @if (s.signedIn() || s.order()) {
            <li><h2 class="mb-2 font-semibold">2. Address</h2><p-address /></li>
            <li><h2 class="mb-2 font-semibold">3. Payment and status</h2>
              @if (s.screen() === 'order') { <p-status /> <p class="mt-4 text-xs text-text-muted">{{ s.order()!.log.join(' → ') }}</p> }
              @else { @if (s.priceChanged()) { <p class="mb-2 text-sm text-warning">A price changed. Check the new total.</p> }
                <button class="rounded-md bg-accent px-5 py-2.5 text-sm font-medium text-accent-contrast" (click)="s.place()">Place order for {{ s.total() | currency }}</button> }</li>
          }</ol>
      }
    </main>`,
})
export class VariantC { s = shop; }
