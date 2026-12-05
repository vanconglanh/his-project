import { Lock, Users } from "lucide-react";
import { Skeleton } from "@/components/ui/skeleton";

/** Trạng thái dùng chung cho màn quản trị (Figma 01.10): 403 / rỗng / đang tải. */

export function AdminForbidden({ title = "Không có quyền xem dữ liệu chi nhánh này", description }: {
  title?: string;
  description?: string;
}) {
  return (
    <div role="alert" className="flex flex-col items-center gap-2 rounded-xl border bg-card py-12 text-center">
      <Lock className="h-8 w-8 text-muted-foreground" />
      <p className="text-sm font-semibold">{title}</p>
      {description && <p className="max-w-md text-sm text-muted-foreground">{description}</p>}
    </div>
  );
}

export function AdminEmpty({ title, description }: { title: string; description?: string }) {
  return (
    <div className="flex flex-col items-center gap-2 rounded-xl border bg-card py-12 text-center">
      <Users className="h-8 w-8 text-muted-foreground" />
      <p className="text-sm font-semibold">{title}</p>
      {description && <p className="max-w-md text-sm text-muted-foreground">{description}</p>}
    </div>
  );
}

export function AdminLoading({ rows = 5 }: { rows?: number }) {
  return (
    <div className="space-y-2" aria-busy="true" aria-label="Đang tải">
      {Array.from({ length: rows }).map((_, i) => <Skeleton key={i} className="h-10 w-full" />)}
    </div>
  );
}

/** Lấy mã lỗi / thông báo từ phản hồi API. */
export function apiErrorOf(e: unknown): { status?: number; code?: string; message: string } {
  const r = (e as { response?: { status?: number; data?: { error?: { code?: string; message?: string } } } })?.response;
  return { status: r?.status, code: r?.data?.error?.code, message: r?.data?.error?.message ?? "Đã xảy ra lỗi" };
}
