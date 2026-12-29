import { Routes } from '@angular/router';
import { OrderDetailComponent } from './order-detail/order-detail.component';
import { OrderListComponent } from './order-list/order-list.component';

export const ORDERS_ROUTES: Routes = [
  { path: '', title: 'Orders', component: OrderListComponent },
  { path: ':id', title: 'Order', component: OrderDetailComponent },
];
