/**
 * HIS-006: chuyen tab o man kham benh KHONG mat du lieu dang nhap; nut "Lưu" chung tren header.
 *
 * Chay: BASE_URL=https://his.diab.vn npx playwright test --config=e2e/api-ui.config.ts e2e/encounter-tab-keep-state.spec.ts
 */
import { test, expect } from "@playwright/test";

const DOCTOR = { email: "bacsi.test@diabtest.local", password: "admin123" };

test("Nhap benh an -> doi tab -> quay lai van con -> Luu -> reload van con", async ({ page, request }) => {
  const login = await request.post("/api/v1/auth/login", { data: DOCTOR });
  const body = await login.json();
  const token: string = body?.data?.access_token ?? body?.data?.accessToken;
  const encRes = await request.get("/api/v1/encounters?status=IN_PROGRESS&page_size=20", {
    headers: { Authorization: `Bearer ${token}` },
  });
  // Uu tien luot kham ENC_ID (neu truyen), mac dinh lay luot dang kham dau tien.
  const list: { id: string }[] = (await encRes.json()).data ?? [];
  const enc = list.find((e) => e.id === process.env.ENC_ID) ?? list[0];
  test.skip(!enc, "Khong co luot kham dang kham");

  await page.goto("/login");
  await page.getByRole("textbox", { name: "Email" }).fill(DOCTOR.email);
  await page.getByRole("textbox", { name: "Mật khẩu" }).fill(DOCTOR.password);
  await page.getByRole("button", { name: "Đăng nhập", exact: true }).click();
  await page.waitForURL(/\/(encounters|dashboard|reception)/);

  // Tat tour gioi thieu lan dau (popup che nut tren header)
  await page.evaluate(() => {
    const raw = localStorage.getItem("auth-store");
    const uid = raw ? JSON.parse(raw)?.state?.user?.id : undefined;
    if (uid) {
      localStorage.setItem(`tour-onboarding-seen:${uid}`, "1");
      localStorage.setItem(`tour-seen:/encounters/[id]:${uid}`, "1");
    }
  });
  await page.goto(`/encounters/${enc.id}?tab=emr`);
  const tourClose = page.getByRole("dialog").getByRole("button", { name: /Đóng|×/ });
  if (await tourClose.isVisible().catch(() => false)) await tourClose.click();
  const editor = page.locator(".ProseMirror").first();
  await expect(editor).toBeVisible();
  const marker = `HIS006 ghi chu ${Date.now()}`;
  await editor.click();
  await page.keyboard.press("Control+End");
  await page.keyboard.press("Enter");
  await page.keyboard.type(marker);

  // Doi sang tab Don thuoc roi quay lai
  await page.getByRole("tab", { name: /Đơn thuốc/ }).click();
  await expect(page.getByRole("tabpanel", { name: /Đơn thuốc/ })).toBeVisible();
  await page.getByRole("tab", { name: /Bệnh án/ }).click();
  await expect(page.locator(".ProseMirror").first()).toContainText(marker);

  // Nut Luu chung tren header
  const save = page.getByTestId("encounter-save-all");
  await expect(save).toBeVisible();
  await save.click();
  await expect(page.getByText(/Đã lưu: .*Bệnh án/)).toBeVisible();
  await page.reload();
  await expect(page.locator(".ProseMirror").first()).toContainText(marker);
});
