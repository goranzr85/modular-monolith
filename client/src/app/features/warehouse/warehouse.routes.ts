import { Routes } from '@angular/router';
import { PERMISSIONS } from '../../core/auth/permissions';
import { authGuard } from '../../core/guards/auth.guard';
import { WarehouseHomeComponent } from './warehouse-home/warehouse-home.component';
import { ReceiveStockComponent } from './receive-stock/receive-stock.component';
import { AdjustStockComponent } from './adjust-stock/adjust-stock.component';

export const WAREHOUSE_ROUTES: Routes = [
  {
    path: '',
    title: 'Warehouse',
    component: WarehouseHomeComponent,
    canActivate: [authGuard],
    data: { permission: PERMISSIONS.warehouse.view },
  },
  {
    path: 'receive',
    title: 'Receive stock',
    component: ReceiveStockComponent,
    canActivate: [authGuard],
    data: { permission: PERMISSIONS.warehouse.update },
  },
  {
    path: 'adjust',
    title: 'Adjust stock',
    component: AdjustStockComponent,
    canActivate: [authGuard],
    data: { permission: PERMISSIONS.warehouse.update },
  },
];
