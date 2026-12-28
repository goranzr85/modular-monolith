import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { IsActiveMatchOptions, NavigationEnd, Params, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { EMPTY, catchError, filter, map, startWith, switchMap } from 'rxjs';
import { AuthService } from '../../core/auth/auth.service';
import { PERMISSIONS } from '../../core/auth/permissions';
import { ORDERS_TO_SHIP } from '../../features/orders/data/orders.models';
import { PaymentsService } from '../../features/payments/data/payments.service';
import { ThemeToggleComponent } from '../../shared/ui/theme-toggle/theme-toggle.component';

interface NavItem {
  label: string;
  path: string;
  queryParams?: Params;
  permissions: readonly string[];
}

const SAME_AREA: IsActiveMatchOptions = { paths: 'subset', queryParams: 'ignored', matrixParams: 'ignored', fragment: 'ignored' };

const FAILED_REFUNDS = '/console/refunds';

const NAV_ITEMS: NavItem[] = [
  { label: 'Catalog', path: '/console/catalog', permissions: [PERMISSIONS.catalog.create, PERMISSIONS.catalog.update] },
  { label: 'Customers', path: '/console/customers', permissions: [PERMISSIONS.customer.view] },
  { label: 'Orders', path: '/console/orders', queryParams: ORDERS_TO_SHIP, permissions: [PERMISSIONS.order.view] },
  { label: 'Failed refunds', path: FAILED_REFUNDS, permissions: [PERMISSIONS.payment.view] },
  { label: 'Warehouse', path: '/console/warehouse', permissions: [PERMISSIONS.warehouse.update] },
];

@Component({
  selector: 'app-shell',
  standalone: true,
  imports: [RouterOutlet, RouterLink, RouterLinkActive, ThemeToggleComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="min-h-full flex flex-col">
      <header class="border-b border-border bg-surface">
        <div class="mx-auto flex max-w-6xl items-center gap-6 px-4 py-3">
          <a routerLink="/console" class="font-semibold tracking-tight text-text">Operator Console</a>
          <a routerLink="/" class="text-sm text-text-muted hover:text-text">Storefront</a>

          <nav class="flex flex-1 items-center gap-1">
            @for (item of visibleNavItems(); track item.path) {
              <a
                [routerLink]="item.path"
                [queryParams]="item.queryParams"
                [routerLinkActiveOptions]="sameArea"
                routerLinkActive="bg-accent-soft text-accent"
                class="rounded-md px-3 py-1.5 text-sm font-medium text-text-muted hover:text-text hover:bg-bg transition-colors"
              >
                {{ item.label }}
                @if (item.path === failedRefundsPath && failedRefunds()) {
                  <span class="ml-1 rounded-full bg-danger px-1.5 text-xs text-white" data-testid="failed-refunds">{{ failedRefunds() }}</span>
                }
              </a>
            }
          </nav>

          <app-theme-toggle />

          <div class="flex items-center gap-3 border-l border-border pl-3">
            <span class="text-sm text-text-muted">{{ auth.displayName() }}</span>
            <button
              type="button"
              class="text-sm font-medium text-text-muted hover:text-text"
              (click)="auth.logout()"
            >
              Sign out
            </button>
          </div>
        </div>
      </header>

      <main class="mx-auto w-full max-w-6xl flex-1 px-4 py-6">
        <router-outlet />
      </main>

    </div>
  `,
})
export class ShellComponent {
  protected readonly auth = inject(AuthService);
  private readonly payments = inject(PaymentsService);

  protected readonly sameArea = SAME_AREA;
  protected readonly failedRefundsPath = FAILED_REFUNDS;
  protected readonly failedRefunds = toSignal(
    inject(Router).events.pipe(
      filter((event) => event instanceof NavigationEnd),
      startWith(null),
      switchMap(() =>
        this.auth.hasPermission(PERMISSIONS.payment.view)
          ? this.payments.failedRefunds(1, 1, true).pipe(
              map((result) => result.totalCount),
              catchError(() => EMPTY),
            )
          : EMPTY,
      ),
    ),
    { initialValue: 0 },
  );

  protected visibleNavItems = () => NAV_ITEMS.filter((item) => this.auth.hasAnyPermission(item.permissions));
}
