import { expect, Page, test } from '@playwright/test';

async function signIn(page: Page, username: string): Promise<void> {
  await page.goto('/console');
  await page.locator('#username').fill(username);
  await page.locator('#password').fill(username);
  await page.locator('#kc-login').click();
}

test('operator signs in to the console', async ({ page }) => {
  await signIn(page, 'operator');

  await expect(page.getByRole('heading', { name: 'Welcome, Test Operator' })).toBeVisible();
  const navigation = page.getByRole('navigation');
  for (const area of ['Catalog', 'Customers', 'Orders', 'Warehouse']) {
    await expect(navigation.getByRole('link', { name: area })).toBeVisible();
  }

  const customers = page.waitForResponse(
    (response) => new URL(response.url()).pathname === '/api/customers' && response.request().method() === 'GET',
  );
  await navigation.getByRole('link', { name: 'Customers' }).click();
  expect((await customers).status()).toBe(200);
});

test('shopper sees no operator area', async ({ page }) => {
  await signIn(page, 'shopper');

  await expect(page.getByRole('heading', { name: 'Welcome, Test Shopper' })).toBeVisible();
  await expect(page.getByRole('navigation').getByRole('link')).toHaveCount(0);

  for (const area of ['catalog', 'customers', 'orders', 'warehouse']) {
    await page.goto(`/console/${area}`);
    await expect(page).toHaveURL(/\/forbidden$/);
  }
});

test('sign-out ends on the storefront', async ({ page }) => {
  await signIn(page, 'operator');

  await page.getByRole('button', { name: 'Sign out' }).click();

  await expect(page).toHaveURL('http://localhost:4200/');
  await expect(page.getByRole('button', { name: 'Sign in' })).toBeVisible();
});
