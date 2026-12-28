import { expect, Page, test } from '@playwright/test';

async function signIn(page: Page, username: string): Promise<void> {
  await page.locator('#username').fill(username);
  await page.locator('#password').fill(username);
  await page.locator('#kc-login').click();
}

test('an order is bought, paid and shipped', async ({ page, browser }) => {
  await page.goto('/products/LAMP-01');
  await page.getByRole('button', { name: 'Add to cart' }).click();
  await page.goto('/checkout');
  await signIn(page, 'shopper');
  await expect(page).toHaveURL(/\/checkout$/);
  await page.getByLabel('Street').fill('8 Parcel Way');
  await page.getByLabel('City').fill('Springfield');
  await page.getByLabel('State').fill('IL');
  await page.getByLabel('ZIP code').fill('62704');
  await page.getByRole('button', { name: 'Place order' }).click();
  await expect(page).toHaveURL(/\/orders\/[0-9a-f-]{36}$/);
  const orderId = page.url().split('/').pop()!;
  await page.getByRole('button', { name: 'Pay', exact: true }).click();
  await expect(page.getByTestId('state')).toHaveText('Paid');

  const operatorContext = await browser.newContext();
  const operator = await operatorContext.newPage();
  await operator.goto('/console');
  await signIn(operator, 'operator');
  await operator.getByRole('navigation').getByRole('link', { name: 'Orders', exact: true }).click();
  await expect(operator.getByLabel('Order state')).toHaveValue('Paid');
  await operator.getByRole('link', { name: orderId.slice(0, 8) }).click();
  await expect(operator.getByText('8 Parcel Way, Springfield, IL 62704')).toBeVisible();
  await operator.getByRole('button', { name: 'Confirm shipment' }).click();
  await expect(operator.getByTestId('state')).toHaveText('Shipped');
  await expect(operator.getByRole('button', { name: 'Cancel and refund' })).toHaveCount(0);
  await operator.getByRole('link', { name: '← Orders' }).click();
  await expect(operator.getByLabel('Order state')).toHaveValue('Paid');
  await expect(operator.getByRole('link', { name: orderId.slice(0, 8) })).toHaveCount(0);
  await operatorContext.close();

  await page.reload();
  await expect(page.getByTestId('state')).toHaveText('Shipped');
  await expect(page.getByText('Your order is on its way.')).toBeVisible();
});
