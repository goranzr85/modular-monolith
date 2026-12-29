import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { EMPTY, catchError, switchMap, tap } from 'rxjs';
import { extractErrorMessage } from '../../../core/models/problem-details';
import { BannerComponent } from '../../../shared/ui/banner/banner.component';
import { PaginationComponent } from '../../../shared/ui/pagination/pagination.component';
import { CustomersService } from '../data/customers.service';

@Component({
  selector: 'app-customer-list',
  imports: [RouterLink, BannerComponent, PaginationComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1 class="text-lg font-semibold text-text">Customers</h1>

    @if (errorMessage(); as msg) {
      <div class="mt-4"><app-banner kind="error" [message]="msg" /></div>
    }

    <input
      type="search"
      class="app-input mt-4 max-w-sm"
      aria-label="Search customers"
      placeholder="Search by name or email"
      (input)="find($event)"
    />

    @if (customers(); as result) {
      <div class="app-card mt-4 overflow-x-auto">
        <table class="w-full text-left text-sm">
          <thead class="border-b border-border text-text-muted">
            <tr>
              <th class="px-4 py-3 font-medium">Name</th>
              <th class="px-4 py-3 font-medium">Email</th>
              <th class="px-4 py-3 font-medium">Phone</th>
              <th class="px-4 py-3"></th>
            </tr>
          </thead>
          <tbody>
            @for (customer of result.items; track customer.id) {
              <tr class="border-b border-border last:border-0">
                <td class="px-4 py-3 text-text">
                  {{ customer.firstName }} {{ customer.middleName }} {{ customer.lastName }}
                </td>
                <td class="px-4 py-3 text-text-muted">{{ customer.email }}</td>
                <td class="px-4 py-3 text-text-muted">{{ customer.phone || '—' }}</td>
                <td class="px-4 py-3 text-right">
                  <a
                    [routerLink]="[customer.id]"
                    class="font-medium text-accent hover:text-accent-hover"
                    >View</a
                  >
                </td>
              </tr>
            } @empty {
              <tr>
                <td colspan="4" class="px-4 py-3 text-text-muted">No customers found.</td>
              </tr>
            }
          </tbody>
        </table>
      </div>

      <app-pagination
        [totalItems]="result.totalCount"
        [pageIndex]="page() - 1"
        [pageSize]="pageSize()"
        [pageSizeOptions]="[10, 20, 50, 100]"
        (pageChange)="page.set($event + 1)"
        (pageSizeChange)="pageSize.set($event); page.set(1)"
      />
    }
  `,
})
export class CustomerListComponent {
  private readonly customersService = inject(CustomersService);

  protected readonly page = signal(1);
  protected readonly pageSize = signal(20);
  protected readonly search = signal('');
  protected readonly errorMessage = signal<string | null>(null);

  protected readonly customers = toSignal(
    toObservable(
      computed(() => ({ page: this.page(), pageSize: this.pageSize(), search: this.search() })),
    ).pipe(
      tap(() => this.errorMessage.set(null)),
      switchMap((q) =>
        this.customersService.list(q.page, q.pageSize, q.search).pipe(
          catchError((error) => {
            this.errorMessage.set(extractErrorMessage(error));
            return EMPTY;
          }),
        ),
      ),
    ),
  );

  protected find(event: Event): void {
    this.search.set((event.target as HTMLInputElement).value);
    this.page.set(1);
  }
}
