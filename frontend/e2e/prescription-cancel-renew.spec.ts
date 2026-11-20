/**
 * Hoi quy: bac si KE DUOC DON MOI sau khi huy don (lot khám "Thi test" bi ket).
 *
 * Nguyen nhan goc (ban cu): tab Don thuoc lay page_size=1 -> data[0] la don DA HUY moi nhat,
 * form mo lai don da huy, khong co nut "Ke don moi". Backend KHONG chan tao don thu 2.
 *
 * Chay: BASE_URL=https://his.diab.vn npx playwright test --config=e2e/api-ui.config.ts e2e/prescription-cancel-renew.spec.ts
 */
import { test, expect, type APIRequestContext } from "@playwright/test";

const DOCTOR = { email: "bacsi.test@diabtest.local", password: "admin123" };

async function login(request: APIRequestContext) {
  const res = await request.post("/api/v1/auth/login", { data: DOCTOR });
  expect(res.ok(), "dang nhap bac si test").toBeTruthy();
  const body = await res.json();
  const token: string = body?.data?.access_token ?? body?.data?.accessToken ?? body?.access_token;
  expect(token, "co access token").toBeTruthy();
  return { Authorization: `Bearer ${token}` };
}

test("API: huy don roi tao don moi trong cung luot kham", async ({ request }) => {
  const headers = await login(request);

  const encRes = await request.get("/api/v1/encounters?status=IN_PROGRESS&page_size=20", { headers });
  expect(encRes.ok()).toBeTruthy();
  const enc = (await encRes.json()).data?.[0];
  test.skip(!enc, "Khong co luot kham dang kham de test");

  const create = () =>
    request.post("/api/v1/prescriptions", {
      headers,
      data: { encounter_id: enc.id, patient_id: enc.patient_id, note: "e2e HIS don huy" },
    });

  const first = await create();
  expect(first.status(), await first.text()).toBeLessThan(300);
  const firstId = (await first.json()).data.id;

  const cancel = await request.post(`/api/v1/prescriptions/${firstId}/cancel`, {
    headers,
    data: { reason: "Bác sĩ hủy đơn" },
  });
  expect(cancel.status(), await cancel.text()).toBeLessThan(300);

  const second = await create();
  expect(second.status(), "tao don moi sau khi huy khong bi chan").toBeLessThan(300);
  const secondId = (await second.json()).data.id;
  expect(secondId).not.toBe(firstId);

  const list = await request.get(`/api/v1/prescriptions?encounter_id=${enc.id}&page_size=50`, { headers });
  const rows: { id: string; status: string }[] = (await list.json()).data;
  expect(rows.find((r) => r.id === firstId)?.status).toBe("CANCELLED");
  expect(rows.find((r) => r.id === secondId)?.status).toBe("DRAFT");

  // Don dep: huy luon don nhap vua tao de khong de rac.
  await request.post(`/api/v1/prescriptions/${secondId}/cancel`, { headers, data: { reason: "Dọn dữ liệu e2e" } });
});

test("UI: chi con don da huy -> hien 'Kê đơn mới' va lich su don huy", async ({ page, request }) => {
  const headers = await login(request);
  const encRes = await request.get("/api/v1/encounters?status=IN_PROGRESS&page_size=20", { headers });
  const encs: { id: string; patient_id: string }[] = (await encRes.json()).data ?? [];
  test.skip(encs.length === 0, "Khong co luot kham dang kham");
  const enc = encs[0];

  // Dam bao luot kham chi con don da huy.
  const list = await request.get(`/api/v1/prescriptions?encounter_id=${enc.id}&page_size=50`, { headers });
  for (const p of (await list.json()).data as { id: string; status: string }[]) {
    if (p.status !== "CANCELLED")
      await request.post(`/api/v1/prescriptions/${p.id}/cancel`, { headers, data: { reason: "Chuẩn bị e2e" } });
  }
  const c = await request.post("/api/v1/prescriptions", {
    headers,
    data: { encounter_id: enc.id, patient_id: enc.patient_id },
  });
  const cid = (await c.json()).data.id;
  await request.post(`/api/v1/prescriptions/${cid}/cancel`, { headers, data: { reason: "Bác sĩ hủy đơn" } });

  await page.goto("/login");
  await page.getByRole("textbox", { name: "Email" }).fill(DOCTOR.email);
  await page.getByRole("textbox", { name: "Mật khẩu" }).fill(DOCTOR.password);
  await page.getByRole("button", { name: "Đăng nhập", exact: true }).click();
  await page.waitForURL(/\/(encounters|dashboard|reception)/);

  await page.goto(`/encounters/${enc.id}?tab=prescription`);
  await expect(page.getByTestId("cancelled-prescriptions")).toBeVisible();
  const btn = page.getByTestId("new-prescription-btn");
  await expect(btn).toBeVisible();
  await btn.click();
  await expect(page.getByText("Nháp").first()).toBeVisible();
});
