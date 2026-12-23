import { expect, Page, test } from '@playwright/test';

async function signInToConsole(page: Page): Promise<void> {
  await page.goto('/console');
  await page.locator('#username').fill('operator');
  await page.locator('#password').fill('operator');
  await page.locator('#kc-login').click();
  await expect(page.getByRole('heading', { name: 'Welcome, Test Operator' })).toBeVisible();
}

const cards = (page: Page) => page.getByTestId('products').getByRole('listitem');

test('a shopper browses the seeded products without signing in', async ({ page }) => {
  await page.goto('/');

  await expect(cards(page)).toHaveCount(20);
  await expect(cards(page).locator('img')).toHaveCount(20);
  await expect(cards(page).getByText(/^(In stock|Only a few left|Out of stock)$/)).toHaveCount(20);
  await expect(page.getByRole('button', { name: 'Sign in' })).toBeVisible();

  await page.getByRole('button', { name: 'Next page' }).click();
  await expect(cards(page)).toHaveCount(4);

  await page.getByRole('searchbox', { name: 'Search products' }).fill('mon-32');
  await page.getByRole('button', { name: 'Search' }).click();
  await expect(cards(page)).toHaveCount(1);
  await cards(page).getByRole('link').click();

  await expect(page).toHaveURL(/\/products\/MON-32$/);
  await expect(page.getByRole('heading', { name: '32-inch monitor' })).toBeVisible();
  await expect(page.getByText('Only a few left')).toBeVisible();
  await expect.poll(() => page.locator('article img').evaluate((img: HTMLImageElement) => img.naturalWidth)).toBeGreaterThan(0);
});

test('the storefront works without Keycloak and without stock labels', async ({ page }) => {
  await page.route(/localhost:8080/, (route) => route.abort());
  await page.route(/\/api\/availability/, (route) => route.abort());

  await page.goto('/');

  await expect(cards(page)).toHaveCount(20, { timeout: 5_000 });
  await expect(page.getByText(/In stock|Out of stock/)).toHaveCount(0);
});

test('a second operator who read the old version is told to load it again', async ({ page, context }) => {
  await signInToConsole(page);
  await page.goto('/console/catalog/edit/NOTE-A5');
  const second = await context.newPage();
  await second.goto('/console/catalog/edit/NOTE-A5');

  await expect(page.getByLabel('Name')).toHaveValue('Dotted notebook A5');
  await expect(second.getByLabel('Name')).toHaveValue('Dotted notebook A5');

  await page.getByLabel('Price').fill('9.25');
  await page.getByRole('button', { name: 'Save changes' }).click();
  await expect(page).toHaveURL(/\/console\/catalog$/);

  await second.getByLabel('Price').fill('7');
  await second.getByRole('button', { name: 'Save changes' }).click();
  await expect(second.getByText('was changed by somebody else')).toBeVisible();

  await second.getByRole('button', { name: 'Load again' }).click();
  await expect(second.getByLabel('Price')).toHaveValue('9.25');
});

test('a new product appears in the storefront', async ({ page }) => {
  await signInToConsole(page);
  await page.goto('/console/catalog/create');

  const picture = await page.screenshot({ clip: { x: 0, y: 0, width: 64, height: 64 } });
  await page.getByLabel('SKU').fill('E2E-NEW');
  await page.getByLabel('Name').fill('Brand new gadget');
  await page.getByLabel('Description').fill('Added by the end-to-end test.');
  await page.getByLabel('Price').fill('15.50');
  await page.getByLabel(/^Image/).setInputFiles({ name: 'gadget.png', mimeType: 'image/png', buffer: picture });
  await page.getByRole('button', { name: 'Create product' }).click();
  await expect(page).toHaveURL(/\/console\/catalog$/);

  await page.goto('/?search=E2E-NEW');

  await expect(cards(page)).toHaveCount(1);
  await expect(cards(page)).toContainText('Brand new gadget');
  await expect(cards(page)).toContainText('$15.50');
  await expect(cards(page).locator('img')).toBeVisible();

  const row = page.getByRole('row').filter({ hasText: 'E2E-NEW' });
  await expect(async () => {
    await page.goto('/console/warehouse');
    await page.getByRole('searchbox', { name: 'Search stock' }).fill('E2E-NEW');
    await expect(row).toContainText('Brand new gadget', { timeout: 2_000 });
  }).toPass({ timeout: 20_000 });
  await row.getByRole('link', { name: 'Receive' }).click();
  await page.getByLabel('Quantity received').fill('8');
  await page.getByRole('button', { name: 'Receive' }).click();
  await expect(page.getByText('Received 8 of E2E-NEW.')).toBeVisible();

  await page.goto('/products/E2E-NEW');
  await expect(page.getByText('In stock')).toBeVisible();
});
