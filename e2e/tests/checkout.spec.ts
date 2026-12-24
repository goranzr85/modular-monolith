import { expect, Page, test } from '@playwright/test';

const cartLink = (page: Page, count: number) => page.getByRole('link', { name: `Cart (${count})` });

async function addToCart(page: Page, sku: string): Promise<void> {
  await page.goto(`/products/${sku}`);
  await page.getByRole('button', { name: 'Add to cart' }).click();
}

async function fillAddress(page: Page, street: string): Promise<void> {
  await page.getByLabel('Street').fill(street);
  await page.getByLabel('City').fill('Springfield');
  await page.getByLabel('State').fill('IL');
  await page.getByLabel('ZIP code').fill('62704');
}

test('a new shopper registers from checkout and keeps the cart', async ({ page, context }) => {
  const username = `new-${Date.now()}`;

  await addToCart(page, 'MON-32');
  await page.getByRole('button', { name: 'One more' }).click();
  await addToCart(page, 'NOTE-A5');
  await expect(cartLink(page, 3)).toBeVisible();

  await cartLink(page, 3).click();
  await expect(page.getByTestId('cart').getByRole('listitem')).toHaveCount(2);
  await page.getByRole('link', { name: 'Sign in or register to check out' }).click();

  await page.getByRole('link', { name: 'Register' }).click();
  await page.locator('#username').fill(username);
  await page.locator('#password').fill('secret');
  await page.locator('#password-confirm').fill('secret');
  await page.locator('#email').fill(`${username}@example.test`);
  await page.locator('#firstName').fill('Nora');
  await page.locator('#lastName').fill('Newcomer');
  await page.locator('#kc-register-form [type=submit]').click();

  await expect(page).toHaveURL(/\/checkout$/);
  await expect(page.getByTestId('summary')).toContainText('2 × 32-inch monitor');
  await expect(cartLink(page, 3)).toBeVisible();
  await expect(page.getByLabel('First name')).toHaveValue('Nora');
  await expect(page.getByText(`${username}@example.test`)).toBeVisible();
  await expect(page.getByRole('button', { name: 'Place order' })).toBeVisible();

  await fillAddress(page, '1 First St');
  await page.getByRole('button', { name: 'Save address' }).click();
  await expect(page.getByText('Your address is saved.')).toBeVisible();

  await page.reload();
  await expect(page.getByLabel('Street')).toHaveValue('1 First St');
  await expect(cartLink(page, 3)).toBeVisible();

  const otherTab = await context.newPage();
  await otherTab.goto('/cart');
  await otherTab.getByRole('button', { name: 'Remove Dotted notebook A5' }).click();
  await expect(cartLink(page, 2)).toBeVisible();

  await page.getByRole('button', { name: 'Sign out' }).click();
  await expect(page).toHaveURL('http://localhost:4200/');
  await expect(cartLink(page, 0)).toBeVisible();
  await expect(cartLink(otherTab, 0)).toBeVisible();
});

test('an operator sees a customer, read only', async ({ page, browser }) => {
  const shopperContext = await browser.newContext();
  const shopper = await shopperContext.newPage();
  await addToCart(shopper, 'KEYB-01');
  await shopper.goto('/checkout');
  await shopper.locator('#username').fill('shopper');
  await shopper.locator('#password').fill('shopper');
  await shopper.locator('#kc-login').click();
  await expect(shopper).toHaveURL(/\/checkout$/);
  await fillAddress(shopper, '7 Shopper Ave');
  await shopper.getByRole('button', { name: 'Save address' }).click();
  await expect(shopper.getByText('Your address is saved.')).toBeVisible();
  await shopperContext.close();

  await page.goto('/console/customers');
  await page.locator('#username').fill('operator');
  await page.locator('#password').fill('operator');
  await page.locator('#kc-login').click();
  await page.getByRole('searchbox', { name: 'Search customers' }).fill('SHOPPER@example');
  await expect(page.getByRole('row')).toHaveCount(2);
  await expect(page.getByRole('link', { name: /New customer|Edit/ })).toHaveCount(0);
  await page.getByRole('link', { name: 'View' }).click();

  await expect(page.getByRole('heading', { name: 'Test Shopper' })).toBeVisible();
  await expect(page.getByText('7 Shopper Ave, Springfield, IL 62704')).toBeVisible();
});

test('an order for more than there is in stock is canceled and leaves the cart unchanged', async ({ page, browser }) => {
  await addToCart(page, 'MON-32');
  for (let i = 0; i < 3; i++) {
    await page.getByRole('button', { name: 'One more' }).click();
  }
  await addToCart(page, 'CABLE-C2');
  await expect(cartLink(page, 5)).toBeVisible();

  await page.goto('/checkout');
  await page.locator('#username').fill('shopper');
  await page.locator('#password').fill('shopper');
  await page.locator('#kc-login').click();
  await expect(page).toHaveURL(/\/checkout$/);
  await fillAddress(page, '3 Empty Shelf Rd');
  await page.getByRole('button', { name: 'Place order' }).click();

  await expect(page).toHaveURL(/\/orders\/[0-9a-f-]{36}$/);
  await expect(page.getByTestId('state')).toHaveText('Canceled');
  await expect(page.getByText('Some items were not available')).toBeVisible();
  await expect(page.getByRole('row').filter({ hasText: 'MON-32' })).toContainText('Not enough in stock');
  await expect(page.getByRole('row').filter({ hasText: 'CABLE-C2' })).not.toContainText('Not enough in stock');
  await expect(cartLink(page, 5)).toBeVisible();
  const orderId = page.url().split('/').pop()!;

  await page.getByRole('link', { name: 'Orders', exact: true }).click();
  await expect(page.getByTestId('orders').getByRole('listitem').filter({ hasText: orderId.slice(0, 8) })).toContainText('Canceled');

  const operatorContext = await browser.newContext();
  const operator = await operatorContext.newPage();
  await operator.goto('/console/orders');
  await operator.locator('#username').fill('operator');
  await operator.locator('#password').fill('operator');
  await operator.locator('#kc-login').click();
  await operator.getByRole('link', { name: orderId.slice(0, 8) }).click();
  await expect(operator.getByTestId('state')).toContainText('Out of stock');
  await expect(operator.getByText('3 Empty Shelf Rd, Springfield, IL 62704')).toBeVisible();
  await operatorContext.close();
});
