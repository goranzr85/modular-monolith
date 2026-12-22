import { bootstrapApplication } from '@angular/platform-browser';
import { appConfig } from './app/app.config';
import { App } from './app/app';

// PROTOTYPE (issue #18): /prototype runs without Keycloak or the API. Never merge this branch.
if (window.location.pathname.startsWith('/prototype')) {
  void import('./app/prototype/storefront-prototype').then((m) => bootstrapApplication(m.StorefrontPrototype));
} else {
  bootstrapApplication(App, appConfig).catch((err) => console.error(err));
}
