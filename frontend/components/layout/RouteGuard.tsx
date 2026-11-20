"use client";

// HIS-014: vai tro Thu ngan go thang URL man ngoai pham vi (Kham benh, Ke don...) truoc day thay
// khung trang rong + loat loi 403 tu API. Chan o FE: tim muc menu khop duong dan (khop dai nhat),
// neu khong co quyen nao cua muc do -> hien thong bao than thien. Backend van la noi enforce that.
// Tam ap dung cho vai tro thu_ngan (tranh anh huong link truc tiep cua cac vai tro cu).

import Link from "next/link";
import { usePathname } from "next/navigation";
import { ShieldAlert } from "lucide-react";
import { Button } from "@/components/ui/button";
import { NAV_GROUPS, type NavItemConfig } from "@/lib/config/nav-items";
import { usePermissions } from "@/lib/hooks/use-permissions";

const GUARDED_ROLES = new Set(["thu_ngan", "thu ngân"]);

function matchItem(pathname: string): NavItemConfig | undefined {
  let best: NavItemConfig | undefined;
  for (const g of NAV_GROUPS) {
    for (const it of g.items) {
      if (it.href === "/") continue;
      if (pathname === it.href || pathname.startsWith(it.href + "/")) {
        if (!best || it.href.length > best.href.length) best = it;
      }
    }
  }
  return best;
}

export function RouteGuard({ children }: { children: React.ReactNode }) {
  const pathname = usePathname() ?? "/";
  const { roles, hasAny, isSuperAdmin } = usePermissions();
  const guarded = !isSuperAdmin && roles.some((r) => GUARDED_ROLES.has(r.toLowerCase()));
  if (!guarded) return <>{children}</>;

  const item = matchItem(pathname);
  // Trang chi tiet hoa don (/billings/{id}) thuoc muc "billings" -> van khop dung.
  if (!item || !item.permissions || hasAny(item.permissions)) return <>{children}</>;

  return (
    <div className="flex flex-col items-center gap-4 py-24 text-center" data-testid="route-forbidden">
      <ShieldAlert className="h-12 w-12 text-amber-500" aria-hidden="true" />
      <div className="space-y-1">
        <p className="text-lg font-semibold">Bạn không có quyền truy cập màn hình này</p>
        <p className="text-sm text-muted-foreground">
          Vai trò của bạn chỉ dùng các chức năng thu ngân. Liên hệ quản trị viên nếu cần thêm quyền.
        </p>
      </div>
      <Link href="/cashier">
        <Button>Về màn Thu ngân</Button>
      </Link>
    </div>
  );
}
