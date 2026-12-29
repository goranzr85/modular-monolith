import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  signal,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../../core/auth/auth.service';
import { PERMISSIONS } from '../../../core/auth/permissions';
import { CustomersService } from '../data/customers.service';
import { CustomerDetails } from '../data/customers.models';
import { SkeletonComponent } from '../../../shared/ui/skeleton/skeleton.component';
import { BannerComponent } from '../../../shared/ui/banner/banner.component';
import { extractErrorMessage } from '../../../core/models/problem-details';

@Component({
  selector: 'app-customer-detail',
  standalone: true,
  imports: [RouterLink, SkeletonComponent, BannerComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <a routerLink=".." class="text-sm text-text-muted hover:text-text">&larr; Customers</a>

    @if (errorMessage(); as msg) {
      <div class="mt-4">
        <app-banner kind="error" [message]="msg" />
      </div>
    } @else if (loading()) {
      <div class="app-card mt-4 flex flex-col gap-3 p-5">
        <app-skeleton width="40%" height="1.25rem" />
        <app-skeleton width="60%" />
        <app-skeleton width="50%" />
        <app-skeleton width="30%" />
      </div>
    } @else if (customer(); as c) {
      <h1 class="mt-4 text-lg font-semibold text-text">
        {{ c.firstName }} {{ c.middleName }} {{ c.lastName }}
      </h1>

      <dl class="app-card mt-4 grid grid-cols-1 gap-x-6 gap-y-4 p-5 sm:grid-cols-2">
        <div>
          <dt class="text-xs font-medium uppercase tracking-wide text-text-faint">
            Shipping address
          </dt>
          <dd class="mt-1 text-sm text-text">
            {{ c.shippingAddress.street }}, {{ c.shippingAddress.city }},
            {{ c.shippingAddress.state }} {{ c.shippingAddress.zip }}
          </dd>
        </div>
        <div>
          <dt class="text-xs font-medium uppercase tracking-wide text-text-faint">Email</dt>
          <dd class="mt-1 text-sm text-text">{{ c.email }}</dd>
        </div>
        <div>
          <dt class="text-xs font-medium uppercase tracking-wide text-text-faint">Phone</dt>
          <dd class="mt-1 text-sm text-text">{{ c.phone || '—' }}</dd>
        </div>
      </dl>

      @if (canViewOrders()) {
        <a
          routerLink="/console/orders"
          [queryParams]="{ customerId: id() }"
          class="mt-4 inline-block text-sm font-medium text-accent hover:text-accent-hover"
          >View orders</a
        >
      }
    }
  `,
})
export class CustomerDetailComponent {
  private readonly customersService = inject(CustomersService);
  private readonly auth = inject(AuthService);

  /** Bound automatically from the `:id` route param via withComponentInputBinding(). */
  readonly id = input.required<string>();

  protected readonly loading = signal(true);
  protected readonly errorMessage = signal<string | null>(null);
  protected readonly customer = signal<CustomerDetails | null>(null);
  protected readonly canViewOrders = computed(() =>
    this.auth.hasPermission(PERMISSIONS.order.view),
  );

  constructor() {
    effect((onCleanup) => {
      this.loading.set(true);
      this.errorMessage.set(null);

      const request = this.customersService.get(this.id()).subscribe({
        next: (customer) => {
          this.customer.set(customer);
          this.loading.set(false);
        },
        error: (error) => {
          this.errorMessage.set(extractErrorMessage(error));
          this.loading.set(false);
        },
      });
      onCleanup(() => request.unsubscribe());
    });
  }
}
