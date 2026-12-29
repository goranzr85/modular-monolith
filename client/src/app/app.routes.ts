import { Routes } from '@angular/router';
import { authGuard } from './core/guards/auth.guard';
import { PERMISSIONS } from './core/auth/permissions';
import { HomeComponent } from './pages/home/home.component';
import { ForbiddenComponent } from './pages/forbidden/forbidden.component';
import { NotFoundComponent } from './pages/not-found/not-found.component';
import { ShellComponent } from './layout/shell/shell.component';
import { StorefrontLayoutComponent } from './layout/storefront/storefront-layout.component';
import { ProductListComponent } from './features/storefront/product-list/product-list.component';
import { CartPageComponent } from './features/storefront/cart-page/cart-page.component';
import { ProductPageComponent } from './features/storefront/product-page/product-page.component';

export const routes: Routes = [
  {
    path: '',
    component: StorefrontLayoutComponent,
    children: [
      { path: '', title: 'Products', component: ProductListComponent },
      { path: 'products/:sku', title: 'Product', component: ProductPageComponent },
      { path: 'cart', title: 'Cart', component: CartPageComponent },
      {
        path: 'checkout',
        title: 'Checkout',
        canActivate: [authGuard],
        data: { permission: PERMISSIONS.customer.own },
        loadComponent: () =>
          import('./features/storefront/checkout-page/checkout-page.component').then(
            (m) => m.CheckoutPageComponent,
          ),
      },
      {
        path: 'orders',
        title: 'My orders',
        canActivate: [authGuard],
        data: { permission: PERMISSIONS.order.own },
        loadComponent: () =>
          import('./features/storefront/my-orders/my-orders.component').then(
            (m) => m.MyOrdersComponent,
          ),
      },
      {
        path: 'orders/:id',
        title: 'Order',
        canActivate: [authGuard],
        data: { permission: PERMISSIONS.order.own },
        loadComponent: () =>
          import('./features/storefront/order-page/order-page.component').then(
            (m) => m.OrderPageComponent,
          ),
      },
    ],
  },
  {
    path: 'console',
    component: ShellComponent,
    canActivate: [authGuard],
    children: [
      { path: '', component: HomeComponent },
      {
        path: 'catalog',
        canActivate: [authGuard],
        data: { permission: [PERMISSIONS.catalog.create, PERMISSIONS.catalog.update] },
        loadChildren: () =>
          import('./features/catalog/catalog.routes').then((m) => m.CATALOG_ROUTES),
      },
      {
        path: 'customers',
        canActivate: [authGuard],
        data: { permission: PERMISSIONS.customer.view },
        loadChildren: () =>
          import('./features/customers/customers.routes').then((m) => m.CUSTOMERS_ROUTES),
      },
      {
        path: 'orders',
        canActivate: [authGuard],
        data: { permission: PERMISSIONS.order.view },
        loadChildren: () => import('./features/orders/orders.routes').then((m) => m.ORDERS_ROUTES),
      },
      {
        path: 'refunds',
        title: 'Failed refunds',
        canActivate: [authGuard],
        data: { permission: PERMISSIONS.payment.view },
        loadComponent: () =>
          import('./features/payments/failed-refunds/failed-refunds.component').then(
            (m) => m.FailedRefundsComponent,
          ),
      },
      {
        path: 'warehouse',
        loadChildren: () =>
          import('./features/warehouse/warehouse.routes').then((m) => m.WAREHOUSE_ROUTES),
      },
    ],
  },

  { path: 'forbidden', title: 'No access', component: ForbiddenComponent },
  { path: '**', title: 'Page not found', component: NotFoundComponent },
];
