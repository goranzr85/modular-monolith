import { CurrencyPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { EMPTY, catchError, switchMap, tap } from 'rxjs';
import { PERMISSIONS } from '../../../core/auth/permissions';
import { extractErrorMessage } from '../../../core/models/problem-details';
import { HasPermissionDirective } from '../../../shared/directives/has-permission.directive';
import { BannerComponent } from '../../../shared/ui/banner/banner.component';
import { ButtonComponent } from '../../../shared/ui/button/button.component';
import { PaginationComponent } from '../../../shared/ui/pagination/pagination.component';
import { CatalogService } from '../data/catalog.service';

@Component({
  selector: 'app-catalog-home',
  imports: [
    CurrencyPipe,
    RouterLink,
    HasPermissionDirective,
    BannerComponent,
    ButtonComponent,
    PaginationComponent,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="flex items-center justify-between">
      <h1 class="text-lg font-semibold text-text">Catalog</h1>
      <a *appHasPermission="permissions.catalog.create" app-button routerLink="create"
        >New product</a
      >
    </div>

    @if (errorMessage(); as msg) {
      <div class="mt-4"><app-banner kind="error" [message]="msg" /></div>
    }

    <input
      type="search"
      class="app-input mt-4 max-w-sm"
      aria-label="Search products"
      placeholder="Search by name or SKU"
      (input)="find($event)"
    />

    @if (products(); as result) {
      <div class="app-card mt-4 overflow-x-auto">
        <table class="w-full text-left text-sm">
          <thead class="border-b border-border text-text-muted">
            <tr>
              <th class="px-4 py-3 font-medium">SKU</th>
              <th class="px-4 py-3 font-medium">Name</th>
              <th class="px-4 py-3 font-medium">Price</th>
              <th class="px-4 py-3"></th>
            </tr>
          </thead>
          <tbody>
            @for (product of result.items; track product.sku) {
              <tr class="border-b border-border last:border-0">
                <td class="px-4 py-3 font-mono">{{ product.sku }}</td>
                <td class="px-4 py-3">{{ product.name }}</td>
                <td class="px-4 py-3">{{ product.price | currency: 'USD' }}</td>
                <td class="px-4 py-3 text-right">
                  <a
                    *appHasPermission="permissions.catalog.update"
                    [routerLink]="['edit', product.sku]"
                    class="font-medium text-accent hover:text-accent-hover"
                    >Edit</a
                  >
                </td>
              </tr>
            } @empty {
              <tr>
                <td colspan="4" class="px-4 py-3 text-text-muted">No products found.</td>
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
export class CatalogHomeComponent {
  private readonly catalog = inject(CatalogService);

  protected readonly permissions = PERMISSIONS;
  protected readonly page = signal(1);
  protected readonly pageSize = signal(20);
  protected readonly search = signal('');
  protected readonly errorMessage = signal<string | null>(null);

  protected readonly products = toSignal(
    toObservable(
      computed(() => ({ page: this.page(), pageSize: this.pageSize(), search: this.search() })),
    ).pipe(
      tap(() => this.errorMessage.set(null)),
      switchMap((q) =>
        this.catalog.list(q.page, q.pageSize, q.search).pipe(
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
