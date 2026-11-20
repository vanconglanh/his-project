"use client";

import { useEffect, type ReactNode } from "react";
import { useRouter } from "next/navigation";
import { usePermissions } from "@/lib/hooks/use-permissions";
import { useAuthStore } from "@/lib/stores/auth-store";

/** Trang làm việc mặc định khi role không có quyền xem màn Tổng quan (dashboard.read). */
export function landingForRoles(roles: string[]): string {
  const r = roles.map((x) => x.toLowerCase());
  if (r.some((x) => x === "bac_si" || x.includes("bác sĩ"))) return "/encounters";
  // HIS-014: vai tro Thu ngan vao thang man Thu ngan (khong co dashboard.read / reception).
  if (r.some((x) => x === "thu_ngan" || x === "thu ngân")) return "/cashier";
  return "/reception";
}

/**
 * Chặn màn Tổng quan với role không có dashboard.read (vd bác sĩ — tạm ẩn dashboard):
 * chuyển thẳng về trang làm việc của role thay vì hiện trang trống/lỗi 403.
 */
export function HomeGate({ children }: { children: ReactNode }) {
  const router = useRouter();
  const { has, roles } = usePermissions();
  const isAuthenticated = useAuthStore((s) => s.isAuthenticated);
  const allowed = has("dashboard.read");

  useEffect(() => {
    if (isAuthenticated && !allowed) router.replace(landingForRoles(roles));
  }, [isAuthenticated, allowed, roles, router]);

  if (isAuthenticated && !allowed) return null;
  return <>{children}</>;
}
