import { Params } from '@angular/router';
import { PERMISSIONS } from '../core/auth/permissions';
import { ORDERS_TO_SHIP } from '../features/orders/data/orders.models';

export interface ConsoleArea {
  title: string;
  description: string;
  path: string;
  queryParams?: Params;
  permissions: readonly string[];
}

export const FAILED_REFUNDS_PATH = '/console/refunds';

export const CONSOLE_AREAS: readonly ConsoleArea[] = [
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
    title: 'Failed refunds',
    description: 'Settle the refunds that did not go through.',
    path: FAILED_REFUNDS_PATH,
    permissions: [PERMISSIONS.payment.view],
  },
  {
    title: 'Warehouse',
    description: 'Look up, receive and adjust stock on hand.',
    path: '/console/warehouse',
    permissions: [PERMISSIONS.warehouse.view],
  },
];

export const CONSOLE_PERMISSIONS: readonly string[] = CONSOLE_AREAS.flatMap(
  (area) => area.permissions,
);
