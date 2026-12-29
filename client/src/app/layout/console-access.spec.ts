import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Title } from '@angular/platform-browser';
import { Router, TitleStrategy, provideRouter, withComponentInputBinding } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import Keycloak from 'keycloak-js';
import { KEYCLOAK_EVENT_SIGNAL, KeycloakEventType } from 'keycloak-angular';
import { environment } from '../../environments/environment';
import { routes } from '../app.routes';
import { AppTitleStrategy } from '../core/services/app-title.strategy';

describe('Access to the console', () => {
  async function open(url: string, ...roles: string[]) {
    const resourceAccess = { [environment.keycloak.clientId]: { roles } };

    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter(routes, withComponentInputBinding()),
        { provide: TitleStrategy, useExisting: AppTitleStrategy },
        {
          provide: Keycloak,
          useValue: {
            init: () => Promise.resolve(true),
            authenticated: true,
            resourceAccess,
            tokenParsed: { resource_access: resourceAccess },
          },
        },
        {
          provide: KEYCLOAK_EVENT_SIGNAL,
          useValue: signal({ type: KeycloakEventType.Ready }),
        },
      ],
    });

    const harness = await RouterTestingHarness.create(url);
    const page = harness.fixture.nativeElement as HTMLElement;

    return { harness, page, url: () => TestBed.inject(Router).url };
  }

  it('offers failed refunds to someone who may only view payments', async () => {
    const { page } = await open('/console', 'payment:view');

    expect(page.querySelector('nav a[href="/console/refunds"]')).not.toBeNull();
    expect(page.querySelector('main a[href="/console/refunds"]')).not.toBeNull();
    expect(page.textContent).not.toContain("doesn't have access to any area");
  });

  it('links the storefront to the console for someone who may only view payments', async () => {
    const { page } = await open('/', 'payment:view');

    expect(page.querySelector('a[href="/console"]')).not.toBeNull();
  });

  it('does not link a shopper to the console', async () => {
    const { page } = await open('/', 'customer:own', 'order:own', 'payment:own');

    expect(page.querySelector('a[href="/console"]')).toBeNull();
  });

  it.each([
    { roles: ['warehouse:view'], links: 0 },
    { roles: ['warehouse:view', 'warehouse:update'], links: 2 },
  ])('shows the stock and $links ways to change it to $roles', async ({ roles, links }) => {
    const { harness, page, url } = await open('/console/warehouse', ...roles);
    TestBed.inject(HttpTestingController)
      .expectOne((request) => request.url.endsWith('/stock'))
      .flush({
        items: [{ sku: 'A', name: 'Lamp', onHand: 3, reserved: 1, available: 2 }],
        page: 1,
        pageSize: 20,
        totalCount: 1,
      });
    await harness.fixture.whenStable();

    expect(url()).toBe('/console/warehouse');
    expect(page.textContent).toContain('Lamp');
    expect(page.querySelectorAll('td a')).toHaveLength(links);
  });

  it.each([
    { path: '/console/warehouse', role: 'warehouse:update' },
    { path: '/console/warehouse/receive', role: 'warehouse:view' },
    { path: '/console/warehouse/adjust', role: 'warehouse:view' },
  ])('refuses $path to someone with only $role', async ({ path, role }) => {
    const { url } = await open(path, role);

    expect(url()).toBe('/forbidden');
  });

  it.each([
    { path: '/cart', title: 'Cart – Modular Shop' },
    { path: '/console', title: 'Operator Console' },
    { path: '/console/refunds', title: 'Failed refunds – Operator Console' },
    { path: '/console/warehouse/receive', title: 'Receive stock – Operator Console' },
    { path: '/consoles', title: 'Page not found – Modular Shop' },
  ])('names the page at $path', async ({ path, title }) => {
    await open(path, 'payment:view', 'warehouse:update');

    expect(TestBed.inject(Title).getTitle()).toBe(title);
  });
});
