import { APIRequestContext, expect } from '@playwright/test';

const API = 'http://localhost:8026/api/v1';

export async function emailText(request: APIRequestContext, subject: string): Promise<string> {
  let ids: string[] = [];

  await expect
    .poll(async () => {
      const found = await request.get(`${API}/search`, { params: { query: `subject:"${subject}"` } });
      ids = (await found.json()).messages.map((message: { ID: string }) => message.ID);
      return ids.length;
    })
    .toBe(1);

  return (await (await request.get(`${API}/message/${ids[0]}`)).json()).Text;
}
