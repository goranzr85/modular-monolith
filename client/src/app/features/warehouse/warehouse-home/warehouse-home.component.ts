import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { EMPTY, catchError, switchMap, tap } from 'rxjs';
import { PERMISSIONS } from '../../../core/auth/permissions';
import { extractErrorMessage } from '../../../core/models/problem-details';
import { HasPermissionDirective } from '../../../shared/directives/has-permission.directive';
import { BannerComponent } from '../../../shared/ui/banner/banner.component';
import { PaginationComponent } from '../../../shared/ui/pagination/pagination.component';
import { WarehouseService } from '../data/warehouse.service';

@Component({
  selector: 'app-warehouse-home',
  imports: [RouterLink, HasPermissionDirective, BannerComponent, PaginationComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1 class="text-lg font-semibold text-text">Warehouse</h1>

    @if (errorMessage(); as msg) {
      <div class="mt-4"><app-banner kind="error" [message]="msg" /></div>
    }

    <input
      type="search"
      class="app-input mt-4 max-w-sm"
      aria-label="Search stock"
      placeholder="Search by name or SKU"
      (input)="find($event)"
    />

    @if (stock(); as result) {
      <div class="app-card mt-4 overflow-x-auto">
        <table class="w-full text-left text-sm">
          <thead class="border-b border-border text-text-muted">
            <tr>
              <th class="px-4 py-3 font-medium">SKU</th>
              <th class="px-4 py-3 font-medium">Name</th>
              <th class="px-4 py-3 text-right font-medium">On hand</th>
              <th class="px-4 py-3 text-right font-medium">Reserved</th>
              <th class="px-4 py-3 text-right font-medium">Available</th>
              <th class="px-4 py-3"></th>
            </tr>
          </thead>
          <tbody>
            @for (item of result.items; track item.sku) {
              <tr class="border-b border-border last:border-0">
                <td class="px-4 py-3 font-mono">{{ item.sku }}</td>
                <td class="px-4 py-3">{{ item.name }}</td>
                <td class="px-4 py-3 text-right">{{ item.onHand }}</td>
                <td class="px-4 py-3 text-right">{{ item.reserved }}</td>
                <td class="px-4 py-3 text-right">{{ item.available }}</td>
                <td class="px-4 py-3 text-right whitespace-nowrap">
                  <a
                    *appHasPermission="permissions.warehouse.update"
                    routerLink="receive"
                    [queryParams]="{ sku: item.sku }"
                    class="font-medium text-accent hover:text-accent-hover"
                    >Receive</a
                  >
                  <a
                    *appHasPermission="permissions.warehouse.update"
                    routerLink="adjust"
                    [queryParams]="{ sku: item.sku }"
                    class="ml-3 font-medium text-accent hover:text-accent-hover"
                    >Adjust</a
                  >
                </td>
              </tr>
            } @empty {
              <tr>
                <td colspan="6" class="px-4 py-3 text-text-muted">No stock found.</td>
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
export class WarehouseHomeComponent {
  private readonly warehouse = inject(WarehouseService);

  protected readonly permissions = PERMISSIONS;
  protected readonly page = signal(1);
  protected readonly pageSize = signal(20);
  protected readonly search = signal('');
  protected readonly errorMessage = signal<string | null>(null);

  protected readonly stock = toSignal(
    toObservable(
      computed(() => ({ page: this.page(), pageSize: this.pageSize(), search: this.search() })),
    ).pipe(
      tap(() => this.errorMessage.set(null)),
      switchMap((q) =>
        this.warehouse.list(q.page, q.pageSize, q.search).pipe(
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
