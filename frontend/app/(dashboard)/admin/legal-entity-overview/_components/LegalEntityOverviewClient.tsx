"use client";

import { useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { useBranchStore } from "@/lib/stores/branch-store";
import { useBranches } from "@/lib/hooks/use-branches";
import { useLegalEntityOverview } from "@/lib/hooks/use-branch-admin";
import { Card, CardContent } from "@/components/ui/card";
import { Badge } from "@/components/ui/badge";
import { Skeleton } from "@/components/ui/skeleton";
import { cn } from "@/lib/utils";
import { AdminForbidden, apiErrorOf } from "@/components/domain/AdminStates";

const vnd = (n: number) => `${new Intl.NumberFormat("vi-VN").format(Math.round(n))} ₫`;
/** Số liệu tài chính chỉ trả khi có quyền dashboard.finance; không có quyền → server trả null. */
const vndOrHidden = (n: number | null | undefined) => (n == null ? "—" : vnd(n));

const STATUS_LABEL: Record<string, string> = {
  DRAFT: "Chuẩn bị",
  CONFIGURING: "Chuẩn bị",
  READY_CHECK: "Chuẩn bị",
  ACTIVE: "Đang hoạt động",
  SUSPENDED: "Tạm ngưng",
  CLOSED: "Đã đóng",
};

/** Link "Mở phiếu" (Figma 657-4 ④) — cùng quy tắc docHref của hàng đợi duyệt kho. */
export function pendingHref(p: { doc_type: string; doc_id: string | null }): string {
  if (!p.doc_id) return "/pharmacy/approvals";
  switch (p.doc_type) {
    case "TRANSFER": return `/pharmacy/stock-transfers/${p.doc_id}`;
    case "PO": return `/pharmacy/purchase-orders/${p.doc_id}`;
    case "GRN": return `/pharmacy/grn/${p.doc_id}`;
    default: return `/pharmacy/stocktakes/${p.doc_id}`;
  }
}

function waitingText(h: number): string {
  if (h < 1) return "dưới 1 giờ";
  if (h < 24) return `${Math.floor(h)} giờ`;
  const d = Math.floor(h / 24);
  const r = Math.floor(h - d * 24);
  return r > 0 ? `${d} ngày ${r} giờ` : `${d} ngày`;
}

function StatCard({ title, value, note, warn }: { title: string; value: string; note?: string; warn?: boolean }) {
  return (
    <Card>
      <CardContent className="space-y-1 p-4">
        <p className="text-xs text-muted-foreground">{title}</p>
        <p className="text-2xl font-bold">{value}</p>
        {note && <p className={cn("text-xs", warn ? "text-amber-700" : "text-muted-foreground")}>{note}</p>}
      </CardContent>
    </Card>
  );
}

export function LegalEntityOverviewClient() {
  const [branchId, setBranchId] = useState<number | null>(null);
  const { data: branchList } = useBranches();
  const { data, isLoading, isError, error, refetch } = useLegalEntityOverview(branchId);
  const setActiveBranch = useBranchStore((s) => s.setActiveBranch);
  const qc = useQueryClient();
  const router = useRouter();

  // "Vào chi nhánh" (Figma 657-4 ③): đổi ngữ cảnh làm việc sang chi nhánh đó rồi về trang chính
  const enterBranch = (id: number, name: string) => {
    setActiveBranch(id, name);
    qc.clear();
    toast.success(`Đã chuyển sang chi nhánh ${name}`);
    router.push("/");
  };
  // Bộ chọn chỉ liệt kê chi nhánh đang vận hành (Đang hoạt động / Tạm ngưng), khớp với thẻ chi nhánh (Figma 657-4)
  const branches = (branchList?.data ?? []).filter((b) => b.status === "ACTIVE" || b.status === "SUSPENDED");

  const picker = (
    <select
      aria-label="Chọn chi nhánh"
      value={branchId ?? ""}
      onChange={(e) => setBranchId(e.target.value ? Number(e.target.value) : null)}
      className="h-9 rounded-md border bg-background px-3 text-sm"
    >
      <option value="">{data?.legal_entity_name ?? "Dia-B"} · Tất cả chi nhánh</option>
      {branches.map((b) => (
        <option key={b.id} value={b.id}>
          {b.code} · {b.name}
        </option>
      ))}
    </select>
  );

  // Review r1 M3: doanh thu / công nợ quá hạn chỉ hiện khi server trả số (người xem có quyền dashboard.finance).
  const canViewFinance = data?.revenue_today != null || data?.overdue_debt != null;

  if (isLoading) {
    return (
      <div className="space-y-4">
        <div className="grid grid-cols-2 gap-4 lg:grid-cols-4">
          {Array.from({ length: 4 }).map((_, i) => (
            <Skeleton key={i} className="h-24 w-full" />
          ))}
        </div>
        <Skeleton className="h-40 w-full" />
      </div>
    );
  }

  if (isError && apiErrorOf(error).status === 403) {
    return (
      <div className="space-y-6">
        <div className="flex items-center gap-2">{picker}</div>
        <AdminForbidden description="Tài khoản của bạn không có vai trò ở chi nhánh này. Liên hệ Quản lý hệ thống cấp pháp nhân để được gán." />
      </div>
    );
  }

  if (isError || !data) {
    return (
      <div className="rounded-lg border p-6 text-center text-sm">
        <p className="mb-2 text-destructive">Không tải được tổng quan pháp nhân.</p>
        <button className="underline" onClick={() => refetch()}>
          Thử lại
        </button>
      </div>
    );
  }

  return (
    <div className="space-y-6">
      <div className="flex items-center gap-2">{picker}</div>

      <div className={cn("grid grid-cols-2 gap-4", canViewFinance ? "lg:grid-cols-4" : "lg:grid-cols-2")}>
        <StatCard title="Lượt khám hôm nay" value={String(data.encounters_today)} note={`${data.branch_count} chi nhánh`} />
        {canViewFinance && (
          <StatCard title="Doanh thu hôm nay" value={vndOrHidden(data.revenue_today)} note="Chưa gồm hoàn và huỷ chờ duyệt" />
        )}
        <StatCard
          title="Phiếu chờ duyệt"
          value={String(data.pending_count)}
          note={`${data.pending_over_one_day} phiếu quá 1 ngày`}
          warn={data.pending_over_one_day > 0}
        />
        {canViewFinance && (
          <StatCard title="Công nợ quá hạn" value={vndOrHidden(data.overdue_debt)} note="Theo hạn thanh toán từng hoá đơn" />
        )}
      </div>

      <div className="grid gap-4 md:grid-cols-2 xl:grid-cols-3">
        {data.branches.map((b) => (
          <Card key={b.branch_id}>
            <CardContent className="space-y-3 p-4">
              <div className="flex items-start justify-between">
                <div>
                  <p className="font-semibold">{b.name}</p>
                  <p className="text-xs text-muted-foreground">
                    {b.code}
                    {b.warehouse_code ? ` · ${b.warehouse_code}` : ""}
                  </p>
                </div>
                <Badge variant="outline">{STATUS_LABEL[b.status] ?? b.status}</Badge>
              </div>
              <dl className="grid grid-cols-2 gap-x-4 gap-y-2 text-sm">
                <dt className="text-muted-foreground">Ca đang mở</dt>
                <dd className="text-right">{b.open_shifts > 0 ? `Có (${b.open_shifts} ca)` : "Đã kết ca"}</dd>
                <dt className="text-muted-foreground">Lượt khám</dt>
                <dd className="text-right">{b.encounters_today}</dd>
                {canViewFinance && (
                  <>
                    <dt className="text-muted-foreground">Doanh thu</dt>
                    <dd className="text-right">{vndOrHidden(b.revenue_today)}</dd>
                  </>
                )}
                <dt className="text-muted-foreground">Tồn thấp / sắp hết hạn</dt>
                <dd className="text-right">
                  {b.low_stock} / {b.expiring_soon}
                </dd>
                {canViewFinance && (
                  <>
                    <dt className="text-muted-foreground">Công nợ quá hạn</dt>
                    <dd className="text-right">{vndOrHidden(b.overdue_debt)}</dd>
                  </>
                )}
                <dt className="text-muted-foreground">Phiếu chờ duyệt</dt>
                <dd className={cn("text-right", (b.pending_count ?? 0) > 0 && "font-medium text-amber-700")}>
                  {b.pending_count ?? 0}
                </dd>
              </dl>
              <Button
                variant="outline"
                size="sm"
                className="w-full"
                disabled={b.status !== "ACTIVE"}
                onClick={() => enterBranch(b.branch_id, b.name)}
              >
                Vào chi nhánh
              </Button>
            </CardContent>
          </Card>
        ))}
      </div>

      <section className="space-y-2">
        <h3 className="text-sm font-semibold">Việc chờ duyệt xuyên chi nhánh</h3>
        <div className="overflow-x-auto rounded-lg border">
          <table className="w-full text-sm">
            <thead className="bg-muted/50 text-left text-xs text-muted-foreground">
              <tr>
                <th className="p-2">Loại phiếu</th>
                <th className="p-2">Số phiếu</th>
                <th className="p-2">Chi nhánh / kho</th>
                <th className="p-2">Người lập</th>
                <th className="p-2">Chờ</th>
                <th className="p-2">Trạng thái</th>
                <th className="p-2 text-right">Thao tác</th>
              </tr>
            </thead>
            <tbody>
              {data.pending.length === 0 ? (
                <tr>
                  <td colSpan={7} className="p-6 text-center text-muted-foreground">
                    Không có phiếu nào đang chờ duyệt.
                  </td>
                </tr>
              ) : (
                data.pending.map((p, i) => (
                  <tr key={`${p.doc_no}-${i}`} className="border-t">
                    <td className="p-2">{p.kind}</td>
                    <td className="p-2 font-mono text-xs">{p.doc_no}</td>
                    <td className="p-2">{p.branch_label}</td>
                    <td className="p-2">{p.maker_name ?? "—"}</td>
                    <td className={cn("p-2", p.over_one_day && "text-amber-700")}>{waitingText(p.waiting_hours)}</td>
                    <td className="p-2">
                      <Badge
                        variant="outline"
                        className={p.over_one_day ? "border-amber-300 bg-amber-50 text-amber-800" : ""}
                      >
                        {p.over_one_day ? "Quá 1 ngày" : "Chờ duyệt"}
                      </Badge>
                    </td>
                    <td className="p-2 text-right">
                      <Link className="text-primary hover:underline" href={pendingHref(p)}>
                        Mở phiếu
                      </Link>
                    </td>
                  </tr>
                ))
              )}
            </tbody>
          </table>
        </div>
        <p className="text-xs text-muted-foreground">
          Hiện {data.pending.length} trong {data.pending_count} phiếu.
        </p>
      </section>
    </div>
  );
}
