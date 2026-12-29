import { test, expect } from '@playwright/test';
import { registerAdmin, setAuthInBrowser, uniqueEmail } from './helpers';

const API = 'http://localhost:5260/api';

/** yyyy-MM-dd, local time, as the date input uses. */
function day(daysAgo: number): string {
  const d = new Date();
  d.setDate(d.getDate() - daysAgo);
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
}

test('admin can record and correct the day a piece sold', async ({ page }, info) => {
  const email = uniqueEmail(`sale-date-${info.project.name}`);
  const token = await registerAdmin(page, email);
  const headers = { Authorization: `Bearer ${token}` };
  const name = `Sale Date Dress ${info.project.name} ${Date.now()}`;
  const created = await page.request.post(`${API}/products`, {
    headers,
    data: {
      name, description: 'Sale date test', price: 60, era: '1970s', category: '70s', size: '10',
      condition: 'good', imageUrl: 'https://placehold.co/400x500', inStock: true,
    },
  });
  expect(created.status()).toBe(201);
  const { id } = await created.json();

  await setAuthInBrowser(page, token, email, 'Test', 'User', 'Admin');
  await page.goto('/admin');
  const row = page.locator('.admin__card', { hasText: name });
  const form = page.getByRole('dialog', { name: 'Edit Product' });
  const saleDate = form.getByLabel(/^Sale Date/);
  const save = async () => {
    const saved = page.waitForResponse((r) => r.url().endsWith(`/products/${id}`) && r.request().method() === 'PUT');
    await form.locator('button[type="submit"]').click();
    expect((await saved).status()).toBe(200);
    await expect(form).toBeHidden();
  };

  // Only a sold piece has a sale date; choosing Sold suggests today.
  await row.getByRole('button', { name: /edit/i }).click();
  await expect(saleDate).toBeHidden();
  await form.getByLabel('Status').selectOption('sold');
  await expect(saleDate).toHaveValue(day(0));
  await saleDate.fill(day(5));
  await save();

  // It's there when the piece is opened again, and can be corrected.
  await row.getByRole('button', { name: /edit/i }).click();
  await expect(saleDate).toHaveValue(day(5));
  await saleDate.scrollIntoViewIfNeeded();
  await page.screenshot({ path: info.outputPath('sale-date.png') });
  await saleDate.fill(day(9));
  await save();

  const ledger = await (await page.request.get(`${API}/finance`, { headers })).json();
  const sales = ledger.filter((t: { reference: string; category: string }) => t.reference === id && t.category === 'Sales');
  expect(sales).toHaveLength(1);
  expect(sales[0].date.slice(0, 10)).toBe(day(9));
});
