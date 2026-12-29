import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { CartService } from '../../../core/cart/cart.service';
import { CartContents } from './cart-contents';

describe('CartContents', () => {
  let cart: CartService;
  let http: HttpTestingController;

  function open(): CartContents {
    const contents = TestBed.inject(CartContents);
    TestBed.tick();
    http
      .match((request) => request.url.endsWith('/availability'))
      .forEach((request) => request.flush([]));
    return contents;
  }

  function answer(sku: string, price: number): void {
    http
      .expectOne((request) => request.url.endsWith(`/products/${sku}`))
      .flush({ sku, name: `Product ${sku}`, price, imageUrl: null, description: '', version: 1 });
  }

  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), CartContents],
    });
    cart = TestBed.inject(CartService);
    http = TestBed.inject(HttpTestingController);
  });

  it('totals quantities at the prices of the catalog and points out a changed one', () => {
    cart.add('A', 5);
    cart.add('B', 2);
    cart.setQuantity('A', 3);
    const contents = open();
    expect(contents.rows()).toBeNull();

    answer('A', 6);
    answer('B', 2);

    expect(contents.total()).toBe(20);
    expect(contents.rows()!.map((row) => row.oldPrice)).toEqual([5, null]);
    expect(cart.items().map((item) => item.price)).toEqual([6, 2]);
  });

  it('does not load the products again when only a quantity changes', () => {
    cart.add('A', 5);
    const contents = open();
    answer('A', 5);

    cart.setQuantity('A', 4);
    TestBed.tick();

    http.expectNone((request) => request.url.endsWith('/products/A'));
    expect(contents.total()).toBe(20);
  });

  it('keeps an item whose product is gone, without a price', () => {
    cart.add('A', 5);
    const contents = open();
    http
      .expectOne((request) => request.url.endsWith('/products/A'))
      .flush({}, { status: 404, statusText: 'Not Found' });

    expect(contents.hasMissingProducts()).toBe(true);
    expect(contents.total()).toBe(0);
    expect(cart.count()).toBe(1);
  });

  it('says so when the catalog cannot be read, and leaves the cart alone', () => {
    cart.add('A', 5);
    const contents = open();
    http
      .expectOne((request) => request.url.endsWith('/products/A'))
      .flush({}, { status: 500, statusText: 'Server Error' });

    expect(contents.rows()).toBeNull();
    expect(contents.errorMessage()).not.toBeNull();
    expect(cart.count()).toBe(1);
  });
});
