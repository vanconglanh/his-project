/**
 * HIS-006: chuyen tab o man kham benh KHONG mat du lieu dang nhap; benh an (mau ngoai tru) tu luu, khong co nut Luu.
 *
 * Chay: BASE_URL=https://his.diab.vn npx playwright test --config=e2e/api-ui.config.ts e2e/encounter-tab-keep-state.spec.ts
 */
import { test, expect } from "@playwright/test";

const DOCTOR = { email: "bacsi.test@diabtest.local", password: "admin123" };

test("Nhap benh an -> doi tab -> quay lai van con -> tu luu -> reload van con", async ({ page, request }) => {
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
  const field = page.locator("#emr-field-qua_trinh_benh_ly");
  test.skip(!(await field.isVisible({ timeout: 15_000 }).catch(() => false)) || (await field.isDisabled()), "Luot kham khong dung mau ngoai tru hoac chi doc");
  const marker = `HIS006 ghi chu ${Date.now()}`;
  await field.fill(marker);

  // Doi sang tab Xu tri thuoc roi quay lai
  await page.getByRole("tab", { name: /Xử trí thuốc/ }).click();
  await expect(page.getByRole("tabpanel", { name: /Xử trí thuốc/ })).toBeVisible();
  await page.getByRole("tab", { name: /Bệnh án/ }).click();
  await expect(field).toHaveValue(marker);

  // Tu luu sau 5 giay
  await expect(page.getByTestId("emr-saved-at")).toContainText("Đã lưu lúc", { timeout: 20_000 });
  await page.reload();
  await expect(field).toHaveValue(marker);
});
