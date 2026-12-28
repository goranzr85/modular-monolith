import { expect, Page, test } from '@playwright/test';
import { emailText } from './mailpit';

async function signIn(page: Page, username: string): Promise<void> {
  await page.locator('#username').fill(username);
  await page.locator('#password').fill(username);
  await page.locator('#kc-login').click();
}

test('a paid and shipped order sends both emails', async ({ page, browser, request }) => {
  await page.goto('/products/LAMP-01');
  await page.getByRole('button', { name: 'Add to cart' }).click();
  await page.goto('/checkout');
  await signIn(page, 'shopper');
  await expect(page).toHaveURL(/\/checkout$/);
  await page.getByLabel('Street').fill('9 Letter Lane');
  await page.getByLabel('City').fill('Springfield');
  await page.getByLabel('State').fill('IL');
  await page.getByLabel('ZIP code').fill('62704');
  await page.getByRole('button', { name: 'Place order' }).click();
  await expect(page).toHaveURL(/\/orders\/[0-9a-f-]{36}$/);
  const orderId = page.url().split('/').pop()!;
  const number = orderId.slice(0, 8);
  await page.getByRole('button', { name: 'Pay', exact: true }).click();
  await expect(page.getByTestId('state')).toHaveText('Paid');

  const confirmation = await emailText(request, `Order ${number} is confirmed`);
  expect(confirmation).toContain('9 Letter Lane');
  const link = confirmation.match(/http\S+\/orders\/\S+/)![0];

  const operatorContext = await browser.newContext();
  const operator = await operatorContext.newPage();
  await operator.goto(`/console/orders/${orderId}`);
  await signIn(operator, 'operator');
  await operator.getByRole('button', { name: 'Confirm shipment' }).click();
  await expect(operator.getByTestId('state')).toHaveText('Shipped');
  await operatorContext.close();

  expect(await emailText(request, `Order ${number} has shipped`)).toContain('9 Letter Lane');
  await page.goto(link);
  await expect(page).toHaveURL(new RegExp(`/orders/${orderId}$`));
  await expect(page.getByTestId('state')).toHaveText('Shipped');
});
