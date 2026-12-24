import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import Keycloak from 'keycloak-js';
import { KeycloakSession } from '../auth/keycloak-session.service';
import { environment } from '../../../environments/environment';

/**
 * Route data contract:
 *   { permission: 'catalog:create' }              — single permission required
 *   { permission: ['catalog:create', 'catalog:update'] } — any one of these required
 * Omit `permission` entirely for "just needs to be signed in".
 */
export const authGuard: CanActivateFn = async (route, state) => {
  const keycloak = inject(Keycloak);
  const router = inject(Router);
  const session = inject(KeycloakSession);

  await session.ready();

  if (!keycloak.authenticated) {
    await keycloak.login({ redirectUri: window.location.origin + state.url });
    return false;
  }

  const required = route.data?.['permission'] as string | string[] | undefined;
  if (!required) {
    return true;
  }

  const requiredList = Array.isArray(required) ? required : [required];
  const granted = keycloak.resourceAccess?.[environment.keycloak.clientId]?.roles ?? [];

  return requiredList.some((p) => granted.includes(p)) || router.parseUrl('/forbidden');
};
