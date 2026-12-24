import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import Keycloak from 'keycloak-js';
import { KEYCLOAK_EVENT_SIGNAL, KeycloakEventType } from 'keycloak-angular';
import { CartService } from '../cart/cart.service';
import { AuthService } from './auth.service';

describe('AuthService and the cart', () => {
  const keycloak = { login: vi.fn(), logout: vi.fn(), authenticated: false };
  const events = signal<{ type: KeycloakEventType }>({ type: KeycloakEventType.Ready });

  beforeEach(() => {
    localStorage.clear();
    vi.clearAllMocks();
    TestBed.configureTestingModule({
      providers: [
        { provide: Keycloak, useValue: keycloak },
        { provide: KEYCLOAK_EVENT_SIGNAL, useValue: events },
      ],
    });
    TestBed.inject(CartService).add('A', 5);
  });

  it('keeps the cart at sign-in', async () => {
    await TestBed.inject(AuthService).login();
    events.set({ type: KeycloakEventType.AuthSuccess });

    expect(TestBed.inject(CartService).count()).toBe(1);
  });

  it('keeps the cart when the session expires', () => {
    events.set({ type: KeycloakEventType.TokenExpired });
    events.set({ type: KeycloakEventType.AuthLogout });

    expect(TestBed.inject(CartService).count()).toBe(1);
  });

  it('empties the cart at sign-out, before leaving the page', async () => {
    keycloak.logout.mockImplementation(() => expect(localStorage.getItem('cart')).toBe('[]'));

    await TestBed.inject(AuthService).logout();

    expect(keycloak.logout).toHaveBeenCalledOnce();
    expect(TestBed.inject(CartService).count()).toBe(0);
  });

  it('forgets the order being placed at sign-out', async () => {
    localStorage.setItem('pending-order', 'some-id');

    await TestBed.inject(AuthService).logout();

    expect(localStorage.getItem('pending-order')).toBeNull();
  });
});
