// PROTOTYPE, throwaway. In-memory stand-in for the API with the delays and outcomes the real system will have.
import { computed, effect, signal } from '@angular/core';

export type Stock = 'In stock' | 'Only a few left' | 'Out of stock';
export interface Product { sku: string; name: string; text: string; price: number; stock: Stock; left: number; hue: number; }
export type OrderState = 'Placed' | 'AwaitingPayment' | 'Paid' | 'Shipped' | 'Canceled';
export interface Line { sku: string; quantity: number; seenPrice: number; }
export interface Order {
  id: string; lines: { sku: string; name: string; price: number; quantity: number }[]; total: number;
  state: OrderState; reason?: string; missing?: string[]; deadline?: number; confirming?: boolean;
  declined?: boolean; refund?: 'Pending' | 'Completed'; slow?: boolean; log: string[];
}
export type Screen = 'list' | 'product' | 'cart' | 'checkout' | 'order' | 'console';
export type Scenario = 'normal' | 'out-of-stock' | 'price-change' | 'slow';

const P = (sku: string, name: string, price: number, left: number, hue: number, text: string): Product => ({
  sku, name, price, left, hue, text, stock: left === 0 ? 'Out of stock' : left <= 5 ? 'Only a few left' : 'In stock',
});
const KEY = 'PROTOTYPE-wipe-me-cart';
const wait = (ms: number) => new Promise((r) => setTimeout(r, ms));

export class Shop {
  products = signal<Product[]>([
    P('MUG-001', 'Stoneware mug', 14.5, 40, 25, 'Holds 350 ml. Dishwasher safe.'),
    P('LAMP-002', 'Desk lamp', 59, 12, 48, 'Dimmable, with a weighted base.'),
    P('NOTE-003', 'Dotted notebook', 9.9, 3, 200, '160 pages that lie flat.'),
    P('BAG-004', 'Canvas tote bag', 24, 80, 95, 'Heavy cotton with an inner pocket.'),
    P('PEN-005', 'Brass pen', 32, 0, 60, 'Takes standard refills.'),
    P('CLOCK-006', 'Wall clock', 45, 9, 340, 'Silent movement, 25 cm across.'),
    P('TRAY-007', 'Oak tray', 38, 5, 30, 'Oiled oak with raised edges.'),
    P('BLANKET-008', 'Wool blanket', 89, 21, 260, '130 by 180 cm, woven wool.'),
  ]);
  search = signal('');
  found = computed(() => this.products().filter((p) => p.name.toLowerCase().includes(this.search().trim().toLowerCase())));
  cart = signal<Line[]>(JSON.parse(localStorage.getItem(KEY) ?? '[]'));
  count = computed(() => this.cart().reduce((n, l) => n + l.quantity, 0));
  rows = computed(() => this.cart().map((l) => ({ ...l, product: this.bySku(l.sku) })));
  total = computed(() => this.rows().reduce((n, r) => n + r.product.price * r.quantity, 0));
  priceChanged = computed(() => this.rows().some((r) => r.seenPrice !== r.product.price));
  screen = signal<Screen>('list');
  sku = signal('MUG-001');
  product = computed(() => this.bySku(this.sku()));
  signedIn = signal(false);
  operator = signal(false);
  scenario = signal<Scenario>('normal');
  order = signal<Order | null>(null);
  now = signal(Date.now());
  busy = signal(false);
  address = { recipient: 'Ana Petrov', street: '12 Mill Lane', city: 'Springfield', state: 'IL', zip: '62704' };

  constructor() {
    addEventListener('storage', (e) => { if (e.key === KEY && e.newValue) this.cart.set(JSON.parse(e.newValue)); });
    setInterval(() => this.now.set(Date.now()), 1000);
  }
  /** Called from the root component, because effect() needs an injection context. */
  persist() { effect(() => localStorage.setItem(KEY, JSON.stringify(this.cart()))); }
  bySku = (sku: string) => this.products().find((p) => p.sku === sku)!;
  go(s: Screen, sku?: string) { if (sku) this.sku.set(sku); this.screen.set(s); scrollTo(0, 0); }
  quantity = (sku: string) => this.cart().find((l) => l.sku === sku)?.quantity ?? 0;
  set(sku: string, quantity: number) {
    const rest = this.cart().filter((l) => l.sku !== sku);
    const at = this.cart().findIndex((l) => l.sku === sku);
    if (quantity < 1) return this.cart.set(rest);
    const line = { sku, quantity: Math.min(quantity, 99), seenPrice: this.bySku(sku).price };
    this.cart.set(at < 0 ? [...rest, line] : this.cart().map((l) => (l.sku === sku ? { ...l, quantity: line.quantity } : l)));
  }
  add = (sku: string) => this.set(sku, this.quantity(sku) + 1);
  signIn() { this.signedIn.set(true); }
  signOut() { this.signedIn.set(false); this.operator.set(false); this.cart.set([]); this.go('list'); }

  async place() {
    if (this.scenario() === 'price-change' && !this.priceChanged()) {
      const first = this.cart()[0].sku;
      this.products.update((ps) => ps.map((p) => (p.sku === first ? { ...p, price: p.price + 3 } : p)));
      return; // the API answers 409 with the new prices, nothing was placed
    }
    const lines = this.rows().map((r) => ({ sku: r.sku, name: r.product.name, price: r.product.price, quantity: r.quantity }));
    this.order.set({ id: crypto.randomUUID(), lines, total: this.total(), state: 'Placed', log: ['Placed'] });
    this.go('order');
    if (this.scenario() === 'slow') { await wait(5000); this.patch({ slow: true }); await wait(5000); }
    else await wait(1800);
    if (this.order()?.state !== 'Placed') return;
    const missing = lines.filter((l) => this.scenario() === 'out-of-stock' || l.quantity > this.bySku(l.sku).left).map((l) => l.name);
    if (missing.length) return this.patch({ state: 'Canceled', reason: 'Out of stock', missing, slow: false }, 'Canceled');
    this.cart.set([]); // only now: an order that fails for stock must leave the cart alone
    this.patch({ state: 'AwaitingPayment', deadline: Date.now() + 30 * 60_000, slow: false }, 'Stock reserved');
  }
  async pay(ok: boolean) {
    if (!ok) return this.patch({ declined: true });
    this.patch({ declined: false, confirming: true });
    await wait(this.scenario() === 'slow' ? 8000 : 2200);
    this.patch({ confirming: false, state: 'Paid' }, 'Paid');
  }
  ship() { this.patch({ state: 'Shipped' }, 'Shipped'); }
  async cancel(reason: string) {
    const paid = this.order()?.state === 'Paid';
    this.patch({ state: 'Canceled', reason, refund: paid ? 'Pending' : undefined }, 'Canceled');
    if (paid) { await wait(3000); this.patch({ refund: 'Completed' }, 'Refunded'); }
  }
  left = computed(() => {
    const ms = Math.max(0, (this.order()?.deadline ?? 0) - this.now());
    return `${Math.floor(ms / 60000)}:${String(Math.floor(ms / 1000) % 60).padStart(2, '0')}`;
  });
  private patch(p: Partial<Order>, log?: string) {
    this.order.update((o) => (o ? { ...o, ...p, log: log ? [...o.log, log] : o.log } : o));
  }
}
export const shop = new Shop();
