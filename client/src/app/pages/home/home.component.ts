import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { Params, RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { PERMISSIONS } from '../../core/auth/permissions';
import { ORDERS_TO_SHIP } from '../../features/orders/data/orders.models';

interface HomeCard {
  title: string;
  description: string;
  path: string;
  queryParams?: Params;
  permissions: readonly string[];
}

const CARDS: HomeCard[] = [
  {
    title: 'Catalog',
    description: 'Create and update product listings.',
    path: '/console/catalog',
    permissions: [PERMISSIONS.catalog.create, PERMISSIONS.catalog.update],
  },
  {
    title: 'Customers',
    description: 'Look up customers and their details.',
    path: '/console/customers',
    permissions: [PERMISSIONS.customer.view],
  },
  {
    title: 'Orders',
    description: 'Ship paid orders and look up the others.',
    path: '/console/orders',
    queryParams: ORDERS_TO_SHIP,
    permissions: [PERMISSIONS.order.view],
  },
  {
    title: 'Warehouse',
    description: 'Receive and adjust stock on hand.',
    path: '/console/warehouse',
    permissions: [PERMISSIONS.warehouse.update],
  },
];

@Component({
  selector: 'app-home',
  standalone: true,
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1 class="text-xl font-semibold text-text">Welcome, {{ auth.displayName() }}</h1>
    <p class="mt-1 text-sm text-text-muted">Pick an area to work in.</p>

    @if (visibleCards().length > 0) {
      <div class="mt-6 grid grid-cols-1 gap-4 sm:grid-cols-2">
        @for (card of visibleCards(); track card.path) {
          <a
            [routerLink]="card.path"
            [queryParams]="card.queryParams"
            class="app-card block p-5 transition-colors hover:border-accent"
          >
            <h2 class="font-medium text-text">{{ card.title }}</h2>
            <p class="mt-1 text-sm text-text-muted">{{ card.description }}</p>
          </a>
        }
      </div>
    } @else {
      <div class="app-card mt-6 p-5 text-sm text-text-muted">
        Your account doesn't have access to any area yet. Contact an administrator to have a role assigned.
      </div>
    }
  `,
})
export class HomeComponent {
  protected readonly auth = inject(AuthService);
  protected visibleCards = () => CARDS.filter((c) => this.auth.hasAnyPermission(c.permissions));
}
