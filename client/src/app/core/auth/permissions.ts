/**
 * Mirrors the backend's per-module Authorization/Permissions.cs files exactly
 * (there is no single UserPolicyConstants.cs on the backend — see docs/frontend-prd.md §3.1).
 * These are also the literal Keycloak client-role names expected under the
 * `eshop-public` client's resource_access claim.
 */
export const PERMISSIONS = {
  catalog: {
    view: 'catalog:view',
    create: 'catalog:create',
    update: 'catalog:update',
    delete: 'catalog:delete',
  },
  customer: {
    view: 'customer:view',
    own: 'customer:own',
  },
  order: {
    view: 'order:view',
    ship: 'order:ship',
    cancel: 'order:cancel',
    own: 'order:own',
  },
  payment: {
    view: 'payment:view',
    own: 'payment:own',
  },
  warehouse: {
    view: 'warehouse:view',
    create: 'warehouse:create',
    update: 'warehouse:update',
    delete: 'warehouse:delete',
  },
} as const;

export type Permission =
  (typeof PERMISSIONS)[keyof typeof PERMISSIONS][keyof (typeof PERMISSIONS)[keyof typeof PERMISSIONS]];
