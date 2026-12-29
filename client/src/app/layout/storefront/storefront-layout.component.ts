import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { RouterLink, RouterOutlet } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { PERMISSIONS } from '../../core/auth/permissions';
import { CartService } from '../../core/cart/cart.service';
import { ThemeToggleComponent } from '../../shared/ui/theme-toggle/theme-toggle.component';
import { CONSOLE_PERMISSIONS } from '../console-areas';

@Component({
  selector: 'app-storefront-layout',
  imports: [RouterOutlet, RouterLink, ThemeToggleComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="min-h-full flex flex-col">
      <header class="border-b border-border bg-surface">
        <div class="mx-auto flex max-w-6xl items-center gap-4 px-4 py-3">
          <a routerLink="/" class="flex-1 font-semibold tracking-tight text-text">Modular Shop</a>

          @if (isOperator()) {
            <a routerLink="/console" class="text-sm font-medium text-text-muted hover:text-text"
              >Console</a
            >
          }

          @if (hasOrders()) {
            <a routerLink="/orders" class="text-sm font-medium text-text-muted hover:text-text"
              >Orders</a
            >
          }

          <a routerLink="/cart" class="text-sm font-medium text-text-muted hover:text-text"
            >Cart ({{ cart.count() }})</a
          >

          <app-theme-toggle />

          @if (auth.isAuthenticated()) {
            <span class="text-sm text-text-muted">{{ auth.displayName() }}</span>
            <button
              type="button"
              class="text-sm font-medium text-text-muted hover:text-text"
              (click)="auth.logout()"
            >
              Sign out
            </button>
          } @else {
            <button
              type="button"
              class="text-sm font-medium text-text-muted hover:text-text"
              (click)="auth.login()"
            >
              Sign in
            </button>
          }
        </div>
      </header>

      <main class="mx-auto w-full max-w-6xl flex-1 px-4 py-6">
        <router-outlet />
      </main>
    </div>
  `,
})
export class StorefrontLayoutComponent {
  protected readonly auth = inject(AuthService);
  protected readonly cart = inject(CartService);
  protected readonly hasOrders = computed(() => this.auth.hasPermission(PERMISSIONS.order.own));
  protected readonly isOperator = computed(() => this.auth.hasAnyPermission(CONSOLE_PERMISSIONS));
}
