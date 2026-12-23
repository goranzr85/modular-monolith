import { Injectable, inject } from '@angular/core';
import Keycloak from 'keycloak-js';

@Injectable({ providedIn: 'root' })
export class KeycloakSession {
  private readonly keycloak = inject(Keycloak);
  private initialization?: Promise<void>;

  ready(): Promise<void> {
    this.initialization ??= this.keycloak
      .init({
        onLoad: 'check-sso',
        pkceMethod: 'S256',
        silentCheckSsoRedirectUri: window.location.origin + '/silent-check-sso.html',
        checkLoginIframe: false,
      })
      .then(
        () => undefined,
        (error) => console.error('Keycloak initialization failed', error),
      );

    return this.initialization;
  }

  start(): Promise<void> | void {
    const ready = this.ready();
    const returningFromSignIn = /[#&?]state=/.test(window.location.href);

    return returningFromSignIn ? ready : undefined;
  }
}
