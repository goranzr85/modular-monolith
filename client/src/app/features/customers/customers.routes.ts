import { Routes } from '@angular/router';
import { CustomerDetailComponent } from './customer-detail/customer-detail.component';
import { CustomerListComponent } from './customer-list/customer-list.component';

export const CUSTOMERS_ROUTES: Routes = [
  { path: '', title: 'Customers', component: CustomerListComponent },
  { path: ':id', title: 'Customer', component: CustomerDetailComponent },
];
