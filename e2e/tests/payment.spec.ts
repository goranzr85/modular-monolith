import { expect, Page, test } from '@playwright/test';

async function signIn(page: Page, username: string): Promise<void> {
  await page.locator('#username').fill(username);
  await page.locator('#password').fill(username);
  await page.locator('#kc-login').click();
}

test('an order is declined, paid, canceled and refunded', async ({ page, browser }) => {
  await page.goto('/products/KEYB-01');
  await page.getByRole('button', { name: 'Add to cart' }).click();
  await page.goto('/checkout');
  await signIn(page, 'shopper');
  await expect(page).toHaveURL(/\/checkout$/);
  await page.getByLabel('Street').fill('5 Refund Rd');
  await page.getByLabel('City').fill('Springfield');
  await page.getByLabel('State').fill('IL');
  await page.getByLabel('ZIP code').fill('62704');
  await page.getByRole('button', { name: 'Place order' }).click();
  await expect(page).toHaveURL(/\/orders\/[0-9a-f-]{36}$/);
  const orderId = page.url().split('/').pop()!;

  await page.getByRole('button', { name: 'Decline' }).click();
  await expect(page.getByText('Your card was declined.')).toBeVisible();
  await expect(page.getByTestId('state')).toHaveText('Awaiting payment');

  await page.getByRole('button', { name: 'Pay', exact: true }).click();
  await expect(page.getByTestId('state')).toHaveText('Paid');
  await expect(page.getByRole('button', { name: 'Pay', exact: true })).toHaveCount(0);

  const operatorContext = await browser.newContext();
  const operator = await operatorContext.newPage();
  await operator.goto(`/console/orders/${orderId}`);
  await signIn(operator, 'operator');
  await expect(operator.getByTestId('payment')).toContainText('Paid');
  await operator.getByRole('button', { name: 'Cancel and refund' }).click();
  await operator.getByRole('button', { name: 'Yes, cancel and refund' }).click();
  await expect(operator.getByTestId('state')).toContainText('Canceled by an operator');
  await expect(operator.getByTestId('refund')).toContainText('Completed');

  await operator.getByRole('link', { name: 'Failed refunds' }).click();
  await expect(operator.getByText('No refund has failed.')).toBeVisible();
  await operatorContext.close();

  await page.reload();
  await expect(page.getByTestId('state')).toHaveText('Canceled');
  await expect(page.getByTestId('payment')).toHaveText('The full amount was refunded.');
});
